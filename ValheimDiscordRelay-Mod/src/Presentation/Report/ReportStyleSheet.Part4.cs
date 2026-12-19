// ReportStyleSheet.Part4.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

internal sealed partial class ReportStyleSheet
{
    /// <summary>
    ///     Does the element match Parts[index], with the parts before it matching its ancestors? (Pseudo-classes are
    ///     checked separately.)
    /// </summary>
    private static bool MatchesFrom(Selector selector, int index, VisualElement element)
    {
        bool matchesFrom = MatchesCompound(selector.Parts[index], element) &&
                           (index == 0 || AncestorsMatch(selector, index, element.parent));

        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.MatchesFrom", Number2,
                $"ElementInfo.MatchesFrom: returns {matchesFrom} (line 351) - inputs (selector={selector}, " +
                $"index={index}, element={element})");
        }

        return matchesFrom;
    }

    /// <summary>
    ///     Do the parts before Parts[index] match the parent (child combinator) or any ancestor (descendant
    ///     combinator)?
    /// </summary>
    private static bool AncestorsMatch(Selector selector, int index, VisualElement parent)
    {
        bool matches;

        if (selector.Combinators[index - 1] == '>')
        {
            matches = parent != null && MatchesFrom(selector, index - 1, parent);
        }
        else
        {
            matches = false;
            VisualElement ancestor = parent;
            while (ancestor != null && !matches)
            {
                matches = MatchesFrom(selector, index - 1, ancestor);
                ancestor = ancestor.parent;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.AncestorsMatch", Number2,
                $"ElementInfo.AncestorsMatch: returns {matches} (line 341) - index={index}, parent={parent}");
        }

        return matches;
    }

    private static bool PseudosHold(Compound compound, VisualElement element, ElementInfo info)
    {
        bool holds = true;

        for (int i = 0; i < compound.Pseudos.Count && holds; i++)
        {
            holds = PseudoHolds(compound.Pseudos[i], element, info);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.PseudosHold", Number2,
                $"ElementInfo.PseudosHold: returns {holds} (line 386) - inputs (compound={compound}, " +
                $"element={element}, info={info})");
        }

        return holds;
    }

    /// <summary>Does one pseudo-class hold? An unknown pseudo-class never does.</summary>
    private static bool PseudoHolds(string pseudo, VisualElement element, ElementInfo info)
    {
        bool holds;

        switch (pseudo)
        {
            case "hover":
                holds = info.Hover;
                break;

            case "active":
                holds = info.Active;
                break;

            case "disabled":
                holds = !element.enabledInHierarchy;
                break;

            case "enabled":
                holds = element.enabledInHierarchy;
                break;

            default:
                holds = false;
                break;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ElementInfo.PseudoHolds", Number2,
                $"ElementInfo.PseudoHolds: returns {holds} (line 382) - pseudo={pseudo}");
        }

        return holds;
    }
}
