// BossShoutQuotes.cs - The short lines said in the in-game chat when a boss dies. Placeholder: {Boss}, the ...

using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;

namespace ValheimDiscordRelay.Features.BossDeath.Domain;

/// <summary>
///     The short lines said in the in-game chat when a boss dies. Placeholder: {Boss}, the boss's name. Pure logic, no
///     game types.
/// </summary>
internal static class BossShoutQuotes
{
    private const double LogSeconds = 2d;

    internal static readonly QuotePool Pool = new(
        "{Boss} has fallen!",
        "{Boss} has been slain. The ground is a little quieter now.",
        "{Boss} is dead. Odin nods, slowly.",
        "{Boss} has been defeated! Time for a feast.",
        "The mighty {Boss} has met its end. Skål!");

    /// <summary>A random line for this boss.</summary>
    /// <param name="boss">The boss's name.</param>
    internal static string Pick(string boss)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossShoutQuotes.Pick", LogSeconds, $"BossShoutQuotes.Pick(boss={boss})");
        }

        {
            string pick = Pool.Pick().Replace("{Boss}", boss);
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossShoutQuotes.Pick:23", LogSeconds, $"BossShoutQuotes.Pick: returns {pick} (line 23)");
            }

            return pick;
        }
    }
}
