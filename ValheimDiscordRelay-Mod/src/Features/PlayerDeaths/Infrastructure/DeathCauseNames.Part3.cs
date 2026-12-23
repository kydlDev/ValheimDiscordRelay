// DeathCauseNames.Part3.cs - more members of DeathCauseNames (class split: no class over 500 lines)

using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

internal static partial class DeathCauseNames
{
    private const int CutLength = 119;
    private const int LongestText = 120;

    internal static string SanitizePlainText(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathCauseNames.SanitizePlainText", LogSeconds,
                $"DeathCauseNames.SanitizePlainText(value={value})");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathCauseNames.SanitizePlainText:515", LogSeconds,
                    $"DeathCauseNames.SanitizePlainText: returns \"Unknown\" (line 515) - inputs (value={value})");
            }

            return "Unknown";
        }

        string s = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (s.Length > LongestText)
        {
            s = s.Substring(0, CutLength) + "…";
        }

        {
            string sanitizePlainText = s;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathCauseNames.SanitizePlainText:520", LogSeconds,
                    $"DeathCauseNames.SanitizePlainText: returns {sanitizePlainText} (line 520)");
            }

            return sanitizePlainText;
        }
    }
}
