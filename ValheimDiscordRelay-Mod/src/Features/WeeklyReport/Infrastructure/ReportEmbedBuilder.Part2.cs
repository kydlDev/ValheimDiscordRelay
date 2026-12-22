// ReportEmbedBuilder.Part2.cs - more members of ReportEmbedBuilder (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportEmbedBuilder
{
    private const double Number2 = 2d;

    private static TabContent BuildBossesTab(ReportSnapshot snapshot)
    {
        var tab = new TabContent
        {
            Name = "Bosses",
            Color = ColorBosses,
            Legend = "Kills = players that boss killed before it fell \u00B7 Times are in your own time zone"
        };

        // Newest first, like the window; the same boss killed twice is two entries.
        var kills = new List<ReportBossKill>(snapshot.BossKills);
        kills.Sort((a, b) => b.TimeUtc.CompareTo(a.TimeUtc));
        tab.Fields.AddRange(kills.ConvertAll(BossField));
        if (kills.Count == 0)
        {
            tab.Note = "No bosses were defeated this week.";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BuildBossesTab", Number2,
                $"ReportEmbedBuilder.BuildBossesTab: {kills.Count} kill(s): returns {tab}");
        }

        return tab;
    }

    private static EmbedField BossField(ReportBossKill kill)
    {
        string boss = BossCatalog.EscapeDiscordMarkdown(string.IsNullOrEmpty(kill.Boss) ? "Unknown boss" : kill.Boss);
        string killer = string.IsNullOrEmpty(kill.Killer) ? "-" : BossCatalog.EscapeDiscordMarkdown(kill.Killer);
        bool counted = kill.HighestHit > 0.0 || kill.PlayerKills > 0;
        string value = "**Killing blow:** " + killer +
                       "\n**Highest hit received:** " + ReportEmbedText.FormatBossHit(kill) +
                       "\n**Kills:** " + (counted ? Number(kill.PlayerKills) : "-") +
                       "\n**When:** " + ReportEmbedText.FormatWhen(kill.TimeUtc);
        var field = new EmbedField(boss, value, false);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.BossField", Number2,
                $"ReportEmbedBuilder.BossField: boss={boss}: returns {value}");
        }

        return field;
    }

    private static string BuildDescription(ReportSnapshot snapshot, string serverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildDescription", Number2,
                $"Column.BuildDescription(snapshot={snapshot}, serverName={serverName})");
        }

        DateTimeOffset from = snapshot.StartUtc.ToLocalTime();
        DateTimeOffset to = snapshot.EndUtc.ToLocalTime();

        string range = from.ToString("d MMM", CultureInfo.InvariantCulture) + " – " +
                       to.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

        // The server name is bold, like in every other message that mentions it.
        {
            string buildDescription = "**" + BossCatalog.EscapeDiscordMarkdown(serverName) + "** · " + range;
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildDescription:403", Number2,
                    $"Column.BuildDescription: returns {buildDescription} (line 403)");
            }

            return buildDescription;
        }
    }

    /// <summary>The players who died most first, ties alphabetical (the order of the window).</summary>
    private static void SortByDeaths(List<ReportPlayer> players)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.SortByDeaths", Number2, $"Column.SortByDeaths(players={players})");
        }

        players.Sort((a, b) =>
        {
            int byDeaths = b.Deaths.CompareTo(a.Deaths);
            {
                int sortByDeaths = byDeaths != 0
                    ? byDeaths
                    : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Column.SortByDeaths:487", Number2,
                        $"Column.SortByDeaths: returns {sortByDeaths} (line 487)");
                }

                return sortByDeaths;
            }
        });
    }

    private static void AddOmittedNote(TabContent tab, int omitted)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.AddOmittedNote", Number2, $"Column.AddOmittedNote(tab={tab}, omitted={omitted})");
        }

        if (omitted > 0)
        {
            tab.Fields.Add(new EmbedField("…",
                "and " + Number(omitted) + " more " + (omitted == 1 ? "player" : "players") + " not shown", false));
        }
    }
}
