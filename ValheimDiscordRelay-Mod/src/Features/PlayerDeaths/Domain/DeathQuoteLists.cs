using System;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Client;

/// <summary>
/// Which quote list belongs to which kind of death.
/// </summary>
internal static class DeathQuoteLists
{
    /// <summary>
    /// The quote list of a kind of death.
    /// </summary>
    /// <param name="kind">The kind of death.</param>
    /// <returns>The pool to pick the message from.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind has no list (a kind was added without one).</exception>
    internal static QuotePool For(DeathQuoteKind kind)
    {
        if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For", 2d, $"DeathQuoteLists.For(kind={kind})");
        switch (kind)
        {
            case DeathQuoteKind.Tree: { var returnedAt22 = CrushQuotes.Tree; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:22", 2d, $"DeathQuoteLists.For: returns {returnedAt22} (line 22)"); return returnedAt22; }
            case DeathQuoteKind.Cart: { var returnedAt23 = CrushQuotes.Cart; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:23", 2d, $"DeathQuoteLists.For: returns {returnedAt23} (line 23)"); return returnedAt23; }
            case DeathQuoteKind.Boat: { var returnedAt24 = CrushQuotes.Boat; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:24", 2d, $"DeathQuoteLists.For: returns {returnedAt24} (line 24)"); return returnedAt24; }
            case DeathQuoteKind.Structure: { var returnedAt25 = CrushQuotes.Structure; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:25", 2d, $"DeathQuoteLists.For: returns {returnedAt25} (line 25)"); return returnedAt25; }
            case DeathQuoteKind.Stalagmite: { var returnedAt26 = CrushQuotes.Stalagmite; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:26", 2d, $"DeathQuoteLists.For: returns {returnedAt26} (line 26)"); return returnedAt26; }
            case DeathQuoteKind.DrawBridge: { var returnedAt27 = CrushQuotes.DrawBridge; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:27", 2d, $"DeathQuoteLists.For: returns {returnedAt27} (line 27)"); return returnedAt27; }
            case DeathQuoteKind.Turret: { var returnedAt28 = CrushQuotes.Turret; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:28", 2d, $"DeathQuoteLists.For: returns {returnedAt28} (line 28)"); return returnedAt28; }
            case DeathQuoteKind.Catapult: { var returnedAt29 = CrushQuotes.Catapult; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:29", 2d, $"DeathQuoteLists.For: returns {returnedAt29} (line 29)"); return returnedAt29; }
            case DeathQuoteKind.Impact: { var returnedAt30 = CrushQuotes.Impact; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:30", 2d, $"DeathQuoteLists.For: returns {returnedAt30} (line 30)"); return returnedAt30; }
            case DeathQuoteKind.Swimming: { var returnedAt31 = WaterQuotes.Swimming; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:31", 2d, $"DeathQuoteLists.For: returns {returnedAt31} (line 31)"); return returnedAt31; }
            case DeathQuoteKind.AshlandsSea: { var returnedAt32 = WaterQuotes.AshlandsSea; if (RuleLog.IsOn()) RuleLog.Every("DeathQuoteLists.For:32", 2d, $"DeathQuoteLists.For: returns {returnedAt32} (line 32)"); return returnedAt32; }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "No quote list for this kind of death.");
        }
    }
}
