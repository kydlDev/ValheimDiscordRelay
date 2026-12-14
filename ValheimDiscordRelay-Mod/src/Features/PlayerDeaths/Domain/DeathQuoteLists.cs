// DeathQuoteLists.cs - Which quote list belongs to which kind of death

using System;
using System.Diagnostics.CodeAnalysis;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Domain;

/// <summary>
///     Which quote list belongs to which kind of death.
/// </summary>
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
internal static class DeathQuoteLists
{
    private const double Number2 = 2d;

    /// <summary>
    ///     The quote list of a kind of death.
    /// </summary>
    /// <param name="kind">The kind of death.</param>
    /// <returns>The pool to pick the message from.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind has no list (a kind was added without one).</exception>
    internal static QuotePool For(DeathQuoteKind kind)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("DeathQuoteLists.For", Number2, $"DeathQuoteLists.For(kind={kind})");
        }

        switch (kind)
        {
            case DeathQuoteKind.Tree:
            {
                QuotePool result = CrushQuotes.Tree;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:22", Number2,
                        $"DeathQuoteLists.For: returns {result} (line 22)");
                }

                return result;
            }
            case DeathQuoteKind.Cart:
            {
                QuotePool forResult = CrushQuotes.Cart;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:23", Number2,
                        $"DeathQuoteLists.For: returns {forResult} (line 23)");
                }

                return forResult;
            }
            case DeathQuoteKind.Boat:
            {
                QuotePool resultResult = CrushQuotes.Boat;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:24", Number2,
                        $"DeathQuoteLists.For: returns {resultResult} (line 24)");
                }

                return resultResult;
            }
            case DeathQuoteKind.Structure:
            {
                QuotePool resultValue = CrushQuotes.Structure;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:25", Number2,
                        $"DeathQuoteLists.For: returns {resultValue} (line 25)");
                }

                return resultValue;
            }
            case DeathQuoteKind.Stalagmite:
            {
                QuotePool result2 = CrushQuotes.Stalagmite;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:26", Number2,
                        $"DeathQuoteLists.For: returns {result2} (line 26)");
                }

                return result2;
            }
            case DeathQuoteKind.DrawBridge:
            {
                QuotePool result3 = CrushQuotes.DrawBridge;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:27", Number2,
                        $"DeathQuoteLists.For: returns {result3} (line 27)");
                }

                return result3;
            }
            case DeathQuoteKind.Turret:
            {
                QuotePool result4 = CrushQuotes.Turret;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:28", Number2,
                        $"DeathQuoteLists.For: returns {result4} (line 28)");
                }

                return result4;
            }
            case DeathQuoteKind.Catapult:
            {
                QuotePool result5 = CrushQuotes.Catapult;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:29", Number2,
                        $"DeathQuoteLists.For: returns {result5} (line 29)");
                }

                return result5;
            }
            case DeathQuoteKind.Impact:
            {
                QuotePool result6 = CrushQuotes.Impact;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:30", Number2,
                        $"DeathQuoteLists.For: returns {result6} (line 30)");
                }

                return result6;
            }
            case DeathQuoteKind.Swimming:
            {
                QuotePool result7 = WaterQuotes.Swimming;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:31", Number2,
                        $"DeathQuoteLists.For: returns {result7} (line 31)");
                }

                return result7;
            }
            case DeathQuoteKind.AshlandsSea:
            {
                QuotePool result8 = WaterQuotes.AshlandsSea;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("DeathQuoteLists.For:32", Number2,
                        $"DeathQuoteLists.For: returns {result8} (line 32)");
                }

                return result8;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "No quote list for this kind of death.");
        }
    }
}
