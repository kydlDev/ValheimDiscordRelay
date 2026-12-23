// DeathQuoteLists.cs - Which quote list belongs to which kind of death

using System;
using System.Collections.Generic;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Domain;

/// <summary>
///     Which quote list belongs to which kind of death.
/// </summary>
internal static class DeathQuoteLists
{
    private const double LogSeconds = 2d;

    private static readonly Dictionary<DeathQuoteKind, Func<QuotePool>> Pools = new()
    {
        { DeathQuoteKind.Tree, () => CrushQuotes.Tree },
        { DeathQuoteKind.Cart, () => CrushQuotes.Cart },
        { DeathQuoteKind.Boat, () => CrushQuotes.Boat },
        { DeathQuoteKind.Structure, () => CrushQuotes.Structure },
        { DeathQuoteKind.Stalagmite, () => CrushQuotes.Stalagmite },
        { DeathQuoteKind.DrawBridge, () => CrushQuotes.DrawBridge },
        { DeathQuoteKind.Turret, () => CrushQuotes.Turret },
        { DeathQuoteKind.Catapult, () => CrushQuotes.Catapult },
        { DeathQuoteKind.Impact, () => CrushQuotes.Impact },
        { DeathQuoteKind.Swimming, () => WaterQuotes.Swimming },
        { DeathQuoteKind.AshlandsSea, () => WaterQuotes.AshlandsSea }
    };

    /// <summary>
    ///     The quote list of a kind of death.
    /// </summary>
    /// <param name="kind">The kind of death.</param>
    /// <returns>The pool to pick the message from.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind has no list (a kind was added without one).</exception>
    internal static QuotePool For(DeathQuoteKind kind)
    {
        Func<QuotePool> pool;
        if (!Pools.TryGetValue(kind, out pool))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "No quote list for this kind of death.");
        }

        QuotePool quotes = pool();
        if (RuleLog.IsOn())
        {
            RuleLog.Every("DeathQuoteLists.For", LogSeconds, $"DeathQuoteLists.For: kind={kind}: returns {quotes}");
        }

        return quotes;
    }
}
