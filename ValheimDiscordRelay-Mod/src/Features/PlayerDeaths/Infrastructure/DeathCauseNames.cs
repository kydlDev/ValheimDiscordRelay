// DeathCauseNames.cs - How a death cause is named and quoted (split out of DeathMessageBuilder, release gate G04)

using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

/// <summary>How a death cause is named and quoted (split out of DeathMessageBuilder, release gate G04).</summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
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
internal static partial class DeathCauseNames
{
    /// <summary>
    ///     Which death has a quote list of its own: crushing by a tree, cart, boat, structure, stone spike, drawbridge,
    ///     turret, catapult or impact, and dying in water (ordinary or the boiling Ashlands sea). Null for every other
    ///     hit type.
    /// </summary>
    internal static DeathQuoteKind? QuoteKindOf(HitData.HitType type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.QuoteKindOf", Number2, $"DeathCauseNames.QuoteKindOf(type={type})");
        }

        switch (type)
        {
            case HitData.HitType.Tree:
            {
                DeathQuoteKind quoteKindOf = DeathQuoteKind.Tree;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:405", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf} (line 405)");
                }

                return quoteKindOf;
            }
            case HitData.HitType.Cart:
            {
                DeathQuoteKind quoteKindOfResult = DeathQuoteKind.Cart;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:406", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOfResult} (line 406)");
                }

                return quoteKindOfResult;
            }
            case HitData.HitType.Boat:
            {
                DeathQuoteKind quoteKindOfValue = DeathQuoteKind.Boat;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:407", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOfValue} (line 407)");
                }

                return quoteKindOfValue;
            }
            case HitData.HitType.Structural:
            {
                DeathQuoteKind quoteKindOf2 = DeathQuoteKind.Structure;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:408", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf2} (line 408)");
                }

                return quoteKindOf2;
            }
            case HitData.HitType.Stalagtite:
            {
                DeathQuoteKind quoteKindOf3 = DeathQuoteKind.Stalagmite;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:409", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf3} (line 409)");
                }

                return quoteKindOf3;
            }
            case HitData.HitType.DrawBridge:
            {
                DeathQuoteKind quoteKindOf4 = DeathQuoteKind.DrawBridge;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:410", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf4} (line 410)");
                }

                return quoteKindOf4;
            }
            case HitData.HitType.Turret:
            {
                DeathQuoteKind quoteKindOf5 = DeathQuoteKind.Turret;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:411", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf5} (line 411)");
                }

                return quoteKindOf5;
            }
            case HitData.HitType.Catapult:
            {
                DeathQuoteKind quoteKindOf6 = DeathQuoteKind.Catapult;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:412", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf6} (line 412)");
                }

                return quoteKindOf6;
            }
            case HitData.HitType.Impact:
            {
                DeathQuoteKind quoteKindOf7 = DeathQuoteKind.Impact;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:413", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf7} (line 413)");
                }

                return quoteKindOf7;
            }
            case HitData.HitType.Drowning:
            case HitData.HitType.Water:
            {
                DeathQuoteKind quoteKindOf8 = DeathQuoteKind.Swimming;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:416", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf8} (line 416)");
                }

                return quoteKindOf8;
            }
            case HitData.HitType.AshlandsOcean:
            {
                DeathQuoteKind quoteKindOf9 = DeathQuoteKind.AshlandsSea;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:417", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf9} (line 417)");
                }

                return quoteKindOf9;
            }
            default:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.QuoteKindOf:418", Number2,
                        $"DeathCauseNames.QuoteKindOf: returns null (line 418) - inputs (type={type})");
                }

                return null;
            }
        }
    }

    internal static string ResolveEnvironmentalDeath(HitData hit, string player)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath", Number2,
                $"DeathCauseNames.ResolveEnvironmentalDeath(hit={hit}, player={player})");
        }

        if (hit == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:426", Number2,
                    $"DeathCauseNames.ResolveEnvironmentalDeath: returns null (line 426) - inputs (hit={hit}, " +
                    $"player={player})");
            }

            return null;
        }

        DeathQuoteKind? kind = QuoteKindOf(hit.m_hitType);
        if (kind.HasValue)
        {
            string pickKind = DeathQuotes.PickKind(player, kind.Value);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:430", Number2,
                    $"DeathCauseNames.ResolveEnvironmentalDeath: returns {pickKind} (line 430)");
            }

            return pickKind;
        }

        switch (hit.m_hitType)
        {
            case HitData.HitType.Burning:
            case HitData.HitType.Freezing:
            case HitData.HitType.Poisoned:
            case HitData.HitType.Smoke:
            case HitData.HitType.EdgeOfWorld:
            case HitData.HitType.CinderFire:
            case HitData.HitType.AshlandsLava:
            case HitData.HitType.Incinerator:
            case HitData.HitType.Fall:
            case HitData.HitType.Self:
            {
                string pickEnvironmental = DeathQuotes.PickEnvironmental(player, DescribeCause(hit.m_hitType));
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:444", Number2,
                        $"DeathCauseNames.ResolveEnvironmentalDeath: returns {pickEnvironmental} (line 444)");
                }

                return pickEnvironmental;
            }

            default:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:447", Number2,
                        $"DeathCauseNames.ResolveEnvironmentalDeath: returns null (line 447) - inputs (hit={hit}, " +
                        $"player={player})");
                }

                return null;
            }
        }
    }
}
