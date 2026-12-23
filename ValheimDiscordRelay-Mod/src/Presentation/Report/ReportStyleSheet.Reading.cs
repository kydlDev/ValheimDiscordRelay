// ReportStyleSheet.Reading.cs - Reads style sheet text and adds its rules after the ones already read (so it wins ...

using System;
using System.Collections.Generic;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

internal sealed partial class ReportStyleSheet
{
    // ---------------------------------------------------------------- reading a sheet

    /// <summary>
    ///     Reads style sheet text and adds its rules after the ones already read (so it wins ties). Problems are logged
    ///     and skipped. <paramref name="source" /> is only used in messages.
    /// </summary>
    internal void AddSource(string text, string source)
    {
        if (!string.IsNullOrEmpty(text))
        {
            _warnings = 0;
            List<Block> blocks = SplitBlocks(StripComments(text), source);

            // Variables first, so a rule may use one defined further down the file.
            blocks.FindAll(block => IsRoot(block.Selector)).ForEach(AddVariables);
            blocks.FindAll(block => !IsRoot(block.Selector)).ForEach(block => AddRules(block, source));
            _sorted = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddSource", LogSeconds,
                $"ReportStyleSheet.AddSource: source={source}, {_rules.Count} rule(s), {_warnings} warning(s)");
        }
    }

    private void AddVariables(Block block)
    {
        List<int> ignoredLines;
        foreach (KeyValuePair<string, string> pair in SplitDeclarations(block, out ignoredLines))
        {
            if (pair.Key.StartsWith("--", StringComparison.Ordinal))
            {
                _variables[pair.Key] = pair.Value;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddVariables", LogSeconds,
                $"ReportStyleSheet.AddVariables: line={block.Line}, {_variables.Count} variable(s)");
        }
    }

    private void AddRules(Block block, string source)
    {
        if (block.Selector.StartsWith("@", StringComparison.Ordinal))
        {
            Warn(source, block.Line, "@rules are not supported; the block is skipped.");
        }
        else
        {
            List<Declaration> declarations = ReadDeclarations(block, source);
            string[] selectors = declarations.Count == 0 ? Array.Empty<string>() : block.Selector.Split(',');
            foreach (string part in selectors)
            {
                AddRule(part.Trim(), declarations, block, source);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddRules", LogSeconds,
                $"ReportStyleSheet.AddRules: selector={block.Selector}, {_rules.Count} rule(s)");
        }
    }

    private void AddRule(string selectorText, List<Declaration> declarations, Block block, string source)
    {
        string problem;
        Selector selector = ParseSelector(selectorText, out problem);
        if (selector == null)
        {
            Warn(source, block.Line, "Selector '" + selectorText + "' skipped: " + problem);
        }
        else
        {
            var rule = new Rule();
            rule.Selector = selector;
            rule.Order = _order++;
            rule.HasPseudo = selector.Parts[selector.Parts.Count - 1].Pseudos.Count > 0;
            rule.Declarations.AddRange(declarations);
            _rules.Add(rule);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddRule", LogSeconds,
                $"ReportStyleSheet.AddRule: selector={selectorText}, problem={problem}");
        }
    }

    private static bool IsRoot(string selector)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.IsRoot", LogSeconds, $"ReportStyleSheet.IsRoot(selector={selector})");
        }

        {
            bool equals = string.Equals(selector.Trim(), ":root", StringComparison.OrdinalIgnoreCase);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.IsRoot:89", LogSeconds,
                    $"ReportStyleSheet.IsRoot: returns {equals} (line 89)");
            }

            return equals;
        }
    }

    private void Warn(string source, int line, string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.Warn", LogSeconds,
                $"ReportStyleSheet.Warn(source={source}, line={line}, problem={problem})");
        }

        _warnings++;

        if (_warnings > MaxWarningsPerSource)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.Warn:98", LogSeconds,
                    $"ReportStyleSheet.Warn: returns (line 98) - inputs (source={source}, line={line}, " +
                    $"problem={problem})");
            }

            return;
        }

        string suffix = _warnings == MaxWarningsPerSource
            ? " (further warnings for this file are not shown)"
            : string.Empty;
        RelayDiagnostics.Warning("[Report] Style sheet " + source + ", line " + line.ToString(Inv) + ": " + problem +
                                 suffix);
    }

    /// <summary>Replaces comments with spaces, keeping the line breaks so line numbers stay right.</summary>
    private static string StripComments(string text)
    {
        var builder = new StringBuilder(text.Length);
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf("/*", i, StringComparison.Ordinal);
            int plainEnd = open < 0 ? text.Length : open;
            builder.Append(text, i, plainEnd - i);
            i = open < 0 ? text.Length : BlankComment(builder, text, open);
        }

        string clean = builder.ToString();
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.StripComments", LogSeconds, $"ReportStyleSheet.StripComments: returns " +
                                                                       $"{clean}");
        }

        return clean;
    }

    /// <summary>
    ///     Writes blanks for the comment at <paramref name="open" /> and keeps its line breaks. Expected outcome: the
    ///     place right after it.
    /// </summary>
    private static int BlankComment(StringBuilder builder, string text, int open)
    {
        int end = text.IndexOf("*/", open + 2, StringComparison.Ordinal);
        int stop = end < 0 ? text.Length : end + 2;
        for (int k = open; k < stop; k++)
        {
            builder.Append(text[k] == '\n' ? '\n' : ' ');
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.BlankComment", LogSeconds,
                $"ReportStyleSheet.BlankComment: open={open}: returns {stop}");
        }

        return stop;
    }

    private static int CountLines(string text, int upTo)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.CountLines", LogSeconds,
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
                ModLog.Every("ReportStyleSheet.CountLines:143", LogSeconds,
                    $"ReportStyleSheet.CountLines: returns {countLines} (line 143)");
            }

            return countLines;
        }
    }

    private List<Block> SplitBlocks(string text, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.SplitBlocks", LogSeconds,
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
                ModLog.Every("ReportStyleSheet.SplitBlocks:178", LogSeconds,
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
                ModLog.Every("ReportStyleSheet.SplitBlocks:211", LogSeconds,
                    $"ReportStyleSheet.SplitBlocks: returns {splitDeclarations} (line 211)");
            }

            return splitDeclarations;
        }
    }

    private List<Declaration> ReadDeclarations(Block block, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ReadDeclarations", LogSeconds,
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
                ModLog.Every("ReportStyleSheet.ReadDeclarations:252", LogSeconds,
                    $"ReportStyleSheet.ReadDeclarations: returns {readDeclarations} (line 252)");
            }

            return readDeclarations;
        }
    }

    // ---------------------------------------------------------------- selectors
}
