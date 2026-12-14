using System;
using System.Collections.Generic;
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
internal sealed partial class ReportStyleSheet
{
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
            ModLog.Every("ElementInfo.Apply", 2d, $"ElementInfo.Apply(root={root})");
        }

        if (root == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.Apply:123", 2d,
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
            ModLog.Every("ElementInfo.Refresh", 2d, $"ElementInfo.Refresh(element={element})");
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
            ModLog.Every("ElementInfo.ApplyTo", 2d, $"ElementInfo.ApplyTo(element={element})");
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
                        ModLog.Every("ElementInfo.ApplyTo:152", 2d,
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
            ModLog.Every("ElementInfo.RestoreProperty", 2d,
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
            ModLog.Every("ElementInfo.LogApplyFailure", 2d,
                $"ElementInfo.LogApplyFailure(property={property}, ex={ex})");
        }

        // Throttled: the same failure would repeat for every element.
        float now = Time.unscaledTime;
        if (now < _nextApplyFailureLog)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.LogApplyFailure:246", 2d,
                    $"ElementInfo.LogApplyFailure: returns (line 246) - inputs (property={property}, ex={ex})");
            }

            return;
        }

        _nextApplyFailureLog = now + 30f;
        RelayDiagnostics.Warning("[Report] The style property '" + property + "' could not be applied: " + ex.Message);
    }

    private static ElementInfo GetInfo(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.GetInfo", 2d, $"ElementInfo.GetInfo(element={element})");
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
                ModLog.Every("ElementInfo.GetInfo:262", 2d, $"ElementInfo.GetInfo: returns {getInfo} (line 262)");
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
            ModLog.Every("ElementInfo.AddStateHandlers", 2d,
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
            ModLog.Every("ElementInfo.MatchesCompound", 2d,
                $"ElementInfo.MatchesCompound(compound={compound}, element={element})");
        }

        if (compound.Type != null && !string.Equals(element.GetType().Name, compound.Type, StringComparison.Ordinal))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesCompound:314", 2d,
                    $"ElementInfo.MatchesCompound: returns false (line 314) - inputs (compound={compound}, " +
                    $"element={element})");
            }

            return false;
        }

        if (compound.Id != null && !string.Equals(element.name, compound.Id, StringComparison.Ordinal))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesCompound:317", 2d,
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
                    ModLog.Every("ElementInfo.MatchesCompound:322", 2d,
                        $"ElementInfo.MatchesCompound: returns false (line 322) - inputs (compound={compound}, " +
                        $"element={element})");
                }

                return false;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesCompound:325", 2d,
                    $"ElementInfo.MatchesCompound: returns true (line 325) - inputs (compound={compound}, " +
                    $"element={element})");
            }

            return true;
        }
    }

    /// <summary>
    ///     Does the element match Parts[index], with the parts before it matching its ancestors? (Pseudo-classes are
    ///     checked separately.)
    /// </summary>
    private static bool MatchesFrom(Selector selector, int index, VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.MatchesFrom", 2d,
                $"ElementInfo.MatchesFrom(selector={selector}, index={index}, element={element})");
        }

        if (!MatchesCompound(selector.Parts[index], element))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesFrom:333", 2d,
                    $"ElementInfo.MatchesFrom: returns false (line 333) - inputs (selector={selector}, " +
                    $"index={index}, element={element})");
            }

            return false;
        }

        if (index == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesFrom:336", 2d,
                    $"ElementInfo.MatchesFrom: returns true (line 336) - inputs (selector={selector}, index={index}, " +
                    $"element={element})");
            }

            return true;
        }

        VisualElement parent = element.parent;

        if (selector.Combinators[index - 1] == '>')
        {
            bool matchesFrom = parent != null && MatchesFrom(selector, index - 1, parent);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesFrom:341", 2d,
                    $"ElementInfo.MatchesFrom: returns {matchesFrom} (line 341)");
            }

            return matchesFrom;
        }

        while (parent != null)
        {
            if (MatchesFrom(selector, index - 1, parent))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ElementInfo.MatchesFrom:346", 2d,
                        $"ElementInfo.MatchesFrom: returns true (line 346) - inputs (selector={selector}, " +
                        $"index={index}, element={element})");
                }

                return true;
            }

            parent = parent.parent;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesFrom:351", 2d,
                    $"ElementInfo.MatchesFrom: returns false (line 351) - inputs (selector={selector}, " +
                    $"index={index}, element={element})");
            }

            return false;
        }
    }

    private static bool PseudosHold(Compound compound, VisualElement element, ElementInfo info)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.PseudosHold", 2d,
                $"ElementInfo.PseudosHold(compound={compound}, element={element}, info={info})");
        }

        for (int i = 0; i < compound.Pseudos.Count; i++)
        {
            switch (compound.Pseudos[i])
            {
                case "hover":
                    if (!info.Hover)
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ElementInfo.PseudosHold:363", 2d,
                                $"ElementInfo.PseudosHold: returns false (line 363) - inputs (compound={compound}, " +
                                $"element={element}, info={info})");
                        }

                        return false;
                    }

                    break;

                case "active":
                    if (!info.Active)
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ElementInfo.PseudosHold:368", 2d,
                                $"ElementInfo.PseudosHold: returns false (line 368) - inputs (compound={compound}, " +
                                $"element={element}, info={info})");
                        }

                        return false;
                    }

                    break;

                case "disabled":
                    if (element.enabledInHierarchy)
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ElementInfo.PseudosHold:373", 2d,
                                $"ElementInfo.PseudosHold: returns false (line 373) - inputs (compound={compound}, " +
                                $"element={element}, info={info})");
                        }

                        return false;
                    }

                    break;

                case "enabled":
                    if (!element.enabledInHierarchy)
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ElementInfo.PseudosHold:378", 2d,
                                $"ElementInfo.PseudosHold: returns false (line 378) - inputs (compound={compound}, " +
                                $"element={element}, info={info})");
                        }

                        return false;
                    }

                    break;

                default:
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ElementInfo.PseudosHold:382", 2d,
                            $"ElementInfo.PseudosHold: returns false (line 382) - inputs (compound={compound}, " +
                            $"element={element}, info={info})");
                    }

                    return false;
                }
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.PseudosHold:386", 2d,
                    $"ElementInfo.PseudosHold: returns true (line 386) - inputs (compound={compound}, " +
                    $"element={element}, info={info})");
            }

            return true;
        }
    }

    private sealed class Declaration
    {
        public string Property;
        public object Value;
    }

    private sealed class Compound
    {
        public readonly List<string> Classes = new();
        public readonly List<string> Pseudos = new();
        public string Id;
        public string Type;
    }

    private sealed class Selector
    {
        // Combinators[i] sits between Parts[i] and Parts[i + 1]: a space (descendant) or '>' (child).
        public readonly List<char> Combinators = new();
        public readonly List<Compound> Parts = new();
        public int Specificity;
    }

    private sealed class Rule
    {
        public readonly List<Declaration> Declarations = new();
        public bool HasPseudo;
        public int Order;
        public Selector Selector;
    }

    private struct Block
    {
        public string Selector;
        public string Body;
        public int Line;
        public int BodyLine;
    }

    /// <summary>
    ///     What is remembered per element. Shared by all sheets, so a reloaded sheet can undo what the old one applied.
    /// </summary>
    private sealed class ElementInfo
    {
        public readonly HashSet<string> Applied = new();

        // The inline value each touched property had before a rule changed it.
        public readonly Dictionary<string, object> Restore = new();
        public bool Active;
        public bool HandlersAdded;
        public bool Hover;
        public ReportStyleSheet Owner;
    }
}
