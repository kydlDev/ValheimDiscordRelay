// ReportStyleSheet.cs - A small USS / CSS reader for the report window. Unity's own style sheets (.uss) can ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

/// <summary>
///     A small USS / CSS reader for the report window. Unity's own style sheets (.uss) can only be loaded as assets
///     that the Unity Editor has imported, and the runtime has no public way to read USS text. A mod has no Editor, so
///     this class does the job itself: it reads style sheet text, works out which rules match each element, and applies
///     the winning declarations as inline styles. Supported (a subset of USS):
///     - Selectors: Type, .class, #name, * and combinations (Label.vdr-cell), descendant (a b) and child (a &gt; b)
///     combinators, comma lists, and the pseudo-classes :hover, :active, :disabled and :enabled on the last part.
///     - Variables: --name: value; inside :root { }, used as var(--name) or var(--name, fallback).
///     - Properties: every property of Unity's IStyle whose value is a colour, a length (px, %, auto, none), a number
///     or a keyword (names as in USS, for example background-color, font-size, -unity-font-style, -unity-text-align,
///     margin, padding, border-width, border-color, border-radius, opacity). "initial" resets a property.
///     - Fonts: -unity-font-definition: heading | heading-bold | body | body-bold (Valheim's own fonts, see
///     ReportFonts).
///     - Cascade: higher specificity wins (#name, then .class and :pseudo, then Type); on a tie the later rule wins.
///     Not supported: @rules (@import, @media ...), animations and transitions, url() and resource() values, the "flex"
///     and "border" shorthands, attribute selectors, sibling combinators, :first-child and the like. Anything that is
///     not understood is logged as a warning with its line number and skipped; the rest of the sheet still applies.
///     Values are applied as inline styles. The first time a rule changes a property its previous inline value is kept,
///     and it is put back when the rule stops applying (a :hover that ends, a class that is removed, a sheet that is
///     reloaded).
/// </summary>
[SuppressMessage("Major Code Smell", "S3898:Value types should implement \"IEquatable<T>\"",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ReportStyleSheet
{
    private const float Number30 = 30f;

    private const int MaxWarningsPerSource = 25;

    private static readonly ConditionalWeakTable<VisualElement, ElementInfo> Infos = new();

    private static readonly Dictionary<string, PropertyInfo> StyleProperties = BuildPropertyTable();

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static float _nextApplyFailureLog;

    private readonly List<Rule> _rules = new();
    private readonly Dictionary<string, string> _variables = new(StringComparer.Ordinal);
    private int _order;
    private bool _sorted = true;
    private int _warnings;

    /// <summary>How many rules were read. Zero means the sheet does nothing.</summary>
    internal int RuleCount => _rules.Count;

    // ---------------------------------------------------------------- applying

    /// <summary>Applies the sheet to an element and everything below it.</summary>
    internal void Apply(VisualElement root)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.Apply", Number2, $"ElementInfo.Apply(root={root})");
        }

        if (root == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.Apply:123", Number2,
                    $"ElementInfo.Apply: returns (line 123) - inputs (root={root})");
            }

            return;
        }

        ApplyTo(root);

        foreach (VisualElement child in root.Children())
        {
            Apply(child);
        }
    }

    /// <summary>
    ///     Applies the sheet to one element again: after a class was added or removed, or its enabled state changed.
    /// </summary>
    internal void Refresh(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.Refresh", Number2, $"ElementInfo.Refresh(element={element})");
        }

        if (element != null)
        {
            ApplyTo(element);
        }
    }

    private void ApplyTo(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.ApplyTo", Number2, $"ElementInfo.ApplyTo(element={element})");
        }

        ElementInfo info = GetInfo(element);
        info.Owner = this;

        if (!_sorted)
        {
            _rules.Sort((a, b) =>
            {
                int bySpecificity = a.Selector.Specificity.CompareTo(b.Selector.Specificity);
                {
                    int applyTo = bySpecificity != 0 ? bySpecificity : a.Order.CompareTo(b.Order);
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ElementInfo.ApplyTo:152", Number2,
                            $"ElementInfo.ApplyTo: returns {applyTo} (line 152)");
                    }

                    return applyTo;
                }
            });
            _sorted = true;
        }

        // The winning value of every property, from the rules that match right now (lowest priority first).
        var final = new Dictionary<string, object>();
        bool hasPseudoRule = false;

        for (int i = 0; i < _rules.Count; i++)
        {
            Rule rule = _rules[i];
            Selector selector = rule.Selector;

            if (!MatchesFrom(selector, selector.Parts.Count - 1, element))
            {
                continue;
            }

            if (rule.HasPseudo)
            {
                hasPseudoRule = true;

                if (!PseudosHold(selector.Parts[selector.Parts.Count - 1], element, info))
                {
                    continue;
                }
            }

            for (int d = 0; d < rule.Declarations.Count; d++)
            {
                final[rule.Declarations[d].Property] = rule.Declarations[d].Value;
            }
        }

        // Properties an earlier pass set that no rule sets now go back to what they were.
        List<string> stale = null;
        foreach (string property in info.Applied)
        {
            if (!final.ContainsKey(property))
            {
                if (stale == null)
                {
                    stale = new List<string>();
                }

                stale.Add(property);
            }
        }

        if (stale != null)
        {
            foreach (string property in stale)
            {
                RestoreProperty(element, info, property);
            }
        }

        foreach (KeyValuePair<string, object> pair in final)
        {
            try
            {
                PropertyInfo property = StyleProperties[pair.Key];

                if (!info.Restore.ContainsKey(pair.Key))
                {
                    info.Restore[pair.Key] = property.GetValue(element.style, null);
                }

                property.SetValue(element.style, pair.Value, null);
                info.Applied.Add(pair.Key);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportStyleSheet.212: caught {ex.GetType().FullName}: {ex.Message}");
                }

                LogApplyFailure(pair.Key, ex);
            }
        }

        if (hasPseudoRule && !info.HandlersAdded)
        {
            AddStateHandlers(element, info);
        }
    }

    private static void RestoreProperty(VisualElement element, ElementInfo info, string property)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.RestoreProperty", Number2,
                $"ElementInfo.RestoreProperty(element={element}, info={info}, property={property})");
        }

        try
        {
            object original;
            if (info.Restore.TryGetValue(property, out original))
            {
                StyleProperties[property].SetValue(element.style, original, null);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportStyleSheet.232: caught {ex.GetType().FullName}: {ex.Message}");
            }

            LogApplyFailure(property, ex);
        }

        info.Restore.Remove(property);
        info.Applied.Remove(property);
    }

    private static void LogApplyFailure(string property, Exception ex)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.LogApplyFailure", Number2,
                $"ElementInfo.LogApplyFailure(property={property}, ex={ex})");
        }

        // Throttled: the same failure would repeat for every element.
        float now = Time.unscaledTime;
        if (now < _nextApplyFailureLog)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.LogApplyFailure:246", Number2,
                    $"ElementInfo.LogApplyFailure: returns (line 246) - inputs (property={property}, ex={ex})");
            }

            return;
        }

        _nextApplyFailureLog = now + Number30;
        RelayDiagnostics.Warning("[Report] The style property '" + property + "' could not be applied: " + ex.Message);
    }

    private static ElementInfo GetInfo(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.GetInfo", Number2, $"ElementInfo.GetInfo(element={element})");
        }

        ElementInfo info;
        if (!Infos.TryGetValue(element, out info))
        {
            info = new ElementInfo();
            Infos.Add(element, info);
        }

        {
            ElementInfo getInfo = info;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.GetInfo:262", Number2, $"ElementInfo.GetInfo: returns {getInfo} (line 262)");
            }

            return getInfo;
        }
    }

    /// <summary>
    ///     :hover and :active need to know what the pointer does. The handlers are added only to elements that some
    ///     rule with a pseudo-class matches, so the rest of the window costs nothing.
    /// </summary>
    private static void AddStateHandlers(VisualElement element, ElementInfo info)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.AddStateHandlers", Number2,
                $"ElementInfo.AddStateHandlers(element={element}, info={info})");
        }

        info.HandlersAdded = true;

        element.RegisterCallback<PointerEnterEvent>(delegate
        {
            info.Hover = true;
            info.Owner.ApplyTo(element);
        });

        element.RegisterCallback<PointerLeaveEvent>(delegate
        {
            // A pressed element keeps :active until the button is released, also when the pointer wandered off.
            info.Hover = false;
            info.Owner.ApplyTo(element);
        });

        // Trickle-down: a button handles its own click and may stop these events before a normal handler sees them.
        element.RegisterCallback<PointerDownEvent>(delegate
        {
            info.Active = true;
            info.Owner.ApplyTo(element);
        }, TrickleDown.TrickleDown);

        element.RegisterCallback((PointerUpEvent evt) =>
        {
            info.Active = false;
            info.Hover = element.worldBound.Contains((Vector2)evt.position);
            info.Owner.ApplyTo(element);
        }, TrickleDown.TrickleDown);

        element.RegisterCallback<PointerCaptureOutEvent>(delegate
        {
            info.Active = false;
            info.Owner.ApplyTo(element);
        });
    }

    // ---------------------------------------------------------------- matching

    private static bool MatchesCompound(Compound compound, VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.MatchesCompound", Number2,
                $"ElementInfo.MatchesCompound(compound={compound}, element={element})");
        }

        if (compound.Type != null && !string.Equals(element.GetType().Name, compound.Type, StringComparison.Ordinal))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesCompound:314", Number2,
                    $"ElementInfo.MatchesCompound: returns false (line 314) - inputs (compound={compound}, " +
                    $"element={element})");
            }

            return false;
        }

        if (compound.Id != null && !string.Equals(element.name, compound.Id, StringComparison.Ordinal))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesCompound:317", Number2,
                    $"ElementInfo.MatchesCompound: returns false (line 317) - inputs (compound={compound}, " +
                    $"element={element})");
            }

            return false;
        }

        for (int i = 0; i < compound.Classes.Count; i++)
        {
            if (!element.ClassListContains(compound.Classes[i]))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ElementInfo.MatchesCompound:322", Number2,
                        $"ElementInfo.MatchesCompound: returns false (line 322) - inputs (compound={compound}, " +
                        $"element={element})");
                }

                return false;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesCompound:325", Number2,
                    $"ElementInfo.MatchesCompound: returns true (line 325) - inputs (compound={compound}, " +
                    $"element={element})");
            }

            return true;
        }
    }

    private sealed class Declaration
    {
        internal string Property;
        internal object Value;
    }

    private sealed class Compound
    {
        internal readonly List<string> Classes = new();
        internal readonly List<string> Pseudos = new();
        internal string Id;
        internal string Type;
    }

    private sealed class Selector
    {
        // Combinators[i] sits between Parts[i] and Parts[i + 1]: a space (descendant) or '>' (child).
        internal readonly List<char> Combinators = new();
        internal readonly List<Compound> Parts = new();
        internal int Specificity;
    }

    private sealed class Rule
    {
        internal readonly List<Declaration> Declarations = new();
        internal bool HasPseudo;
        internal int Order;
        internal Selector Selector;
    }

    private struct Block
    {
        internal string Selector;
        internal string Body;
        internal int Line;
        internal int BodyLine;
    }

    /// <summary>
    ///     What is remembered per element. Shared by all sheets, so a reloaded sheet can undo what the old one applied.
    /// </summary>
    private sealed class ElementInfo
    {
        internal readonly HashSet<string> Applied = new();

        // The inline value each touched property had before a rule changed it.
        internal readonly Dictionary<string, object> Restore = new();
        internal bool Active;
        internal bool HandlersAdded;
        internal bool Hover;
        internal ReportStyleSheet Owner;
    }
}
