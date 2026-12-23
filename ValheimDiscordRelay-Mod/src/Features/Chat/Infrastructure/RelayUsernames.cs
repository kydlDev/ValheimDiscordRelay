// RelayUsernames.cs - Relay Usernames

using System;
using System.Collections.Generic;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Features.Chat.Infrastructure;

internal static class RelayUsernames
{
    private const double LogSeconds = 2d;
    private const int LongestName = 80;

    internal static string BuildDiscordUsername(RelayMessage message)
    {
        string name = SanitizeUsername(message.PlayerName);
        string shown;

        switch (ServerConfig.NameDisplay.Value)
        {
            case NameDisplayMode.NameWithIdSuffix:
                shown = name + " [" + IdSuffix(message.PlatformId ?? "unknown") + "]";
                break;
            case NameDisplayMode.NameWithNumber:
                shown = name + " [" + GetDuplicateNameNumber(message) + "]";
                break;
            default:
                shown = name;
                break;
        }

        string buildDiscordUsername = LimitUsername(shown);

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.BuildDiscordUsername", LogSeconds,
                $"RelayUsernames.BuildDiscordUsername: returns {buildDiscordUsername} (line 33) - message={message}");
        }

        return buildDiscordUsername;
    }

    private static string IdSuffix(string id)
    {
        string suffix = id.Length <= 4 ? id : id.Substring(id.Length - 4);

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.IdSuffix", LogSeconds,
                $"RelayUsernames.IdSuffix: returns {suffix} (line 46) - id={id}");
        }

        return suffix;
    }

    /// <summary>
    ///     Computes a deterministic per-session duplicate-name suffix for NameWithNumber display.
    /// </summary>
    /// <param name="message">The relay message whose sender's duplicate number is needed.</param>
    /// <returns>A 1-based number, stable for the current server session.</returns>
    private static int GetDuplicateNameNumber(RelayMessage message)
    {
        string ownId = message.PlatformId ?? string.Empty;
        var ids = new List<string>();

        try
        {
            CollectPlatformIds(message.PlayerName ?? string.Empty, ids);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"RelayUsernames.118: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (!ids.Contains(ownId))
        {
            ids.Add(ownId);
        }

        ids.Sort(StringComparer.Ordinal);

        int index = ids.IndexOf(ownId);
        int getDuplicateNameNumber = index >= 0 ? index + 1 : 1;

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.GetDuplicateNameNumber", LogSeconds,
                $"RelayUsernames.GetDuplicateNameNumber: returns {getDuplicateNameNumber} (line 135) - " +
                $"ids={ids.Count}");
        }

        return getDuplicateNameNumber;
    }

    /// <summary>Adds the platform id of every connected player with this name that is not in the list yet.</summary>
    private static void CollectPlatformIds(string targetName, List<string> ids)
    {
        if (ZNet.instance != null)
        {
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                if (peer != null && peer.m_playerName == targetName)
                {
                    AddOnce(ids, ServerRelay.GetPlatformId(peer));
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.CollectPlatformIds", LogSeconds,
                $"RelayUsernames.CollectPlatformIds: targetName={targetName}, ids={ids.Count}");
        }
    }

    private static void AddOnce(List<string> ids, string id)
    {
        if (!ids.Contains(id))
        {
            ids.Add(id);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.AddOnce", LogSeconds, $"RelayUsernames.AddOnce: id={id}, ids={ids.Count}");
        }
    }

    internal static string SanitizeUsername(string value)
    {
        string sanitized;

        if (string.IsNullOrWhiteSpace(value))
        {
            sanitized = "Unknown Player";
        }
        else
        {
            string s = value.Replace("\r", " ").Replace("\n", " ");
            s = s.Replace("@everyone", "@\u200Beveryone")
                .Replace("@here", "@\u200Bhere");
            sanitized = s.Trim();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.SanitizeUsername", LogSeconds,
                $"RelayUsernames.SanitizeUsername: returns {sanitized} (line 161) - value={value}");
        }

        return sanitized;
    }

    internal static string LimitUsername(string value)
    {
        string limited = value.Length <= LongestName ? value : TextLimit.WithEllipsis(value, 80);

        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayUsernames.LimitUsername", LogSeconds,
                $"RelayUsernames.LimitUsername: returns {limited} (line 188) - value={value}");
        }

        return limited;
    }
}
