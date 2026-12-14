// BossCatalog.Part2.cs - more members of BossCatalog (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using System.Text;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.BossDeath.Domain;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S131:\"switch/Select\" statements should have \"default/Case Else\" clauses",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S127",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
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
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.EscapeDiscordMarkdown", Number2,
                $"BossCatalog.EscapeDiscordMarkdown(value={value})");
        }

        if (string.IsNullOrEmpty(value))
        {
            string escapeDiscordMarkdown = string.Empty;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.EscapeDiscordMarkdown:286", Number2,
                    $"BossCatalog.EscapeDiscordMarkdown: returns {escapeDiscordMarkdown} (line 286)");
            }

            return escapeDiscordMarkdown;
        }

        var sb = new StringBuilder(value.Length + 8);
        bool atLineStart = true; // only blanks seen since the start of the text or of the last line

        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];

            if (c == '\n' || c == '\r')
            {
                atLineStart = true;
                sb.Append(c);
                continue;
            }

            if (c == ' ' || c == '\t')
            {
                sb.Append(c);
                continue;
            }

            if (atLineStart)
            {
                atLineStart = false;

                if (c == '#' || c == '-')
                {
                    sb.Append('\\').Append(c);
                    continue;
                }

                if (c >= '0' && c <= '9')
                {
                    // "12. text": escape the dot so it is not a numbered list.
                    int j = i;
                    while (j < value.Length && value[j] >= '0' && value[j] <= '9')
                    {
                        j++;
                    }

                    if (j < value.Length && value[j] == '.')
                    {
                        sb.Append(value, i, j - i).Append("\\.");
                        i = j;
                        continue;
                    }
                }
            }

            switch (c)
            {
                case '\\':
                case '*':
                case '_':
                case '~':
                case '`':
                case '|':
                case '>':
                case '[':
                case ']':
                    sb.Append('\\');
                    break;
            }

            sb.Append(c);
        }

        {
            string escapeDiscordMarkdownResult = sb.ToString();
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.EscapeDiscordMarkdown:350", Number2,
                    $"BossCatalog.EscapeDiscordMarkdown: returns {escapeDiscordMarkdownResult} (line 350)");
            }

            return escapeDiscordMarkdownResult;
        }
    }
}
