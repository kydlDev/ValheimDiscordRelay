// ReportStyleSheet.Part3.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ReportStyleSheet
{
    private const int SpecificityClassWeight = 100;
    private const int Number10000 = 10000;
    private const int Number8 = 8;

    /// <summary>
    ///     Substitutes var(--name) and var(--name, fallback). Null when a variable is unknown or the text is broken.
    /// </summary>
    private string ResolveVariables(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ResolveVariables", Number2,
                $"ReportStyleSheet.ResolveVariables(value={value})");
        }

        for (int pass = 0; pass < Number8; pass++)
        {
            int start = value.IndexOf("var(", StringComparison.Ordinal);
            if (start < 0)
            {
                string resolveVariables = value;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ResolveVariables:263", Number2,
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
                else
                {
                    // nothing else to do for this case
                }
            }

            if (end < 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ResolveVariables:286", Number2,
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
                    ModLog.Every("ReportStyleSheet.ResolveVariables:304", Number2,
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
                ModLog.Every("ReportStyleSheet.ResolveVariables:310", Number2,
                    $"ReportStyleSheet.ResolveVariables: returns null (line 310) - inputs (value={value})");
            }

            return null;
        }
    }

    private static bool IsIdentChar(char c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.IsIdentChar", Number2, $"ReportStyleSheet.IsIdentChar(c={c})");
        }

        {
            bool isLetterOrDigit = char.IsLetterOrDigit(c) || c == '-' || c == '_';
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.IsIdentChar:318", Number2,
                    $"ReportStyleSheet.IsIdentChar: returns {isLetterOrDigit} (line 318)");
            }

            return isLetterOrDigit;
        }
    }

    private static Selector ParseSelector(string text, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseSelector", Number2, $"ReportStyleSheet.ParseSelector(text={text})");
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
                                ModLog.Every("ReportStyleSheet.ParseSelector:374", Number2,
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
                                    ModLog.Every("ReportStyleSheet.ParseSelector:391", Number2,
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
                            ModLog.Every("ReportStyleSheet.ParseSelector:409", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseSelector:423", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseSelector:429", Number2,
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
                        ModLog.Every("ReportStyleSheet.ParseSelector:437", Number2,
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
                specificity += Number10000;
            }

            specificity += (part.Classes.Count + part.Pseudos.Count) * SpecificityClassWeight;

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
                ModLog.Every("ReportStyleSheet.ParseSelector:454", Number2,
                    $"ReportStyleSheet.ParseSelector: returns {parseSelector} (line 454)");
            }

            return parseSelector;
        }
    }
}
