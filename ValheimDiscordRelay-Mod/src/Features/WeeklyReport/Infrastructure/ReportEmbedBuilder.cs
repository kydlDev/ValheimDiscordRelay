// ReportEmbedBuilder.cs - Turns a ReportSnapshot into the webhook JSON of the weekly report: one Discord message ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     Turns a ReportSnapshot into the webhook JSON of the weekly report: one Discord message (one embed) per tab of
///     the in-game report window, in the same order and with the same columns:
///     1. Players summary (players joined, bosses defeated, highest damage) + a table: Player | Mobs killed | Bosses
///     killed | Deaths | Total damage
///     2. Bosses one block per boss kill (the same boss killed twice is two blocks): Killing blow, Highest hit
///     received, Kills, When
///     3. Mobs killed "Top 5 most mobs killed on the server" (Name of mob | Amount | Highest hit received | By who),
///     then "Top 5 most mobs killed by X" for every player (Name of mob | Amount | Highest hit received)
///     4. Killer mobs "Top 5 mobs that killed players on the server" (Name of mob | Amount | Most deaths by whom,
///     bosses included), then "Top 5 mobs that killed X" for every player (Name of mob | Amount)
///     5. Death causes "Most common death causes on the server" (Cause name | Finishing hit/damage | Amount | Highest
///     amount by who), then "Most common death causes by player X" (Cause name | Finishing hit/damage | Amount)
///     6. Highest hits each player's biggest single hit: damage, weapon and enemy Everything is tracked in full by
///     ReportStats; only the top 5 of every ranking is shown here. Tables are monospace (a Discord code block). No cell
///     is ever cut with "...": a cell that is wider than its column wraps onto a second (third...) line of the same
///     row, and a column is as wide as its longest text needs, up to a limit. Discord limits respected: 1024 characters
///     per field value, 25 fields and 6000 characters per embed. A tab that does not fit in one message continues in
///     the next one ("(2/3)"); nothing is dropped, except past MaxMessages in all. Pure formatting: it never touches
///     the game, the config (except the webhook name) or the network.
/// </summary>
internal static partial class ReportEmbedBuilder
{
    private const double Number23 = 2d;

    // Discord allows 1024 per field value and 6000 per embed; a margin is kept on both.
    private const int FieldValueBudget = 1000;
    private const int MaxEmbedChars = 5600;
    private const int MaxFields = 25;

    /// <summary>
    ///     The most messages one report is split into. Only a server with very many players gets near it.
    /// </summary>
    private const int MaxMessages = 24;

    internal const int TopCount = 5;
    private const int MaxPlayerTablesPerTab = 40;
    private const int MaxPlayerRows = 150;
    internal const int MaxBossListChars = 700;

    // Column widths of the monospace tables, in characters.
    private const int MinNameWidth = 11; // "Name of mob"
    private const int MaxNameWidth = 22;
    private const int AmountWidth = 6;
    private const int HitWidth = 11; // "Highest hit"
    private const int MaxWhoWidth = 18;
    private const int PlayerNameMaxWidth = 18;

    internal const long UnixEpochTicks = 621355968000000000L;

    private const int ColorPlayers = 0x3498DB;
    private const int ColorBosses = 0xE67E22;
    private const int ColorMobsKilled = 0x2ECC71;
    private const int ColorKillerMobs = 0xE74C3C;
    private const int ColorDeathCauses = 0x9B59B6;
    private const int ColorHighestHits = 0xF1C40F;

    // ---------------------------------------------------------------- entry point

    /// <summary>
    ///     Builds the complete webhook payloads of the report, in the order they are to be posted.
    /// </summary>
    /// <param name="snapshot">The statistics to report.</param>
    /// <param name="serverName">The server's display name (shown in bold).</param>
    /// <param name="isTest">True for the "Send Test Report" debug helper; the title says so.</param>
    /// <returns>One JSON body per Discord message. Never empty.</returns>
    internal static List<string> BuildMessages(ReportSnapshot snapshot, string serverName, bool isTest)
    {
        var tabs = new List<TabContent>();
        tabs.Add(BuildPlayersTab(snapshot));
        tabs.Add(BuildBossesTab(snapshot));
        tabs.Add(BuildMobsKilledTab(snapshot));
        tabs.Add(BuildKillerMobsTab(snapshot));
        tabs.Add(BuildDeathCausesTab(snapshot));
        tabs.Add(BuildHighestHitsTab(snapshot));

        string title = isTest ? "Weekly report (test)" : "Weekly report";
        string description = BuildDescription(snapshot, serverName);

        // Every tab is cut into pages first, so the total is known before anything is written.
        var pagesOfTab = new List<List<List<EmbedField>>>();
        int totalPages = 0;
        foreach (TabContent tab in tabs)
        {
            List<List<EmbedField>> pages = Paginate(tab, title, description);
            pagesOfTab.Add(pages);
            totalPages += pages.Count;
        }

        var messages = new List<string>();
        bool truncated = totalPages > MaxMessages;

        for (int t = 0; t < tabs.Count && messages.Count < MaxMessages; t++)
        {
            AddTabMessages(messages, snapshot, tabs[t], pagesOfTab[t], title, description, truncated);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildMessages", Number23,
                $"Column.BuildMessages: returns {messages} (line 171) - messages={messages.Count}, " +
                $"pages={totalPages}, isTest={isTest}");
        }

