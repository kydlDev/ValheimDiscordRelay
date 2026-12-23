// ReportStyleSheet.Part3.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

internal sealed partial class ReportStyleSheet
{
    private const int SpecificityClassWeight = 100;
    private const int IdWeight = 10000;
    private const int MostPasses = 8;

    private static readonly string[] SupportedPseudos = { "hover", "active", "disabled", "enabled" };

    /// <summary>
    ///     Substitutes var(--name) and var(--name, fallback). Null when a variable is unknown or the text is broken.
    /// </summary>
    private string ResolveVariables(string value)
    {
        string result = null;
        bool done = false;
        for (int pass = 0; !done && pass < MostPasses; pass++)
        {
            int start = value.IndexOf("var(", StringComparison.Ordinal);
            if (start < 0)
            {
                result = value;
                done = true;
            }
            else
            {
                value = ResolveOne(value, start);
                done = value == null;
            }
        }

        // Variables that refer to each other without end end up here with result still null.
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ResolveVariables:263", LogSeconds,
                $"ReportStyleSheet.ResolveVariables: returns {result} (line 263) - inputs (value={value})");
        }

        return result;
    }

    /// <summary>The text with the var(...) that starts at the position replaced; null when it cannot be.</summary>
    private string ResolveOne(string value, int start)
    {
        string resolved = null;
        int end = FindClosing(value, start + 3);
        if (end >= 0)
        {
            string replacement = VariableValue(value.Substring(start + 4, end - start - 4));
            if (replacement != null)
            {
                resolved = value.Substring(0, start) + replacement + value.Substring(end + 1);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ResolveOne", LogSeconds,
                $"ReportStyleSheet.ResolveOne: returns {resolved} (line 286) - inputs (start={start}, end={end})");
        }

        return resolved;
    }

    /// <summary>The index of the bracket that closes the one before the position; -1 when there is none.</summary>
    private static int FindClosing(string value, int from)
    {
        int depth = 0;
        int end = -1;
        for (int i = from; end < 0 && i < value.Length; i++)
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
                }
            }
            else
            {
                // nothing else to do for this case
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.FindClosing", LogSeconds,
                $"ReportStyleSheet.FindClosing: returns {end} (line 300) - inputs (from={from})");
        }

        return end;
    }

    /// <summary>The value of "--name" or "--name, fallback" (the inside of a var(...)); null when unknown.</summary>
    private string VariableValue(string inner)
    {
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.VariableValue", LogSeconds,
                $"ReportStyleSheet.VariableValue: returns {replacement} (line 320) - inputs (inner={inner})");
        }

        return replacement;
    }

    private static bool IsIdentChar(char c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.IsIdentChar", LogSeconds, $"ReportStyleSheet.IsIdentChar(c={c})");
        }

        {
            bool isLetterOrDigit = char.IsLetterOrDigit(c) || c == '-' || c == '_';
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.IsIdentChar:318", LogSeconds,
                    $"ReportStyleSheet.IsIdentChar: returns {isLetterOrDigit} (line 318)");
            }

            return isLetterOrDigit;
        }
    }

    private static Selector ParseSelector(string text, out string problem)
    {
        problem = null;
        var selector = new Selector();
        int i = 0;
        char pending = '\0';

        while (problem == null && i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c) || c == '>')
            {
                pending = SeparatorAfter(c, pending, selector.Parts.Count > 0);
                i++;
            }
            else
            {
                Compound compound = ReadCompound(text, ref i, out problem);
                if (problem == null)
                {
                    AddPart(selector, compound, pending);
                    pending = '\0';
                }
            }
        }

        problem = problem ?? SelectorProblem(selector, pending);
        Selector parsed = problem == null ? selector : null;
        if (parsed != null)
        {
            parsed.Specificity = SpecificityOf(parsed);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseSelector:454", LogSeconds,
                $"ReportStyleSheet.ParseSelector: returns {parsed} (line 454) - inputs (text={text}, " +
                $"problem={problem})");
        }

        return parsed;
    }

    /// <summary>The combinator that waits for the next part: ">" or, after a space between parts, " ".</summary>
    private static char SeparatorAfter(char c, char pending, bool hasParts)
    {
        char next = pending;
        if (c == '>')
        {
            next = '>';
        }
        else if (pending == '\0' && hasParts)
        {
            next = ' ';
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.SeparatorAfter", LogSeconds,
                $"ReportStyleSheet.SeparatorAfter: returns {next} (line 481) - inputs (c={c}, pending={pending})");
        }

        return next;
    }

    private static void AddPart(Selector selector, Compound compound, char pending)
    {
        if (selector.Parts.Count > 0)
        {
            selector.Combinators.Add(pending == '\0' ? ' ' : pending);
        }

        selector.Parts.Add(compound);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddPart", LogSeconds,
                $"ReportStyleSheet.AddPart: parts={selector.Parts.Count}, pending={pending}");
        }
    }

    /// <summary>One part of a selector (type, #id, .class, :pseudo); problem is set when it is broken.</summary>
    private static Compound ReadCompound(string text, ref int i, out string problem)
    {
        var compound = new Compound();
        int compoundStart = i;
        problem = null;

        while (problem == null && !AtPartEnd(text, i))
        {
            char k = text[i];
            if (k == '*')
            {
                i++;
            }
            else if (k == '.' || k == '#' || k == ':')
            {
                problem = ReadMarker(text, ref i, compound);
            }
            else if (IsIdentChar(k) && i == compoundStart)
            {
                compound.Type = ReadIdent(text, ref i);
            }
            else
            {
                problem = "unexpected '" + k + "'.";
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ReadCompound", LogSeconds,
                $"ReportStyleSheet.ReadCompound: returns {compound.Type} (line 530) - inputs (start={compoundStart}, " +
                $"problem={problem})");
        }

        return compound;
    }

    private static bool AtPartEnd(string text, int i)
    {
        bool atEnd = i >= text.Length || char.IsWhiteSpace(text[i]) || text[i] == '>';
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AtPartEnd", LogSeconds,
                $"ReportStyleSheet.AtPartEnd: returns {atEnd} (line 545) - inputs (i={i})");
        }

        return atEnd;
    }

    private static string ReadIdent(string text, ref int i)
    {
        int identStart = i;
        while (i < text.Length && IsIdentChar(text[i]))
        {
            i++;
        }

        string ident = text.Substring(identStart, i - identStart);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ReadIdent", LogSeconds,
                $"ReportStyleSheet.ReadIdent: returns {ident} (line 560) - inputs (start={identStart})");
        }

        return ident;
    }

    /// <summary>Reads ".class", "#id" or ":pseudo" at the position; returns the problem text, or null.</summary>
    private static string ReadMarker(string text, ref int i, Compound compound)
    {
        char k = text[i];
        i++;
        string ident = ReadIdent(text, ref i);
        string problem = null;
        if (ident.Length == 0)
        {
            problem = "a name is missing after '" + k + "'.";
        }
        else if (k == '.')
        {
            compound.Classes.Add(ident);
        }
        else if (k == '#')
        {
            compound.Id = ident;
        }
        else
        {
            problem = AddPseudo(compound, ident);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ReadMarker", LogSeconds,
                $"ReportStyleSheet.ReadMarker: returns {problem} (line 590) - inputs (k={k}, ident={ident})");
        }

        return problem;
    }

    private static string AddPseudo(Compound compound, string ident)
    {
        string pseudo = ident.ToLowerInvariant();
        string problem = null;
        if (Array.IndexOf(SupportedPseudos, pseudo) < 0)
        {
            problem = "the pseudo-class ':" + ident +
                      "' is not supported (use :hover, :active, :disabled or :enabled).";
        }
        else
        {
            compound.Pseudos.Add(pseudo);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.AddPseudo", LogSeconds,
                $"ReportStyleSheet.AddPseudo: returns {problem} (line 610) - inputs (ident={ident})");
        }

        return problem;
    }

    /// <summary>What is wrong with the finished selector (empty, ends with ">", inner pseudo-class), or null.</summary>
    private static string SelectorProblem(Selector selector, char pending)
    {
        string problem = null;
        if (selector.Parts.Count == 0)
        {
            problem = "it is empty.";
        }
        else if (pending == '>')
        {
            problem = "it ends with '>'.";
        }
        else if (HasInnerPseudo(selector))
        {
            problem = "pseudo-classes are only supported on the last part of a selector.";
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.SelectorProblem", LogSeconds,
                $"ReportStyleSheet.SelectorProblem: returns {problem} (line 640) - inputs (pending={pending})");
        }

        return problem;
    }

    private static bool HasInnerPseudo(Selector selector)
    {
        bool found = false;
        for (int p = 0; !found && p < selector.Parts.Count - 1; p++)
        {
            found = selector.Parts[p].Pseudos.Count > 0;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.HasInnerPseudo", LogSeconds,
                $"ReportStyleSheet.HasInnerPseudo: returns {found} (line 655) - inputs (parts={selector.Parts.Count})");
        }

        return found;
    }

    private static int SpecificityOf(Selector selector)
    {
        int specificity = 0;
        foreach (Compound part in selector.Parts)
        {
            if (part.Id != null)
            {
                specificity += IdWeight;
            }

            specificity += (part.Classes.Count + part.Pseudos.Count) * SpecificityClassWeight;

            if (part.Type != null)
            {
                specificity += 1;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.SpecificityOf", LogSeconds,
                $"ReportStyleSheet.SpecificityOf: returns {specificity} (line 680)");
        }

        return specificity;
    }
}
