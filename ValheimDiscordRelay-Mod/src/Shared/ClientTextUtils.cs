// ClientTextUtils.cs - Small, generic text helpers shared by chat relay, screenshots and death videos

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared;

/// <summary>
///     Small, generic text helpers shared by chat relay, screenshots and death videos.
/// </summary>
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class ClientTextUtils
{
    private const double Number2 = 2d;
    private const int Number80 = 80;

    /// <summary>
    ///     True while the player is typing into the game: the chat box has focus, the console is open, or a text-entry
    ///     dialog (a sign, a map pin name) is shown. Hotkeys must not fire then, or typing the key would trigger them.
    /// </summary>
    internal static bool IsTypingInGame()
    {
        try
        {
            if (Chat.instance != null && Chat.instance.HasFocus())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientTextUtils.IsTypingInGame:24", Number2,
                        $"ClientTextUtils.IsTypingInGame: returns true (line 24) - when Chat.instance != null && " +
                        $"Chat.instance.HasFocus(): Chat.instance={Chat.instance}");
                }

                return true;
            }

            if (Console.IsVisible())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientTextUtils.IsTypingInGame:27", Number2,
                        $"ClientTextUtils.IsTypingInGame: returns true (line 27) - returns {true}");
                }

                return true;
            }

            if (TextInput.IsVisible())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientTextUtils.IsTypingInGame:30", Number2,
                        $"ClientTextUtils.IsTypingInGame: returns true (line 30) - returns {true}");
                }

                return true;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientTextUtils.31: caught {caught.GetType().FullName}: {caught.Message}");
            }
            // If the game cannot say, do not block the hotkey.
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.IsTypingInGame:37", Number2,
                    $"ClientTextUtils.IsTypingInGame: returns false (line 37) - returns {false}");
            }

            return false;
        }
    }

    internal static string GetLocalPlayerName()
    {
        if (Player.m_localPlayer == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.GetLocalPlayerName:44", Number2,
                    $"ClientTextUtils.GetLocalPlayerName: returns \"Valheim Player\" (line 44) - when " +
                    $"Player.m_localPlayer == null: Player.m_localPlayer={Player.m_localPlayer}");
            }

            return "Valheim Player";
        }

        try
        {
            string value = Player.m_localPlayer.GetPlayerName();
            if (!string.IsNullOrWhiteSpace(value))
            {
                string sanitizeUsername = SanitizeUsername(value);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientTextUtils.GetLocalPlayerName:50", Number2,
                        $"ClientTextUtils.GetLocalPlayerName: returns {sanitizeUsername} (line 50)");
                }

                return sanitizeUsername;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.GetLocalPlayerName:catch", Number2,
                    $"ClientTextUtils.GetLocalPlayerName: name not readable: {ex.GetType().FullName}: {ex.Message}");
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.GetLocalPlayerName:54", Number2,
                    $"ClientTextUtils.GetLocalPlayerName: returns \"Valheim Player\" (line 54) - the name was empty " +
                    $"or not readable (player present={Player.m_localPlayer != null})");
            }

            return "Valheim Player";
        }
    }

    internal static string SanitizeUsername(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientTextUtils.SanitizeUsername", Number2,
                $"ClientTextUtils.SanitizeUsername(value={value})");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.SanitizeUsername:61", Number2,
                    $"ClientTextUtils.SanitizeUsername: returns \"Valheim Player\" (line 61) - inputs (value={value})");
            }

            return "Valheim Player";
        }

        string s = value.Replace("\r", " ").Replace("\n", " ");
        s = s.Replace("@everyone", "@\u200beveryone")
            .Replace("@here", "@\u200bhere")
            .Trim();
        s = TextLimit.WithEllipsis(s, Number80);
        {
            string sanitizeUsername = s;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.SanitizeUsername:68", Number2,
                    $"ClientTextUtils.SanitizeUsername: returns {sanitizeUsername} (line 68)");
            }

            return sanitizeUsername;
        }
    }

    /// <summary>
    ///     Turns text such as a player name into something that is safe inside a file name: every character a file name
    ///     cannot hold (\ / : * ? " &lt; &gt; | and control characters) becomes "_", and the result is cut to
    ///     <paramref name="maxChars" />, trimmed, and never ends in a dot. Never throws.
    /// </summary>
    /// <param name="value">The text to clean; may be null or empty.</param>
    /// <param name="fallback">
    ///     Returned when nothing usable is left (empty text, or only characters that were replaced).
    /// </param>
    /// <param name="maxChars">The most characters to keep.</param>
    internal static string SafeFileNamePart(string value, string fallback, int maxChars)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientTextUtils.SafeFileNamePart", Number2,
                $"ClientTextUtils.SafeFileNamePart(value={value}, fallback={fallback}, maxChars={maxChars})");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            string safeFileNamePart = fallback;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.SafeFileNamePart:83", Number2,
                    $"ClientTextUtils.SafeFileNamePart: returns {safeFileNamePart} (line 83)");
            }

            return safeFileNamePart;
        }

        value = value.Trim();

        // The platform's list, plus the Windows set on every platform (a game run through Proton/Wine uses Windows
        // rules).
        char[] invalid = Path.GetInvalidFileNameChars();
        const string windowsInvalid = "\\/:*?\"<>|";

        var sb = new StringBuilder(Math.Min(value.Length, Math.Max(1, maxChars)));
        foreach (char c in value)
        {
            if (sb.Length >= maxChars)
            {
                break;
            }

            bool bad = char.IsControl(c) || windowsInvalid.IndexOf(c) >= 0 || Array.IndexOf(invalid, c) >= 0;
            sb.Append(bad ? '_' : c);
        }

        // Do not leave half of a surrogate pair (an emoji, say) at the cut.
        if (sb.Length > 0 && char.IsHighSurrogate(sb[sb.Length - 1]))
        {
            sb.Length--;
        }

        string result = sb.ToString().Trim().TrimEnd('.', ' ');
        {
            string safeFileNamePartResult = result.Trim('_').Length == 0 ? fallback : result;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientTextUtils.SafeFileNamePart:106", Number2,
                    $"ClientTextUtils.SafeFileNamePart: returns {safeFileNamePartResult} (line 106)");
            }

            return safeFileNamePartResult;
        }
    }
}
