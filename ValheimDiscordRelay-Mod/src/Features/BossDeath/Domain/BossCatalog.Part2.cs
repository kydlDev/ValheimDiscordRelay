// BossCatalog.Part2.cs - more members of BossCatalog (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using System.Text;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.BossDeath.Domain;

internal static partial class BossCatalog
{
    private const double Number2 = 2d;

    /// <summary>
    ///     Strips rich-text tags and line breaks from a name coming from the game.
    /// </summary>
    internal static string StripTags(string value)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.StripTags", Number2, $"BossCatalog.StripTags(value={value})");
        }

        if (string.IsNullOrEmpty(value))
        {
            string stripTags = string.Empty;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.StripTags:253", Number2,
                    $"BossCatalog.StripTags: returns {stripTags} (line 253)");
            }

            return stripTags;
        }

        return AnyTag.Replace(value, string.Empty)
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Trim();
    }

    /// <summary>
    ///     Upper-cases the first character and leaves the rest untouched ("lone wolf" -> "Lone wolf", "The Elder" ->
    ///     "The Elder").
    /// </summary>
    internal static string CapitalizeFirst(string value)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.CapitalizeFirst", Number2, $"BossCatalog.CapitalizeFirst(value={value})");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            string capitalizeFirst = string.Empty;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.CapitalizeFirst:269", Number2,
                    $"BossCatalog.CapitalizeFirst: returns {capitalizeFirst} (line 269)");
            }

            return capitalizeFirst;
        }

        value = value.Trim();
        {
            string toUpperInvariant = char.ToUpperInvariant(value[0]) + value.Substring(1);
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.CapitalizeFirst:272", Number2,
                    $"BossCatalog.CapitalizeFirst: returns {toUpperInvariant} (line 272)");
            }

            return toUpperInvariant;
        }
    }

    /// <summary>
    ///     Backslash-escapes Discord markdown characters so a player name cannot restyle the message. Besides the
    ///     inline characters this covers what only counts at the start of a line: a heading ("# x", "## x", "### x"), a
    ///     small-text line ("-# x"), a bullet ("- x") and a numbered list ("1. x"). A name is not always at the start
    ///     of a line in the final message, but Discord removes a backslash before any punctuation character, so an
    ///     escape that was not needed is never visible. (Digits cannot be escaped; for "1. x" the dot is.)
    /// </summary>
    internal static string EscapeDiscordMarkdown(string value)
    {
        string escaped = string.Empty;

        if (!string.IsNullOrEmpty(value))
        {
            var sb = new StringBuilder(value.Length + 8);
            bool atLineStart = true; // only blanks seen since the start of the text or of the last line

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];

                if (c == '\n' || c == '\r')
                {
                    atLineStart = true;
                    sb.Append(c);
                }
                else if (c == ' ' || c == '\t')
                {
                    sb.Append(c);
                }
                else
                {
                    i = AppendEscaped(sb, value, i, atLineStart);
                    atLineStart = false;
                }
            }

            escaped = sb.ToString();
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.EscapeDiscordMarkdown", Number2,
                $"BossCatalog.EscapeDiscordMarkdown: returns {escaped} (line 350) - value={value}");
        }

        return escaped;
    }

    /// <summary>Appends the character at <paramref name="index" /> (or the number it starts) escaped.</summary>
    /// <returns>The last index used.</returns>
    private static int AppendEscaped(StringBuilder sb, string value, int index, bool atLineStart)
    {
        char c = value[index];
        int last = index;

        if (atLineStart && (c == '#' || c == '-'))
        {
            sb.Append('\\').Append(c);
        }
        else
        {
            int dot = atLineStart ? NumberedListDot(value, index) : -1;
            if (dot >= 0)
            {
                // "12. text": escape the dot so it is not a numbered list.
                sb.Append(value, index, dot - index).Append("\\.");
                last = dot;
            }
            else
            {
                if ("\\*_~`|>[]".IndexOf(c) >= 0)
                {
                    sb.Append('\\');
                }

                sb.Append(c);
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.AppendEscaped", Number2,
                $"BossCatalog.AppendEscaped: returns {last} (line 330) - index={index}, atLineStart={atLineStart}");
        }

        return last;
    }

    /// <summary>The index of the dot that follows the digits starting at <paramref name="start" />, or -1.</summary>
    private static int NumberedListDot(string value, int start)
    {
        int j = start;
        while (j < value.Length && value[j] >= '0' && value[j] <= '9')
        {
            j++;
        }

        int dot = j > start && j < value.Length && value[j] == '.' ? j : -1;

        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.NumberedListDot", Number2,
                $"BossCatalog.NumberedListDot: returns {dot} (line 345) - start={start}");
        }

        return dot;
    }
}
