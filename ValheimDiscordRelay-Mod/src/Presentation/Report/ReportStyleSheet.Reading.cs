// ReportStyleSheet.Reading.cs - Reads style sheet text and adds its rules after the ones already read (so it wins ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ReportStyleSheet
{
    // ---------------------------------------------------------------- reading a sheet

    /// <summary>
    ///     Reads style sheet text and adds its rules after the ones already read (so it wins ties). Problems are logged
    ///     and skipped. <paramref name="source" /> is only used in messages.
    /// </summary>
    internal void AddSource(string text, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddSource", Number2,
                $"ReportStyleSheet.AddSource(text={text}, source={source})");
        }

        if (string.IsNullOrEmpty(text))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.AddSource:26", Number2,
                    $"ReportStyleSheet.AddSource: returns (line 26) - inputs (text={text}, source={source})");
            }

            return;
        }

        _warnings = 0;

        string clean = StripComments(text);
        List<Block> blocks = SplitBlocks(clean, source);

        // Variables first, so a rule may use one defined further down the file.
        foreach (Block block in blocks)
        {
            if (!IsRoot(block.Selector))
            {
                continue;
            }

            List<int> ignoredLines;
            foreach (KeyValuePair<string, string> pair in SplitDeclarations(block, out ignoredLines))
            {
                if (pair.Key.StartsWith("--", StringComparison.Ordinal))
                {
                    _variables[pair.Key] = pair.Value;
                }
            }
        }

        foreach (Block block in blocks)
        {
            if (IsRoot(block.Selector))
            {
                continue;
            }

            if (block.Selector.StartsWith("@", StringComparison.Ordinal))
            {
                Warn(source, block.Line, "@rules are not supported; the block is skipped.");
                continue;
            }

            List<Declaration> declarations = ReadDeclarations(block, source);
            if (declarations.Count == 0)
            {
                continue;
            }

            foreach (string part in block.Selector.Split(','))
            {
                string selectorText = part.Trim();
                string problem;
                Selector selector = ParseSelector(selectorText, out problem);

                if (selector == null)
                {
                    Warn(source, block.Line, "Selector '" + selectorText + "' skipped: " + problem);
                    continue;
                }

                var rule = new Rule();
                rule.Selector = selector;
                rule.Order = _order++;
                rule.HasPseudo = selector.Parts[selector.Parts.Count - 1].Pseudos.Count > 0;
                rule.Declarations.AddRange(declarations);
                _rules.Add(rule);
            }
        }

        _sorted = false;
    }

    private static bool IsRoot(string selector)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.IsRoot", Number2, $"ReportStyleSheet.IsRoot(selector={selector})");
        }

        {
            bool equals = string.Equals(selector.Trim(), ":root", StringComparison.OrdinalIgnoreCase);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.IsRoot:89", Number2,
                    $"ReportStyleSheet.IsRoot: returns {equals} (line 89)");
            }

            return equals;
        }
    }

    private void Warn(string source, int line, string message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.Warn", Number2,
                $"ReportStyleSheet.Warn(source={source}, line={line}, message={message})");
        }

        _warnings++;

        if (_warnings > MaxWarningsPerSource)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.Warn:98", Number2,
                    $"ReportStyleSheet.Warn: returns (line 98) - inputs (source={source}, line={line}, " +
                    $"message={message})");
            }

            return;
        }

        string suffix = _warnings == MaxWarningsPerSource
            ? " (further warnings for this file are not shown)"
            : string.Empty;
        RelayDiagnostics.Warning("[Report] Style sheet " + source + ", line " + line.ToString(Inv) + ": " + message +
                                 suffix);
    }

    /// <summary>Replaces comments with spaces, keeping the line breaks so line numbers stay right.</summary>
    private static string StripComments(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.StripComments", Number2, $"ReportStyleSheet.StripComments(text={text})");
        }

        var builder = new StringBuilder(text.Length);
        int i = 0;

        while (i < text.Length)
        {
            if (i + 1 < text.Length && text[i] == '/' && text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                int stop = end < 0 ? text.Length : end + 2;

                for (int k = i; k < stop; k++)
                {
                    builder.Append(text[k] == '\n' ? '\n' : ' ');
                }

                i = stop;
            }
            else
            {
                builder.Append(text[i]);
                i++;
            }
        }

        {
            string toString = builder.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.StripComments:130", Number2,
                    $"ReportStyleSheet.StripComments: returns {toString} (line 130)");
            }

            return toString;
        }
    }

    private static int CountLines(string text, int upTo)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.CountLines", Number2,
                $"ReportStyleSheet.CountLines(text={text}, upTo={upTo})");
        }

        int lines = 0;
        for (int i = 0; i < upTo && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                lines++;
            }
        }

        {
            int countLines = lines;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.CountLines:143", Number2,
                    $"ReportStyleSheet.CountLines: returns {countLines} (line 143)");
            }

            return countLines;
        }
    }

    private List<Block> SplitBlocks(string text, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.SplitBlocks", Number2,
                $"ReportStyleSheet.SplitBlocks(text={text}, source={source})");
        }

        var blocks = new List<Block>();
        int position = 0;

        while (position < text.Length)
        {
            int open = text.IndexOf('{', position);
            if (open < 0)
            {
                break;
            }

            int close = text.IndexOf('}', open + 1);
            if (close < 0)
            {
                Warn(source, 1 + CountLines(text, open), "A '{' is never closed; the rest of the file is ignored.");
                break;
            }

            string selector = text.Substring(position, open - position);
            int selectorStart = position + (selector.Length - selector.TrimStart().Length);

            var block = new Block();
            block.Selector = selector.Trim();
            block.Body = text.Substring(open + 1, close - open - 1);
            block.Line = 1 + CountLines(text, selectorStart);
            block.BodyLine = 1 + CountLines(text, open + 1);
            blocks.Add(block);

            position = close + 1;
        }

        {
            List<Block> splitBlocks = blocks;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.SplitBlocks:178", Number2,
                    $"ReportStyleSheet.SplitBlocks: returns {splitBlocks} (line 178)");
            }

            return splitBlocks;
        }
    }

    /// <summary>The "name: value" pairs of a block, lower-case names, with the line each one is on.</summary>
    private static List<KeyValuePair<string, string>> SplitDeclarations(Block block, out List<int> lines)
    {
        var pairs = new List<KeyValuePair<string, string>>();
        lines = new List<int>();

        int offset = 0;
        foreach (string segment in block.Body.Split(';'))
        {
            int line = block.BodyLine + CountLines(block.Body, offset);
            offset += segment.Length + 1;

            int colon = segment.IndexOf(':');
            if (colon <= 0)
            {
                if (segment.Trim().Length > 0)
                {
                    pairs.Add(new KeyValuePair<string, string>(string.Empty, segment.Trim()));
                    lines.Add(line);
                }

                continue;
            }

            string name = segment.Substring(0, colon).Trim().ToLowerInvariant();
            string value = segment.Substring(colon + 1).Trim();
            pairs.Add(new KeyValuePair<string, string>(name, value));
            lines.Add(line);
        }

        {
            List<KeyValuePair<string, string>> splitDeclarations = pairs;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.SplitBlocks:211", Number2,
                    $"ReportStyleSheet.SplitBlocks: returns {splitDeclarations} (line 211)");
            }

            return splitDeclarations;
        }
    }

    private List<Declaration> ReadDeclarations(Block block, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ReadDeclarations", Number2,
                $"ReportStyleSheet.ReadDeclarations(block={block}, source={source})");
        }

        var result = new List<Declaration>();

        List<int> lines;
        List<KeyValuePair<string, string>> pairs = SplitDeclarations(block, out lines);

        for (int i = 0; i < pairs.Count; i++)
        {
            string name = pairs[i].Key;
            string value = pairs[i].Value;
            int line = lines[i];

            if (name.Length == 0)
            {
                Warn(source, line, "'" + value + "' is not a declaration (name: value) and is skipped.");
                continue;
            }

            if (name.StartsWith("--", StringComparison.Ordinal))
            {
                Warn(source, line, "Variables can only be defined inside :root { }; '" + name + "' is skipped.");
                continue;
            }

            string resolved = ResolveVariables(value);
            if (resolved == null)
            {
                Warn(source, line, "'" + name + "': unknown variable or broken var() in '" + value + "'.");
                continue;
            }

            string problem;
            if (!ParseDeclaration(name, resolved, result, out problem))
            {
                Warn(source, line, "'" + name + ": " + value + "' skipped: " + problem);
            }
        }

        {
            List<Declaration> readDeclarations = result;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.ReadDeclarations:252", Number2,
                    $"ReportStyleSheet.ReadDeclarations: returns {readDeclarations} (line 252)");
            }

            return readDeclarations;
        }
    }

    // ---------------------------------------------------------------- selectors
}
