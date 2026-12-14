// RelayUsernames.cs - Relay Usernames

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Features.Chat.Infrastructure;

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
internal static class RelayUsernames
{
    private const double Number2 = 2d;
    private const int Number80 = 80;

    internal static string BuildDiscordUsername(RelayMessage message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.BuildDiscordUsername", Number2,
                $"RelayUsernames.BuildDiscordUsername(message={message})");
        }

        string name = SanitizeUsername(message.PlayerName);

        switch (ServerConfig.NameDisplay.Value)
        {
            case NameDisplayMode.NameOnly:
            {
                string buildDiscordUsername = LimitUsername(name);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("RelayUsernames.BuildDiscordUsername:18", Number2,
                        $"RelayUsernames.BuildDiscordUsername: returns {buildDiscordUsername} (line 18)");
                }

                return buildDiscordUsername;
            }

            case NameDisplayMode.NameWithIdSuffix:
            {
                string id = message.PlatformId ?? "unknown";
                string suffix = id.Length <= 4 ? id : id.Substring(id.Length - 4);
                string limitUsername = LimitUsername(name + " [" + suffix + "]");
                if (RuleLog.IsOn())
                {
                    ModLog.Every("RelayUsernames.BuildDiscordUsername:23", Number2,
                        $"RelayUsernames.BuildDiscordUsername: returns {limitUsername} (line 23)");
                }

                return limitUsername;
            }

            case NameDisplayMode.NameWithNumber:
            {
                string buildDiscordUsernameResult = LimitUsername(name + " [" + GetDuplicateNameNumber(message) + "]");
                if (RuleLog.IsOn())
                {
                    ModLog.Every("RelayUsernames.BuildDiscordUsername:26", Number2,
                        $"RelayUsernames.BuildDiscordUsername: returns {buildDiscordUsernameResult} (line 26)");
                }

                return buildDiscordUsernameResult;
            }

            default:
            {
                string limitUsernameResult = LimitUsername(name);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("RelayUsernames.BuildDiscordUsername:29", Number2,
                        $"RelayUsernames.BuildDiscordUsername: returns {limitUsernameResult} (line 29)");
                }

                return limitUsernameResult;
            }
        }
    }

    /// <summary>
    ///     Computes a deterministic per-session duplicate-name suffix for NameWithNumber display.
    /// </summary>
    /// <param name="message">The relay message whose sender's duplicate number is needed.</param>
    /// <returns>A 1-based number, stable for the current server session.</returns>
    private static int GetDuplicateNameNumber(RelayMessage message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.GetDuplicateNameNumber", Number2,
                $"RelayUsernames.GetDuplicateNameNumber(message={message})");
        }

        string targetName = message.PlayerName ?? string.Empty;
        var ids = new List<string>();

        try
        {
            if (ZNet.instance != null)
            {
                foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                {
                    if (peer == null || peer.m_playerName != targetName)
                    {
                        continue;
                    }

                    string id = ServerRelay.GetPlatformId(peer);
                    if (!ids.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"RelayUsernames.59: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (!ids.Contains(message.PlatformId ?? string.Empty))
        {
            ids.Add(message.PlatformId ?? string.Empty);
        }

        ids.Sort(StringComparer.Ordinal);

        int index = ids.IndexOf(message.PlatformId ?? string.Empty);
        {
            int getDuplicateNameNumber = index >= 0 ? index + 1 : 1;
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayUsernames.GetDuplicateNameNumber:69", Number2,
                    $"RelayUsernames.GetDuplicateNameNumber: returns {getDuplicateNameNumber} (line 69)");
            }

            return getDuplicateNameNumber;
        }
    }

    internal static string SanitizeUsername(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.SanitizeUsername", Number2, $"RelayUsernames.SanitizeUsername(value={value})");
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayUsernames.SanitizeUsername:76", Number2,
                    $"RelayUsernames.SanitizeUsername: returns \"Unknown Player\" (line 76) - inputs (value={value})");
            }

            return "Unknown Player";
        }

        string s = value.Replace("\r", " ").Replace("\n", " ");
        s = s.Replace("@everyone", "@\u200beveryone")
            .Replace("@here", "@\u200bhere");
        {
            string trim = s.Trim();
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayUsernames.SanitizeUsername:81", Number2,
                    $"RelayUsernames.SanitizeUsername: returns {trim} (line 81)");
            }

            return trim;
        }
    }

    internal static string LimitUsername(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.LimitUsername", Number2, $"RelayUsernames.LimitUsername(value={value})");
        }

        if (value.Length <= Number80)
        {
            string limitUsername = value;
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayUsernames.LimitUsername:88", Number2,
                    $"RelayUsernames.LimitUsername: returns {limitUsername} (line 88)");
            }

            return limitUsername;
        }

        {
            string limitUsernameResult = TextLimit.WithEllipsis(value, 80);
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayUsernames.LimitUsername:89", Number2,
                    $"RelayUsernames.LimitUsername: returns {limitUsernameResult} (line 89)");
            }

            return limitUsernameResult;
        }
    }
}
