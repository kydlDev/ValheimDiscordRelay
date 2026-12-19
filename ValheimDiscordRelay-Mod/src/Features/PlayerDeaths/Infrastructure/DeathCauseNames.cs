// DeathCauseNames.cs - How a death cause is named and quoted (split out of DeathMessageBuilder, release gate G04)

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

/// <summary>How a death cause is named and quoted (split out of DeathMessageBuilder, release gate G04).</summary>
internal static partial class DeathCauseNames
{
    private static readonly Dictionary<HitData.HitType, DeathQuoteKind> QuoteKinds =
        new Dictionary<HitData.HitType, DeathQuoteKind>
        {
            { HitData.HitType.Tree, DeathQuoteKind.Tree },
            { HitData.HitType.Cart, DeathQuoteKind.Cart },
            { HitData.HitType.Boat, DeathQuoteKind.Boat },
            { HitData.HitType.Structural, DeathQuoteKind.Structure },
            { HitData.HitType.Stalagtite, DeathQuoteKind.Stalagmite },
            { HitData.HitType.DrawBridge, DeathQuoteKind.DrawBridge },
            { HitData.HitType.Turret, DeathQuoteKind.Turret },
            { HitData.HitType.Catapult, DeathQuoteKind.Catapult },
            { HitData.HitType.Impact, DeathQuoteKind.Impact },
            { HitData.HitType.Drowning, DeathQuoteKind.Swimming },
            { HitData.HitType.Water, DeathQuoteKind.Swimming },
            { HitData.HitType.AshlandsOcean, DeathQuoteKind.AshlandsSea }
        };

    /// <summary>The environmental hit types whose death is worded by DescribeCause.</summary>
    private static readonly HashSet<HitData.HitType> EnvironmentalTypes = new HashSet<HitData.HitType>
    {
        HitData.HitType.Burning,
        HitData.HitType.Freezing,
        HitData.HitType.Poisoned,
        HitData.HitType.Smoke,
        HitData.HitType.EdgeOfWorld,
        HitData.HitType.CinderFire,
        HitData.HitType.AshlandsLava,
        HitData.HitType.Incinerator,
        HitData.HitType.Fall,
        HitData.HitType.Self
    };

    /// <summary>
    ///     Which death has a quote list of its own: crushing by a tree, cart, boat, structure, stone spike, drawbridge,
    ///     turret, catapult or impact, and dying in water (ordinary or the boiling Ashlands sea). Null for every other
    ///     hit type.
    /// </summary>
    internal static DeathQuoteKind? QuoteKindOf(HitData.HitType type)
    {
        DeathQuoteKind? quoteKindOf = null;

        DeathQuoteKind found;
        if (QuoteKinds.TryGetValue(type, out found))
        {
            quoteKindOf = found;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.QuoteKindOf", Number2,
                $"DeathCauseNames.QuoteKindOf: returns {quoteKindOf} (line 405) - type={type}");
        }

        return quoteKindOf;
    }

    internal static string ResolveEnvironmentalDeath(HitData hit, string player)
    {
        string death = null;

        if (hit != null)
        {
            DeathQuoteKind? kind = QuoteKindOf(hit.m_hitType);
            if (kind.HasValue)
            {
                death = DeathQuotes.PickKind(player, kind.Value);
            }
            else if (EnvironmentalTypes.Contains(hit.m_hitType))
            {
                death = DeathQuotes.PickEnvironmental(player, DescribeCause(hit.m_hitType));
            }
            else
            {
                // Not an environmental hit: another part names the death.
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath", Number2,
                $"DeathCauseNames.ResolveEnvironmentalDeath: returns {death} (line 430) - hit={hit}, player={player}");
        }

        return death;
    }
}
