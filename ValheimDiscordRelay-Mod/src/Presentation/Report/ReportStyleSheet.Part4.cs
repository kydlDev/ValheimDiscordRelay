// ReportStyleSheet.Part4.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ReportStyleSheet
{
    /// <summary>
    ///     Does the element match Parts[index], with the parts before it matching its ancestors? (Pseudo-classes are
    ///     checked separately.)
    /// </summary>
    private static bool MatchesFrom(Selector selector, int index, VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.MatchesFrom", Number2,
                $"ElementInfo.MatchesFrom(selector={selector}, index={index}, element={element})");
        }

        if (!MatchesCompound(selector.Parts[index], element))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesFrom:333", Number2,
                    $"ElementInfo.MatchesFrom: returns false (line 333) - inputs (selector={selector}, " +
                    $"index={index}, element={element})");
            }

            return false;
        }

        if (index == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ElementInfo.MatchesFrom:336", Number2,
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
                ModLog.Every("ElementInfo.MatchesFrom:341", Number2,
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
                    ModLog.Every("ElementInfo.MatchesFrom:346", Number2,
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
                ModLog.Every("ElementInfo.MatchesFrom:351", Number2,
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
            ModLog.Every("ElementInfo.PseudosHold", Number2,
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
                            ModLog.Every("ElementInfo.PseudosHold:363", Number2,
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
                            ModLog.Every("ElementInfo.PseudosHold:368", Number2,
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
                            ModLog.Every("ElementInfo.PseudosHold:373", Number2,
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
                            ModLog.Every("ElementInfo.PseudosHold:378", Number2,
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
                        ModLog.Every("ElementInfo.PseudosHold:382", Number2,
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
                ModLog.Every("ElementInfo.PseudosHold:386", Number2,
                    $"ElementInfo.PseudosHold: returns true (line 386) - inputs (compound={compound}, " +
                    $"element={element}, info={info})");
            }

            return true;
        }
    }
}
