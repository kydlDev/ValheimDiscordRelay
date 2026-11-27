using System;
using System.Collections.Generic;
using ValheimDiscordRelay.Core;
using KydlCore.Common;

namespace ValheimDiscordRelay.Server;

internal static class RelayUsernames
{
    internal static string BuildDiscordUsername(RelayMessage message)
    {
        if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.BuildDiscordUsername", 2d, $"RelayUsernames.BuildDiscordUsername(message={message})");
        string name = SanitizeUsername(message.PlayerName);

        switch (ServerConfig.NameDisplay.Value)
        {
            case NameDisplayMode.NameOnly:
                { var returnedAt18 = LimitUsername(name); if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.BuildDiscordUsername:18", 2d, $"RelayUsernames.BuildDiscordUsername: returns {returnedAt18} (line 18)"); return returnedAt18; }

            case NameDisplayMode.NameWithIdSuffix:
                string id = message.PlatformId ?? "unknown";
                string suffix = id.Length <= 4 ? id : id.Substring(id.Length - 4);
                { var returnedAt23 = LimitUsername(name + " [" + suffix + "]"); if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.BuildDiscordUsername:23", 2d, $"RelayUsernames.BuildDiscordUsername: returns {returnedAt23} (line 23)"); return returnedAt23; }

            case NameDisplayMode.NameWithNumber:
                { var returnedAt26 = LimitUsername(name + " [" + GetDuplicateNameNumber(message) + "]"); if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.BuildDiscordUsername:26", 2d, $"RelayUsernames.BuildDiscordUsername: returns {returnedAt26} (line 26)"); return returnedAt26; }

            default:
                { var returnedAt29 = LimitUsername(name); if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.BuildDiscordUsername:29", 2d, $"RelayUsernames.BuildDiscordUsername: returns {returnedAt29} (line 29)"); return returnedAt29; }
        }
    }

    /// <summary>
    /// Computes a deterministic per-session duplicate-name suffix for NameWithNumber display.
    /// </summary>
    /// <param name="message">The relay message whose sender's duplicate number is needed.</param>
    /// <returns>A 1-based number, stable for the current server session.</returns>
    private static int GetDuplicateNameNumber(RelayMessage message)
    {
        if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.GetDuplicateNameNumber", 2d, $"RelayUsernames.GetDuplicateNameNumber(message={message})");
        string targetName = message.PlayerName ?? string.Empty;
        List<string> ids = new List<string>();

        try
        {
            if (ZNet.instance != null)
            {
                foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                {
                    if (peer == null || peer.m_playerName != targetName)
                        continue;

                    string id = ServerRelay.GetPlatformId(peer);
                    if (!ids.Contains(id))
                        ids.Add(id);
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn()) RuleLog.Verbose($"RelayUsernames.59: caught {caught.GetType().FullName}: {caught.Message}");
        }

        if (!ids.Contains(message.PlatformId ?? string.Empty))
            ids.Add(message.PlatformId ?? string.Empty);

        ids.Sort(StringComparer.Ordinal);

        int index = ids.IndexOf(message.PlatformId ?? string.Empty);
        { var returnedAt69 = index >= 0 ? index + 1 : 1; if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.GetDuplicateNameNumber:69", 2d, $"RelayUsernames.GetDuplicateNameNumber: returns {returnedAt69} (line 69)"); return returnedAt69; }
    }

    internal static string SanitizeUsername(string value)
    {
        if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.SanitizeUsername", 2d, $"RelayUsernames.SanitizeUsername(value={value})");
        if (string.IsNullOrWhiteSpace(value))
            { if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.SanitizeUsername:76", 2d, $"RelayUsernames.SanitizeUsername: returns \"Unknown Player\" (line 76) - inputs (value={value})"); return "Unknown Player"; }

        string s = value.Replace("\r", " ").Replace("\n", " ");
        s = s.Replace("@everyone", "@\u200beveryone")
             .Replace("@here", "@\u200bhere");
        { var returnedAt81 = s.Trim(); if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.SanitizeUsername:81", 2d, $"RelayUsernames.SanitizeUsername: returns {returnedAt81} (line 81)"); return returnedAt81; }
    }

    internal static string LimitUsername(string value)
    {
        if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.LimitUsername", 2d, $"RelayUsernames.LimitUsername(value={value})");
        if (value.Length <= 80)
            { var returnedAt88 = value; if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.LimitUsername:88", 2d, $"RelayUsernames.LimitUsername: returns {returnedAt88} (line 88)"); return returnedAt88; }
        { var returnedAt89 = TextLimit.WithEllipsis(value, 80); if (RuleLog.IsOn()) ModLog.Every("RelayUsernames.LimitUsername:89", 2d, $"RelayUsernames.LimitUsername: returns {returnedAt89} (line 89)"); return returnedAt89; }
    }
}
