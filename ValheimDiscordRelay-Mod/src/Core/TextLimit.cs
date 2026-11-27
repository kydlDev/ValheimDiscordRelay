using ValheimDiscordRelay.Core;
namespace ValheimDiscordRelay;

/// <summary>Cuts text to a length limit without breaking an emoji (a surrogate pair) in half. Pure logic (unit tested).</summary>
internal static class TextLimit
{
    /// <summary>
    /// Returns <paramref name="value"/> unchanged when it fits; otherwise the first characters followed by an ellipsis, so
    /// the result is at most <paramref name="maxChars"/> characters long. A pair of characters that form one emoji is
    /// never split: if the cut would fall between them, the first half is dropped too (an invalid string makes Discord
    /// answer HTTP 400).
    /// </summary>
    /// <param name="value">The text; null is returned as null.</param>
    /// <param name="maxChars">The most characters the result may have (at least 2).</param>
    internal static string WithEllipsis(string value, int maxChars)
    {
        if (RuleLog.IsOn()) RuleLog.Every("TextLimit.WithEllipsis", 2d, $"TextLimit.WithEllipsis(value={value}, maxChars={maxChars})");
        if (value == null || value.Length <= maxChars)
            { var returnedAt19 = value; if (RuleLog.IsOn()) RuleLog.Every("TextLimit.WithEllipsis:19", 2d, $"TextLimit.WithEllipsis: returns {returnedAt19} (line 19)"); return returnedAt19; }

        int keep = maxChars - 1;
        if (keep > 0 && char.IsHighSurrogate(value[keep - 1]))
            keep--;

        { var returnedAt25 = value.Substring(0, keep) + "\u2026"; if (RuleLog.IsOn()) RuleLog.Every("TextLimit.WithEllipsis:25", 2d, $"TextLimit.WithEllipsis: returns {returnedAt25} (line 25)"); return returnedAt25; }
    }
}
