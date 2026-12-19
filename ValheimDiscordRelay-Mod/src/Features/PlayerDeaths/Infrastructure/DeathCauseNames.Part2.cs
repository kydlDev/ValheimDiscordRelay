// DeathCauseNames.Part2.cs - more members of DeathCauseNames (class split: no class over 500 lines)

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

internal static partial class DeathCauseNames
{
    private const double Number2 = 2d;

    private static readonly Dictionary<HitData.HitType, string> CauseNames =
        new Dictionary<HitData.HitType, string>
        {
            { HitData.HitType.Drowning, "Drowning" },
            { HitData.HitType.Burning, "Burning" },
            { HitData.HitType.Freezing, "Freezing" },
            { HitData.HitType.Poisoned, "Poison" },
            { HitData.HitType.Water, "Water damage" },
            { HitData.HitType.Smoke, "Smoke" },
            { HitData.HitType.EdgeOfWorld, "Edge of the world" },
            { HitData.HitType.CinderFire, "Cinder fire" },
            { HitData.HitType.AshlandsOcean, "Ashlands ocean" },
            { HitData.HitType.AshlandsLava, "Lava" },
            { HitData.HitType.Incinerator, "Incinerator" },
            { HitData.HitType.Fall, "Fall damage" },
            { HitData.HitType.Self, "Self-inflicted damage" },
            { HitData.HitType.Tree, "Falling tree" },
            { HitData.HitType.Cart, "Cart" },
            { HitData.HitType.Boat, "Boat" },
            { HitData.HitType.Structural, "Collapsing structure" },
            { HitData.HitType.Stalagtite, "Falling stalactite" },
            { HitData.HitType.DrawBridge, "Drawbridge" },
            { HitData.HitType.Turret, "Turret" },
            { HitData.HitType.Catapult, "Catapult" },
            { HitData.HitType.Impact, "Impact damage" }
        };

    private static readonly Dictionary<HitData.HitType, string> CausePhrases =
        new Dictionary<HitData.HitType, string>
        {
            { HitData.HitType.Burning, "burning" },
            { HitData.HitType.Freezing, "freezing" },
            { HitData.HitType.Poisoned, "poisoning" },
            { HitData.HitType.Smoke, "smoke inhalation" },
            { HitData.HitType.EdgeOfWorld, "the edge of the world" },
            { HitData.HitType.CinderFire, "cinder fire" },
            { HitData.HitType.AshlandsLava, "taking a dip in lava" },
            { HitData.HitType.Incinerator, "getting incinerated" },
            { HitData.HitType.Fall, "falling" },
            { HitData.HitType.Self, "self-inflicted damage" }
        };

    /// <summary>
    ///     The English name the weekly report files an environmental death under, from the type of the killing hit. The
    ///     wording of the death message is never used for this: it holds the player's name and random jokes, so
    ///     searching it for words such as "fall" or "fire" misfiled deaths (a falling tree became "Fall damage", lava
    ///     and carts became "Unknown"). Null for a hit type that is not environmental.
    /// </summary>
    internal static string EnvironmentalCauseName(HitData.HitType type)
    {
        string name;
        if (!CauseNames.TryGetValue(type, out name))
        {
            name = null;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.EnvironmentalCauseName", Number2,
                $"DeathCauseNames.EnvironmentalCauseName: returns {name} (line 462) - type={type}");
        }

        return name;
    }

    /// <summary>
    ///     Short lower-case phrase for an environmental hit type; fills {Cause} in the environmental quotes ("...one of
    ///     Valheim's many creative ways to die, {Cause}.").
    /// </summary>
    internal static string DescribeCause(HitData.HitType type)
    {
        string phrase;
        if (!CausePhrases.TryGetValue(type, out phrase))
        {
            phrase = "the elements";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.DescribeCause", Number2,
                $"DeathCauseNames.DescribeCause: returns {phrase} (line 497) - type={type}");
        }

        return phrase;
    }
}
