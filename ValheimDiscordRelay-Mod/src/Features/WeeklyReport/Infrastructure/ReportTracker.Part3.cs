// ReportTracker.Part3.cs - more members of ReportTracker (class split: no class over 500 lines)

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportTracker
{
    /// <summary>A word of the death message and the cause it means; the first match counts.</summary>
    private static readonly string[][] CauseWords =
    {
        new[] { "drown", "Drowning" }, new[] { "tree", "Falling tree" }, new[] { "fall", "Fall damage" },
        new[] { "fell", "Fall damage" }, new[] { "poison", "Poison" }, new[] { "burn", "Burning" },
        new[] { "fire", "Burning" }, new[] { "smoke", "Smoke" }, new[] { "freez", "Freezing" },
        new[] { "frost", "Freezing" }, new[] { "starv", "Starvation" }, new[] { "impact", "Impact damage" }
    };

    /// <summary>
    ///     The cause of death for the report: the killer's name (already English, or a key for the server to finish),
    ///     or for a death without a killer the environmental cause the game's hit type gave ("Drowning", "Fall
    ///     damage"...). Only when neither is known is the death text searched for a keyword, as a last resort (with the
    ///     player's own name taken out of it first, so a player called "Firebeard" cannot turn a drowning into a fire
    ///     death).
    /// </summary>
    private static string ResolveDeathCause(string killerName, string deathText, string environmentCause,
        string playerName)
    {
        string mob = BossCatalog.StripTags(killerName ?? string.Empty).Trim();
        string environment = BossCatalog.StripTags(environmentCause ?? string.Empty).Trim();
        string named = mob.Length > 0 ? mob : environment;
        string cause = named.Length > 0 ? BossCatalog.CapitalizeFirst(named) : CauseInText(deathText, playerName);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveDeathCause", LogSeconds,
                $"ReportTracker.ResolveDeathCause: killer={killerName}, environment={environmentCause}: returns " +
                $"{cause}");
        }

        return cause;
    }

    /// <summary>
    ///     The first word of <see cref="CauseWords" /> in the death message (without the player's name, which may hold
    ///     such a word).
    /// </summary>
    private static string CauseInText(string deathText, string playerName)
    {
        string text = deathText ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(playerName))
        {
            text = text.Replace(playerName, " ");
        }

        text = text.ToLowerInvariant();
        string[] found = Array.Find(CauseWords, entry => text.Contains(entry[0]));
        string cause = found == null ? "Unknown / environment" : found[1];
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.CauseInText", LogSeconds,
                $"ReportTracker.CauseInText: text={text}: returns {cause}");
        }

        return cause;
    }
}
