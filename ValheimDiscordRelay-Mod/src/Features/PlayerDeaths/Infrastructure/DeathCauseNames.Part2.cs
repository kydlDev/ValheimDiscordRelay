// DeathCauseNames.Part2.cs - more members of DeathCauseNames (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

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
internal static partial class DeathCauseNames
{
    private const double Number2 = 2d;

    /// <summary>
    ///     The English name the weekly report files an environmental death under, from the type of the killing hit. The
    ///     wording of the death message is never used for this: it holds the player's name and random jokes, so
    ///     searching it for words such as "fall" or "fire" misfiled deaths (a falling tree became "Fall damage", lava
    ///     and carts became "Unknown"). Null for a hit type that is not environmental.
    /// </summary>
    internal static string EnvironmentalCauseName(HitData.HitType type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.EnvironmentalCauseName", Number2,
                $"DeathCauseNames.EnvironmentalCauseName(type={type})");
        }

        switch (type)
        {
            case HitData.HitType.Drowning:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:462", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Drowning\" (line 462) - inputs " +
                        $"(type={type})");
                }

                return "Drowning";
            }
            case HitData.HitType.Burning:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:463", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Burning\" (line 463) - inputs " +
                        $"(type={type})");
                }

                return "Burning";
            }
            case HitData.HitType.Freezing:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:464", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Freezing\" (line 464) - inputs " +
                        $"(type={type})");
                }

                return "Freezing";
            }
            case HitData.HitType.Poisoned:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:465", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Poison\" (line 465) - inputs " +
                        $"(type={type})");
                }

                return "Poison";
            }
            case HitData.HitType.Water:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:466", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Water damage\" (line 466) - inputs " +
                        $"(type={type})");
                }

                return "Water damage";
            }
            case HitData.HitType.Smoke:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:467", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Smoke\" (line 467) - inputs (type={type})");
                }

                return "Smoke";
            }
            case HitData.HitType.EdgeOfWorld:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:468", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Edge of the world\" (line 468) - inputs " +
                        $"(type={type})");
                }

                return "Edge of the world";
            }
            case HitData.HitType.CinderFire:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:469", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Cinder fire\" (line 469) - inputs " +
                        $"(type={type})");
                }

                return "Cinder fire";
            }
            case HitData.HitType.AshlandsOcean:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:470", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Ashlands ocean\" (line 470) - inputs " +
                        $"(type={type})");
                }

                return "Ashlands ocean";
            }
            case HitData.HitType.AshlandsLava:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:471", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Lava\" (line 471) - inputs (type={type})");
                }

                return "Lava";
            }
            case HitData.HitType.Incinerator:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:472", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Incinerator\" (line 472) - inputs " +
                        $"(type={type})");
                }

                return "Incinerator";
            }
            case HitData.HitType.Fall:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:473", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Fall damage\" (line 473) - inputs " +
                        $"(type={type})");
                }

                return "Fall damage";
            }
            case HitData.HitType.Self:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:474", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Self-inflicted damage\" (line 474) - " +
                        $"inputs (type={type})");
                }

                return "Self-inflicted damage";
            }
            case HitData.HitType.Tree:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:475", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Falling tree\" (line 475) - inputs " +
                        $"(type={type})");
                }

                return "Falling tree";
            }
            case HitData.HitType.Cart:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:476", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Cart\" (line 476) - inputs (type={type})");
                }

                return "Cart";
            }
            case HitData.HitType.Boat:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:477", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Boat\" (line 477) - inputs (type={type})");
                }

                return "Boat";
            }
            case HitData.HitType.Structural:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:478", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Collapsing structure\" (line 478) - " +
                        $"inputs (type={type})");
                }

                return "Collapsing structure";
            }
            case HitData.HitType.Stalagtite:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:479", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Falling stalactite\" (line 479) - inputs " +
                        $"(type={type})");
                }

                return "Falling stalactite";
            }
            case HitData.HitType.DrawBridge:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:480", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Drawbridge\" (line 480) - inputs " +
                        $"(type={type})");
                }

                return "Drawbridge";
            }
            case HitData.HitType.Turret:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:481", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Turret\" (line 481) - inputs " +
                        $"(type={type})");
                }

                return "Turret";
            }
            case HitData.HitType.Catapult:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:482", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Catapult\" (line 482) - inputs " +
                        $"(type={type})");
                }

                return "Catapult";
            }
            case HitData.HitType.Impact:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:483", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns \"Impact damage\" (line 483) - inputs " +
                        $"(type={type})");
                }

                return "Impact damage";
            }
            default:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.EnvironmentalCauseName:484", Number2,
                        $"DeathCauseNames.EnvironmentalCauseName: returns null (line 484) - inputs (type={type})");
                }

                return null;
            }
        }
    }

    /// <summary>
    ///     Short lower-case phrase for an environmental hit type; fills {Cause} in the environmental quotes ("...one of
    ///     Valheim's many creative ways to die, {Cause}.").
    /// </summary>
    internal static string DescribeCause(HitData.HitType type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.DescribeCause", Number2, $"DeathCauseNames.DescribeCause(type={type})");
        }

        switch (type)
        {
            case HitData.HitType.Burning:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:497", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"burning\" (line 497) - inputs (type={type})");
                }

                return "burning";
            }
            case HitData.HitType.Freezing:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:498", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"freezing\" (line 498) - inputs (type={type})");
                }

                return "freezing";
            }
            case HitData.HitType.Poisoned:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:499", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"poisoning\" (line 499) - inputs (type={type})");
                }

                return "poisoning";
            }
            case HitData.HitType.Smoke:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:500", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"smoke inhalation\" (line 500) - inputs " +
                        $"(type={type})");
                }

                return "smoke inhalation";
            }
            case HitData.HitType.EdgeOfWorld:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:501", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"the edge of the world\" (line 501) - inputs " +
                        $"(type={type})");
                }

                return "the edge of the world";
            }
            case HitData.HitType.CinderFire:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:502", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"cinder fire\" (line 502) - inputs (type={type})");
                }

                return "cinder fire";
            }
            case HitData.HitType.AshlandsLava:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:503", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"taking a dip in lava\" (line 503) - inputs " +
                        $"(type={type})");
                }

                return "taking a dip in lava";
            }
            case HitData.HitType.Incinerator:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:504", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"getting incinerated\" (line 504) - inputs " +
                        $"(type={type})");
                }

                return "getting incinerated";
            }
            case HitData.HitType.Fall:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:505", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"falling\" (line 505) - inputs (type={type})");
                }

                return "falling";
            }
            case HitData.HitType.Self:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:506", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"self-inflicted damage\" (line 506) - inputs " +
                        $"(type={type})");
                }

                return "self-inflicted damage";
            }
            default:
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathCauseNames.DescribeCause:507", Number2,
                        $"DeathCauseNames.DescribeCause: returns \"the elements\" (line 507) - inputs (type={type})");
                }

                return "the elements";
            }
        }
    }
}
