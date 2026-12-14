// ReportEmbedBuilder.Part2.cs - more members of ReportEmbedBuilder (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportEmbedBuilder
{
    private const double Number2 = 2d;

    private static TabContent BuildBossesTab(ReportSnapshot snapshot)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildBossesTab", Number2, $"Column.BuildBossesTab(snapshot={snapshot})");
        }

        var tab = new TabContent
        {
            Name = "Bosses",
            Color = ColorBosses,
            Legend = "Kills = players that boss killed before it fell · Times are in your own time zone"
        };

        if (snapshot.BossKills.Count == 0)
        {
            tab.Note = "No bosses were defeated this week.";
            {
                TabContent buildBossesTab = tab;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Column.BuildBossesTab:335", Number2,
                        $"Column.BuildBossesTab: returns {buildBossesTab} (line 335)");
                }

                return buildBossesTab;
            }
        }

        // Newest first, like the window; the same boss killed twice is two entries.
        var kills = new List<ReportBossKill>(snapshot.BossKills);
        kills.Sort((a, b) =>
        {
            {
                int buildBossesTabResult = b.TimeUtc.CompareTo(a.TimeUtc);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Column.BuildBossesTab:340", Number2,
                        $"Column.BuildBossesTab: returns {buildBossesTabResult} (line 340)");
                }

                return buildBossesTabResult;
            }
        });

        foreach (ReportBossKill kill in kills)
        {
            string killer = string.IsNullOrEmpty(kill.Killer) ? "-" : BossCatalog.EscapeDiscordMarkdown(kill.Killer);
            bool details = kill.HighestHit > 0.0;

            var value = new StringBuilder();
            value.Append("**Killing blow:** ").Append(killer).Append('\n');
            value.Append("**Highest hit received:** ").Append(ReportEmbedText.FormatBossHit(kill)).Append('\n');
            value.Append("**Kills:** ").Append(details || kill.PlayerKills > 0 ? Number(kill.PlayerKills) : "-")
                .Append('\n');
            value.Append("**When:** ").Append(ReportEmbedText.FormatWhen(kill.TimeUtc));

            tab.Fields.Add(new EmbedField(
                BossCatalog.EscapeDiscordMarkdown(string.IsNullOrEmpty(kill.Boss) ? "Unknown boss" : kill.Boss),
                value.ToString(), false));
        }

        {
            TabContent buildBossesTabValue = tab;
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildBossesTab:357", Number2,
                    $"Column.BuildBossesTab: returns {buildBossesTabValue} (line 357)");
            }

            return buildBossesTabValue;
        }
    }

    private static string BuildDescription(ReportSnapshot snapshot, string serverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildDescription", Number2,
                $"Column.BuildDescription(snapshot={snapshot}, serverName={serverName})");
        }

        DateTime from = snapshot.StartUtc.ToLocalTime();
        DateTime to = snapshot.EndUtc.ToLocalTime();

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
