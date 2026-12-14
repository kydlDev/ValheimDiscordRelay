// ReportEmbedBuilder.Tables.cs - Adds a table to the tab as one field (more when it does not fit in one; the header is
// ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportEmbedBuilder
{
    private const int Number8 = 8;

    // ---------------------------------------------------------------- monospace tables

    /// <summary>
    ///     Adds a table to the tab as one field (more when it does not fit in one; the header is repeated).
    /// </summary>
    private static void AddTable(TabContent tab, string title, Column[] columns, List<string[]> rows)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.AddTable", Number2,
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
            ModLog.Every("ReportEmbedBuilder.RenderTable", Number2,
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
            if (rowsInCurrent > 0 && current.Length + 1 + block.Length + Number8 > FieldValueBudget)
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
                ModLog.Every("ReportEmbedBuilder.RenderTable:62", Number2,
                    $"ReportEmbedBuilder.RenderTable: returns {renderTable} (line 62)");
            }

            return renderTable;
        }
    }

    private static string[] HeaderCells(Column[] columns)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.HeaderCells", Number2,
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
                ModLog.Every("ReportEmbedBuilder.HeaderCells:72", Number2,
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
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.RenderRow", Number2,
                $"ReportEmbedBuilder.RenderRow(columns={columns}, cells={cells})");
        }

        var wrapped = new List<string>[columns.Length];
        int height = 1;
        for (int c = 0; c < columns.Length; c++)
        {
            wrapped[c] = WrapCell(c < cells.Length ? cells[c] : string.Empty, columns[c].Width);
            height = Math.Max(height, wrapped[c].Count);
        }

        var sb = new StringBuilder();
        for (int line = 0; line < height; line++)
        {
            if (line > 0)
            {
                sb.Append('\n');
            }

            var text = new StringBuilder();
            for (int c = 0; c < columns.Length; c++)
            {
                if (c > 0)
                {
                    text.Append("  ");
                }

                string part = line < wrapped[c].Count ? wrapped[c][line] : string.Empty;
                text.Append(columns[c].Right ? part.PadLeft(columns[c].Width) : part.PadRight(columns[c].Width));
            }

            sb.Append(text.ToString().TrimEnd());
        }

        {
            string toString = sb.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.RenderRow:106", Number2,
                    $"ReportEmbedBuilder.RenderRow: returns {toString} (line 106)");
            }

            return toString;
        }
    }

    /// <summary>
    ///     Splits a cell's text into lines of at most <paramref name="width" /> characters: at spaces where possible,
    ///     inside a word only when the word alone is longer than the column. Nothing is ever dropped or replaced by
    ///     "...".
    /// </summary>
    internal static List<string> WrapCell(string text, int width)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.WrapCell", Number2,
                $"ReportEmbedBuilder.WrapCell(text={text}, width={width})");
        }

        var lines = new List<string>();
        width = Math.Max(1, width);

        string[] words = TableText(text).Split(' ');
        var line = new StringBuilder();

        foreach (string raw in words)
        {
            string word = raw;
            if (word.Length == 0)
            {
                continue;
            }

            while (word.Length > width)
            {
                if (line.Length > 0)
                {
                    lines.Add(line.ToString());
                    line.Length = 0;
                }

                int cut = width;
                // Never split a surrogate pair (an emoji, say) in two.
                if (cut > 1 && char.IsHighSurrogate(word[cut - 1]))
                {
                    cut--;
                }

                lines.Add(word.Substring(0, cut));
                word = word.Substring(cut);
            }

            if (line.Length == 0)
            {
                line.Append(word);
            }
            else if (line.Length + 1 + word.Length <= width)
            {
                line.Append(' ').Append(word);
            }
            else
            {
                lines.Add(line.ToString());
                line.Length = 0;
                line.Append(word);
            }
        }

        if (line.Length > 0)
        {
            lines.Add(line.ToString());
        }

        if (lines.Count == 0)
        {
            lines.Add(string.Empty);
        }

        {
            List<string> wrapCell = lines;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.WrapCell:167", Number2,
                    $"ReportEmbedBuilder.WrapCell: returns {wrapCell} (line 167)");
            }

            return wrapCell;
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
            ModLog.Every("ReportEmbedBuilder.FitWidth", Number2,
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
                ModLog.Every("ReportEmbedBuilder.FitWidth:181", Number2,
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
            ModLog.Every("ReportEmbedBuilder.TableText", Number2, $"ReportEmbedBuilder.TableText(text={text})");
        }

        if (string.IsNullOrEmpty(text))
        {
            string tableText = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.TableText:191", Number2,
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
                ModLog.Every("ReportEmbedBuilder.TableText:205", Number2,
                    $"ReportEmbedBuilder.TableText: returns {toString} (line 205)");
            }

            return toString;
        }
    }

    private static string Fence(string body)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Fence", Number2, $"ReportEmbedBuilder.Fence(body={body})");
        }

        {
            string fence = "```\n" + body + "\n```";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Fence:211", Number2,
                    $"ReportEmbedBuilder.Fence: returns {fence} (line 211)");
            }

            return fence;
        }
    }

    internal static string Number(double value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Number", Number2, $"ReportEmbedBuilder.Number(value={value})");
        }

        {
            string toString = value.ToString("N0", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Number:217", Number2,
                    $"ReportEmbedBuilder.Number: returns {toString} (line 217)");
            }

            return toString;
        }
    }

    internal static string Number(int value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportEmbedBuilder.Number", Number2, $"ReportEmbedBuilder.Number(value={value})");
        }

        {
            string toString = value.ToString("N0", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Number:223", Number2,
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
            ModLog.Every("ReportEmbedBuilder.AppendField", Number2,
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
            ModLog.Every("ReportEmbedBuilder.Esc", Number2, $"ReportEmbedBuilder.Esc(value={value})");
        }

        {
            string esc = DiscordFormatting.JsonEscape(value);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportEmbedBuilder.Esc:244", Number2,
                    $"ReportEmbedBuilder.Esc: returns {esc} (line 244)");
            }

            return esc;
        }
    }
}