        return messages;
    }

    /// <summary>One message per page of the tab, as long as the report has room for messages.</summary>
    private static void AddTabMessages(List<string> messages, ReportSnapshot snapshot, TabContent tab,
        List<List<EmbedField>> pages, string title, string description, bool truncated)
    {
        for (int p = 0; p < pages.Count && messages.Count < MaxMessages; p++)
        {
            string footer = tab.Legend;
            if (pages.Count > 1)
            {
                footer += " · Page " + PageOf(p, pages.Count);
            }

            if (truncated && messages.Count == MaxMessages - 1)
            {
                footer += " · More pages not shown";
            }

            string pageTitle = title + " — " + tab.Name;
            if (pages.Count > 1)
            {
                pageTitle += " (" + PageOf(p, pages.Count) + ")";
            }

            string pageDescription = description;
            if (tab.Note.Length > 0 && pages[p].Count == 0)
            {
                pageDescription += "\n\n" + tab.Note;
            }

            messages.Add(BuildPayload(snapshot, pageTitle, pageDescription, tab.Color, pages[p], footer));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.AddTabMessages", Number23,
                $"Column.AddTabMessages: tab={tab.Name}, pages={pages.Count}, messages={messages.Count}");
        }
    }

    /// <summary>"2/3" for the page with the zero-based index 1 of 3.</summary>
    private static string PageOf(int index, int count)
    {
        string text = (index + 1).ToString(CultureInfo.InvariantCulture) + "/" +
                      count.ToString(CultureInfo.InvariantCulture);

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.PageOf", Number23, $"Column.PageOf: returns {text} (line 140)");
        }

        return text;
    }

    // ---------------------------------------------------------------- Discord limits

    /// <summary>
    ///     Cuts the fields of a tab into messages that each stay within Discord's limits (25 fields, the character
    ///     budget). A tab always has at least one page, even when it has no fields.
    /// </summary>
    private static List<List<EmbedField>> Paginate(TabContent tab, string title, string description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.Paginate", Number23,
                $"Column.Paginate(tab={tab}, title={title}, description={description})");
        }

        // Title (with " (n/m)"), description, footer (with the page text): what the fields share the budget with.
        int fixedChars = title.Length + tab.Name.Length + 20 + description.Length + tab.Legend.Length + 40;

        var pages = new List<List<EmbedField>>();
        var current = new List<EmbedField>();
        int used = fixedChars;

        foreach (EmbedField field in tab.Fields)
        {
            int size = field.Name.Length + field.Value.Length;
            if (current.Count > 0 && (current.Count >= MaxFields || used + size > MaxEmbedChars))
            {
                pages.Add(current);
                current = new List<EmbedField>();
                used = fixedChars;
            }

            current.Add(field);
            used += size;
        }

        pages.Add(current);
        {
            List<List<EmbedField>> paginate = pages;
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.Paginate:205", Number23, $"Column.Paginate: returns {paginate} (line 205)");
            }

            return paginate;
        }
    }

    private static string BuildPayload(ReportSnapshot snapshot, string title, string description, int color,
        List<EmbedField> fields, string footer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildPayload", Number23,
                $"Column.BuildPayload(snapshot={snapshot}, title={title}, description={description}, color={color}, " +
                $"fields={fields}, footer={footer})");
        }

        var sb = new StringBuilder(2048);

        sb.Append("{\"username\":\"").Append(Esc(ReportConfig.WebhookName)).Append('"');
        sb.Append(",\"allowed_mentions\":{\"parse\":[]}");
        sb.Append(",\"embeds\":[{");
        sb.Append("\"title\":\"").Append(Esc(title)).Append('"');
        sb.Append(",\"description\":\"").Append(Esc(description)).Append('"');
        sb.Append(",\"color\":").Append(color.ToString(CultureInfo.InvariantCulture));

        sb.Append(",\"fields\":[");
        bool first = true;
        foreach (EmbedField field in fields)
        {
            AppendField(sb, ref first, field.Name, field.Value, field.Inline);
        }

        sb.Append(']');

        sb.Append(",\"footer\":{\"text\":\"").Append(Esc(footer)).Append("\"}");
        sb.Append(",\"timestamp\":\"")
            .Append(snapshot.EndUtc.ToUniversalTime()
                .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture))
            .Append('"');

        sb.Append("}]}");
        {
            string toString = sb.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.BuildPayload:232", Number23,
                    $"Column.BuildPayload: returns {toString} (line 232)");
            }

            return toString;
        }
    }

    // ---------------------------------------------------------------- tab 1: Players

    private static TabContent BuildPlayersTab(ReportSnapshot snapshot)
    {
        var tab = new TabContent
        {
            Name = "Players",
            Color = ColorPlayers,
            Legend = "Mob kills and damage are counted for players running the mod"
        };

        tab.Fields.Add(new EmbedField("Players joined", snapshot.JoinedCount.ToString(CultureInfo.InvariantCulture),
            true));
        tab.Fields.Add(new EmbedField("Bosses defeated", ReportEmbedText.BuildBossesValue(snapshot), true));
        tab.Fields.Add(new EmbedField("Highest damage dealt", ReportEmbedText.BuildTopDamageValue(snapshot), true));

        List<ReportPlayer> rows = ActivePlayers(snapshot);

        if (rows.Count == 0)
        {
            tab.Fields.Add(new EmbedField("Players", "No players were active this week.", false));
        }
        else
        {
            // Most kills first, then most deaths, then alphabetical.
            rows.Sort(ComparePlayers);
            AddPlayersTable(tab, rows);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.BuildPlayersTab", Number23,
                $"Column.BuildPlayersTab: returns {tab} (line 317) - rows={rows.Count}");
        }

        return tab;
    }

    /// <summary>
    ///     Every player who took part: joined, killed something, died or dealt damage (the same rule as the window).
    /// </summary>
    private static List<ReportPlayer> ActivePlayers(ReportSnapshot snapshot)
    {
        var rows = new List<ReportPlayer>();
        foreach (ReportPlayer player in snapshot.Players)
        {
            bool tookPart = player.Joined || player.MobKills > 0 || player.Deaths > 0;
            if (tookPart || player.BossesKilled > 0 || player.Damage > 0.0)
            {
                rows.Add(player);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.ActivePlayers", Number23,
                $"Column.ActivePlayers: returns {rows.Count} players (line 250)");
        }

        return rows;
    }

    private static int ComparePlayers(ReportPlayer a, ReportPlayer b)
    {
        int result = b.MobKills.CompareTo(a.MobKills);

        if (result == 0)
        {
            result = b.Deaths.CompareTo(a.Deaths);
        }

        if (result == 0)
        {
            result = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.ComparePlayers", Number23,
                $"Column.ComparePlayers: returns {result} (line 270) - a={a.Name}, b={b.Name}");
        }

        return result;
    }

    private static void AddPlayersTable(TabContent tab, List<ReportPlayer> rows)
    {
        int hidden = 0;
        if (rows.Count > MaxPlayerRows)
        {
            hidden = rows.Count - MaxPlayerRows;
            rows.RemoveRange(MaxPlayerRows, hidden);
        }

        var names = new List<string>();
        foreach (ReportPlayer player in rows)
        {
            names.Add(player.Name);
        }

        Column[] columns =
        {
            new("Player", FitWidth(6, PlayerNameMaxWidth, names), false),
            new("Mobs killed", 6, true),
            new("Bosses killed", 6, true),
            new("Deaths", 6, true),
            new("Total damage", 8, true)
        };

        var cells = new List<string[]>();
        foreach (ReportPlayer player in rows)
        {
            cells.Add(new[]
            {
                player.Name,
                Number(player.MobKills),
                Number(player.BossesKilled),
                Number(player.Deaths),
                Number(Math.Round(player.Damage))
            });
        }

        AddTable(tab, "Players", columns, cells);

        if (hidden > 0)
        {
            tab.Fields.Add(new EmbedField("…", "and " + Number(hidden) + " more players not shown", false));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Column.AddPlayersTable", Number23,
                $"Column.AddPlayersTable: rows={rows.Count}, hidden={hidden}");
        }
    }

    // ---------------------------------------------------------------- tab 2: Bosses

    // ---------------------------------------------------------------- summary pieces (Players tab)

    // ---------------------------------------------------------------- rankings

    private sealed class EmbedField
    {
        private const int Number1024 = 1024;
        private const int Number249 = 249;

        private const int Number1023 = 1023;
        private const int Number250 = 250;
        private const double Number22 = 2d;

        internal readonly bool Inline;
        internal readonly string Name;
        internal readonly string Value;

        internal EmbedField(string name, string value, bool inline)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("EmbedField.EmbedField", Number22,
                    $"EmbedField.EmbedField(name={name}, value={value}, inline={inline})");
            }

            name = name.Replace('\r', ' ').Replace('\n', ' ');
            Name = name.Length > Number250 ? name.Substring(0, Number249) + "…" : name;
            // Safety net: Discord rejects the whole message when one value is over 1024 characters.
            Value = value != null && value.Length > Number1024
                ? value.Substring(0, Number1023) + "…"
                : value ?? string.Empty;
            Inline = inline;
        }
    }

    /// <summary>The content of one tab, before it is cut into messages.</summary>
    private sealed class TabContent
    {
        internal readonly List<EmbedField> Fields = new();
        internal int Color;
        internal string Legend;
        internal string Name;
        internal string Note = string.Empty; // shown under the description when there is nothing else to show
    }

    private sealed class Column
    {
        private const double ColumnLogRate = 2d;

        internal readonly string Header;
        internal readonly bool Right;
        internal readonly int Width;

        internal Column(string header, int width, bool right)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Column.Column", ColumnLogRate,
                    $"Column.Column(header={header}, width={width}, right={right})");
            }

            Header = header;
            Width = width;
            Right = right;
        }
    }
}
