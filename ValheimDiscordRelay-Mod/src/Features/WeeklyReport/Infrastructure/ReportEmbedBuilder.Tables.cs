// ReportEmbedBuilder.Tables.cs - Adds a table to the tab as one field (more when it does not fit in one; the header is
// ...

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportEmbedBuilder
{
    private const int CodeFenceLength = 8;

    // ---------------------------------------------------------------- monospace tables

    /// <summary>
    ///     Adds a table to the tab as one field (more when it does not fit in one; the header is repeated).
    /// </summary>
    private static void AddTable(TabContent tab, string title, Column[] columns, List<string[]> rows)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddTable", LogSeconds,
                $"ReportEmbedBuilder.AddTable(tab={tab}, title={title}, columns={columns}, rows={rows})");
        }

        List<string> chunks = RenderTable(columns, rows);
        for (int i = 0; i < chunks.Count; i++)
        {
            tab.Fields.Add(new EmbedField(i == 0 ? title : title + " (cont.)", chunks[i], false));
        }
    }

    /// <summary>
    ///     Draws a table in a code block. Every cell wraps inside its column (at spaces; a word longer than the column
    ///     is split), and a row is as many lines high as its tallest cell. The header wraps the same way, and is
    ///     underlined.
    /// </summary>
    /// <returns>One fenced block per field; several when the rows do not fit in one field.</returns>
    private static List<string> RenderTable(Column[] columns, List<string[]> rows)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.RenderTable", LogSeconds,
                $"ReportEmbedBuilder.RenderTable(columns={columns}, rows={rows})");
        }

        var chunks = new List<string>();

        int totalWidth = 2 * (columns.Length - 1);
        foreach (Column column in columns)
        {
            totalWidth += column.Width;
        }

        string header = RenderRow(columns, HeaderCells(columns)) + "\n" + new string('-', totalWidth);

        var current = new StringBuilder(header);
        int rowsInCurrent = 0;

        foreach (string[] cells in rows)
        {
            string block = RenderRow(columns, cells);

            // 8 = the opening and closing code fences with their line breaks.
            if (rowsInCurrent > 0 && current.Length + 1 + block.Length + CodeFenceLength > FieldValueBudget)
            {
                chunks.Add(Fence(current.ToString()));
                current.Length = 0;
                current.Append(header);
                rowsInCurrent = 0;
            }

            current.Append('\n').Append(block);
            rowsInCurrent++;
        }

        chunks.Add(Fence(current.ToString()));
        {
            List<string> renderTable = chunks;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.RenderTable:62", LogSeconds,
                    $"ReportEmbedBuilder.RenderTable: returns {renderTable} (line 62)");
            }

            return renderTable;
        }
    }

    private static string[] HeaderCells(Column[] columns)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.HeaderCells", LogSeconds,
                $"ReportEmbedBuilder.HeaderCells(columns={columns})");
        }

        string[] cells = new string[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            cells[i] = columns[i].Header;
        }

        {
            string[] headerCells = cells;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.HeaderCells:72", LogSeconds,
                    $"ReportEmbedBuilder.HeaderCells: returns {headerCells} (line 72)");
            }

            return headerCells;
        }
    }

    /// <summary>
    ///     One table row: as many lines as its tallest (wrapped) cell needs, columns separated by two spaces.
    /// </summary>
    private static string RenderRow(Column[] columns, string[] cells)
    {
        var wrapped = new List<string>[columns.Length];
        int height = 1;
        for (int c = 0; c < columns.Length; c++)
        {
            wrapped[c] = WrapCell(c < cells.Length ? cells[c] : string.Empty, columns[c].Width);
            height = Math.Max(height, wrapped[c].Count);
        }

        string[] lines = new string[height];
        for (int line = 0; line < height; line++)
        {
            lines[line] = RenderLine(columns, wrapped, line);
        }

        string row = string.Join("\n", lines);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.RenderRow", LogSeconds,
                $"ReportEmbedBuilder.RenderRow: cells={cells.Length}: returns {row}");
        }

        return row;
    }

    /// <summary>Expected outcome: one text line of a table row, each part padded to the width of its column.</summary>
    private static string RenderLine(Column[] columns, List<string>[] wrapped, int line)
    {
        string[] parts = new string[columns.Length];
        for (int c = 0; c < columns.Length; c++)
        {
            string part = line < wrapped[c].Count ? wrapped[c][line] : string.Empty;
            parts[c] = columns[c].Right ? part.PadLeft(columns[c].Width) : part.PadRight(columns[c].Width);
        }

        string text = string.Join("  ", parts).TrimEnd();
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.RenderLine", LogSeconds,
                $"ReportEmbedBuilder.RenderLine: line={line}: returns {text}");
        }

        return text;
    }

    /// <summary>
    ///     Splits a cell's text into lines of at most <paramref name="width" /> characters: at spaces where possible,
    ///     inside a word only when the word alone is longer than the column. Nothing is ever dropped or replaced by
    ///     "...".
    /// </summary>
    internal static List<string> WrapCell(string text, int width)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        foreach (string word in TableText(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            AddWord(lines, line, word, Math.Max(1, width));
        }

        if (line.Length > 0 || lines.Count == 0)
        {
            lines.Add(line.ToString());
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.WrapCell", LogSeconds,
                $"ReportEmbedBuilder.WrapCell: text={text}, width={width}: returns {lines.Count} line(s)");
        }

        return lines;
    }

    /// <summary>
    ///     Adds a word to the open line, or starts a new one; a word longer than a line is cut in pieces.
    /// </summary>
    private static void AddWord(List<string> lines, StringBuilder line, string word, int width)
    {
        if (line.Length > 0 && line.Length + 1 + word.Length > width)
        {
            lines.Add(line.ToString());
            line.Length = 0;
        }

        string rest = word;
        while (rest.Length > width)
        {
            // Never split a surrogate pair (an emoji, say) in two.
            int cut = width > 1 && char.IsHighSurrogate(rest[width - 1]) ? width - 1 : width;
            lines.Add(rest.Substring(0, cut));
            rest = rest.Substring(cut);
        }

        line.Append(line.Length > 0 ? " " : string.Empty).Append(rest);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddWord", LogSeconds,
                $"ReportEmbedBuilder.AddWord: word={word}, width={width}: open line {line}");
        }
    }

    /// <summary>
    ///     A column width that fits the longest text without wrapping when it can: at least <paramref name="min" />, at
    ///     most <paramref name="max" /> (longer texts then wrap).
    /// </summary>
    private static int FitWidth(int min, int max, List<string> texts)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.FitWidth", LogSeconds,
                $"ReportEmbedBuilder.FitWidth(min={min}, max={max}, texts={texts})");
        }

        int width = min;
        foreach (string text in texts)
        {
            width = Math.Max(width, TableText(text).Length);
        }

        {
            int fitWidth = Math.Min(width, max);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.FitWidth:181", LogSeconds,
                    $"ReportEmbedBuilder.FitWidth: returns {fitWidth} (line 181)");
            }

            return fitWidth;
        }
    }

    /// <summary>
    ///     Text made safe for a monospace table: no line breaks, no backtick that could close the code block, single
    ///     spaces.
    /// </summary>
    private static string TableText(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.TableText", LogSeconds, $"ReportEmbedBuilder.TableText(text={text})");
        }

        if (string.IsNullOrEmpty(text))
        {
            string tableText = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.TableText:191", LogSeconds,
                    $"ReportEmbedBuilder.TableText: returns {tableText} (line 191)");
            }

            return tableText;
        }

        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c == '`')
            {
                sb.Append('\'');
            }
            else if (c < ' ')
            {
                sb.Append(' ');
            }
            else
            {
                sb.Append(c);
            }
        }

        // "a b" would make an empty word; the table is one space between words.
        {
            string toString = sb.ToString().Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.TableText:205", LogSeconds,
                    $"ReportEmbedBuilder.TableText: returns {toString} (line 205)");
            }

            return toString;
        }
    }

    private static string Fence(string body)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Fence", LogSeconds, $"ReportEmbedBuilder.Fence(body={body})");
        }

        {
            string fence = "```\n" + body + "\n```";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Fence:211", LogSeconds,
                    $"ReportEmbedBuilder.Fence: returns {fence} (line 211)");
            }

            return fence;
        }
    }

    internal static string Number(double value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Number", LogSeconds, $"ReportEmbedBuilder.Number(value={value})");
        }

        {
            string toString = value.ToString("N0", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Number:217", LogSeconds,
                    $"ReportEmbedBuilder.Number: returns {toString} (line 217)");
            }

            return toString;
        }
    }

    internal static string Number(int value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Number", LogSeconds, $"ReportEmbedBuilder.Number(value={value})");
        }

        {
            string toString = value.ToString("N0", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Number:223", LogSeconds,
                    $"ReportEmbedBuilder.Number: returns {toString} (line 223)");
            }

            return toString;
        }
    }

    // ---------------------------------------------------------------- JSON helpers

    private static void AppendField(StringBuilder sb, ref bool first, string name, string value, bool inline)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AppendField", LogSeconds,
                $"ReportEmbedBuilder.AppendField(sb={sb}, first={first}, name={name}, value={value}, inline={inline})");
        }

        if (!first)
        {
            sb.Append(',');
        }

        first = false;

        sb.Append("{\"name\":\"").Append(Esc(name)).Append('"');
        sb.Append(",\"value\":\"").Append(Esc(value)).Append('"');
        sb.Append(",\"inline\":").Append(inline ? "true" : "false").Append('}');
    }

    private static string Esc(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Esc", LogSeconds, $"ReportEmbedBuilder.Esc(value={value})");
        }

        {
            string esc = DiscordFormatting.JsonEscape(value);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Esc:244", LogSeconds,
                    $"ReportEmbedBuilder.Esc: returns {esc} (line 244)");
            }

            return esc;
        }
    }
}
