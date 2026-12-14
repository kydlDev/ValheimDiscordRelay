// ReportStyleSheet.Part4.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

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
}
