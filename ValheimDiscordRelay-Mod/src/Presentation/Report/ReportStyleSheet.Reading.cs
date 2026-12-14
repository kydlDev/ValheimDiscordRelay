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
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddSource", 2d, $"ReportStyleSheet.AddSource(text={text}, source={source})");
        }

        if (string.IsNullOrEmpty(text))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.AddSource:26", 2d,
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
            ModLog.Every("ReportStyleSheet.IsRoot", 2d, $"ReportStyleSheet.IsRoot(selector={selector})");
        }

        {
            bool equals = string.Equals(selector.Trim(), ":root", StringComparison.OrdinalIgnoreCase);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.IsRoot:89", 2d, $"ReportStyleSheet.IsRoot: returns {equals} (line 89)");
            }

            return equals;
        }
    }

    private void Warn(string source, int line, string message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.Warn", 2d,
                $"ReportStyleSheet.Warn(source={source}, line={line}, message={message})");
        }

        _warnings++;

        if (_warnings > MaxWarningsPerSource)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.Warn:98", 2d,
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
            ModLog.Every("ReportStyleSheet.StripComments", 2d, $"ReportStyleSheet.StripComments(text={text})");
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
                ModLog.Every("ReportStyleSheet.StripComments:130", 2d,
                    $"ReportStyleSheet.StripComments: returns {toString} (line 130)");
            }

            return toString;
        }
    }

    private static int CountLines(string text, int upTo)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.CountLines", 2d, $"ReportStyleSheet.CountLines(text={text}, upTo={upTo})");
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
                ModLog.Every("ReportStyleSheet.CountLines:143", 2d,
                    $"ReportStyleSheet.CountLines: returns {countLines} (line 143)");
            }

            return countLines;
        }
    }

    private List<Block> SplitBlocks(string text, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.SplitBlocks", 2d,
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
                ModLog.Every("ReportStyleSheet.SplitBlocks:178", 2d,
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
                ModLog.Every("ReportStyleSheet.SplitBlocks:211", 2d,
                    $"ReportStyleSheet.SplitBlocks: returns {splitDeclarations} (line 211)");
            }

            return splitDeclarations;
        }
    }

    private List<Declaration> ReadDeclarations(Block block, string source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ReadDeclarations", 2d,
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
                ModLog.Every("ReportStyleSheet.ReadDeclarations:252", 2d,
                    $"ReportStyleSheet.ReadDeclarations: returns {readDeclarations} (line 252)");
            }

            return readDeclarations;
        }
    }

    /// <summary>
    ///     Substitutes var(--name) and var(--name, fallback). Null when a variable is unknown or the text is broken.
    /// </summary>
    private string ResolveVariables(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ResolveVariables", 2d, $"ReportStyleSheet.ResolveVariables(value={value})");
        }

        for (int pass = 0; pass < 8; pass++)
        {
            int start = value.IndexOf("var(", StringComparison.Ordinal);
            if (start < 0)
            {
                string resolveVariables = value;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ResolveVariables:263", 2d,
                        $"ReportStyleSheet.ResolveVariables: returns {resolveVariables} (line 263)");
                }

                return resolveVariables;
            }

            int depth = 0;
            int end = -1;

            for (int i = start + 3; i < value.Length; i++)
            {
                if (value[i] == '(')
                {
                    depth++;
                }
                else if (value[i] == ')')
                {
                    depth--;
                    if (depth == 0)
                    {
                        end = i;
                        break;
                    }
                }
            }

            if (end < 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ResolveVariables:286", 2d,
                        $"ReportStyleSheet.ResolveVariables: returns null (line 286) - inputs (value={value})");
                }

                return null;
            }

            string inner = value.Substring(start + 4, end - start - 4);
            string name = inner;
            string fallback = null;

            int comma = inner.IndexOf(',');
            if (comma >= 0)
            {
                name = inner.Substring(0, comma);
                fallback = inner.Substring(comma + 1).Trim();
            }

            string replacement;
            if (!_variables.TryGetValue(name.Trim(), out replacement))
            {
                replacement = fallback;
            }

            if (replacement == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ResolveVariables:304", 2d,
                        $"ReportStyleSheet.ResolveVariables: returns null (line 304) - inputs (value={value})");
                }

                return null;
            }

            value = value.Substring(0, start) + replacement + value.Substring(end + 1);
        }

        // Variables that refer to each other without end.
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.ResolveVariables:310", 2d,
                    $"ReportStyleSheet.ResolveVariables: returns null (line 310) - inputs (value={value})");
            }

            return null;
        }
    }

    // ---------------------------------------------------------------- selectors

    private static bool IsIdentChar(char c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.IsIdentChar", 2d, $"ReportStyleSheet.IsIdentChar(c={c})");
        }

        {
            bool isLetterOrDigit = char.IsLetterOrDigit(c) || c == '-' || c == '_';
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.IsIdentChar:318", 2d,
                    $"ReportStyleSheet.IsIdentChar: returns {isLetterOrDigit} (line 318)");
            }

            return isLetterOrDigit;
        }
    }

    private static Selector ParseSelector(string text, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseSelector", 2d, $"ReportStyleSheet.ParseSelector(text={text})");
        }

        problem = null;
        var selector = new Selector();

        int i = 0;
        int n = text.Length;
        char pending = '\0';

        while (i < n)
        {
            char c = text[i];

            if (char.IsWhiteSpace(c))
            {
                if (pending == '\0' && selector.Parts.Count > 0)
                {
                    pending = ' ';
                }

                i++;
                continue;
            }

            if (c == '>')
            {
                pending = '>';
                i++;
                continue;
            }

            var compound = new Compound();
            int compoundStart = i;

            while (i < n && !char.IsWhiteSpace(text[i]) && text[i] != '>')
            {
                char k = text[i];

                if (k == '*')
                {
                    i++;
                }
                else if (k == '.' || k == '#' || k == ':')
                {
                    i++;
                    int identStart = i;

                    while (i < n && IsIdentChar(text[i]))
                    {
                        i++;
                    }

                    string ident = text.Substring(identStart, i - identStart);
                    if (ident.Length == 0)
                    {
                        problem = "a name is missing after '" + k + "'.";
                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Every("ReportStyleSheet.ParseSelector:374", 2d,
                                    $"ReportStyleSheet.ParseSelector: returns null (line 374) - inputs (text={text})");
                            }

                            return null;
                        }
                    }

                    if (k == '.')
                    {
                        compound.Classes.Add(ident);
                    }
                    else if (k == '#')
                    {
                        compound.Id = ident;
                    }
                    else
                    {
                        string pseudo = ident.ToLowerInvariant();
                        if (pseudo != "hover" && pseudo != "active" && pseudo != "disabled" && pseudo != "enabled")
                        {
                            problem = "the pseudo-class ':" + ident +
                                      "' is not supported (use :hover, :active, :disabled or :enabled).";
                            {
                                if (RuleLog.IsOn())
                                {
                                    ModLog.Every("ReportStyleSheet.ParseSelector:391", 2d,
                                        $"ReportStyleSheet.ParseSelector: returns null (line 391) - inputs " +
                                        $"(text={text})");
                                }

                                return null;
                            }
                        }

                        compound.Pseudos.Add(pseudo);
                    }
                }
                else if (IsIdentChar(k) && i == compoundStart)
                {
                    int identStart = i;

                    while (i < n && IsIdentChar(text[i]))
                    {
                        i++;
                    }

                    compound.Type = text.Substring(identStart, i - identStart);
                }
                else
                {
                    problem = "unexpected '" + k + "'.";
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ReportStyleSheet.ParseSelector:409", 2d,
                                $"ReportStyleSheet.ParseSelector: returns null (line 409) - inputs (text={text})");
                        }

                        return null;
                    }
                }
            }

            if (selector.Parts.Count > 0)
            {
                selector.Combinators.Add(pending == '\0' ? ' ' : pending);
            }

            selector.Parts.Add(compound);
            pending = '\0';
        }

        if (selector.Parts.Count == 0)
        {
            problem = "it is empty.";
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseSelector:423", 2d,
                        $"ReportStyleSheet.ParseSelector: returns null (line 423) - inputs (text={text})");
                }

                return null;
            }
        }

        if (pending == '>')
        {
            problem = "it ends with '>'.";
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseSelector:429", 2d,
                        $"ReportStyleSheet.ParseSelector: returns null (line 429) - inputs (text={text})");
                }

                return null;
            }
        }

        for (int p = 0; p < selector.Parts.Count - 1; p++)
        {
            if (selector.Parts[p].Pseudos.Count > 0)
            {
                problem = "pseudo-classes are only supported on the last part of a selector.";
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseSelector:437", 2d,
                            $"ReportStyleSheet.ParseSelector: returns null (line 437) - inputs (text={text})");
                    }

                    return null;
                }
            }
        }

        int specificity = 0;
        foreach (Compound part in selector.Parts)
        {
            if (part.Id != null)
            {
                specificity += 10000;
            }

            specificity += (part.Classes.Count + part.Pseudos.Count) * 100;

            if (part.Type != null)
            {
                specificity += 1;
            }
        }

        selector.Specificity = specificity;
        {
            Selector parseSelector = selector;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.ParseSelector:454", 2d,
                    $"ReportStyleSheet.ParseSelector: returns {parseSelector} (line 454)");
            }

            return parseSelector;
        }
    }
}
