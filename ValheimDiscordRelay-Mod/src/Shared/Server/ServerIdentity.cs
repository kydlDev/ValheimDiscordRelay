// ServerIdentity.cs - Server name and clean-shutdown marker of the relay (split out of ServerRelay, release ...

using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.Chat.Infrastructure;

namespace ValheimDiscordRelay.Shared.Server;

/// <summary>Server name and clean-shutdown marker of the relay (split out of ServerRelay, release gate G04).</summary>
internal static class ServerIdentity
{
    private const double LogSeconds = 2d;

    /// <summary>
    ///     The server name as bold Discord markdown, for use inside a message.
    /// </summary>
    internal static string BoldServerName(string serverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.BoldServerName", LogSeconds,
                $"ServerIdentity.BoldServerName(serverName={serverName})");
        }

        {
            string boldServerName = "**" + BossCatalog.EscapeDiscordMarkdown(serverName) + "**";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerIdentity.BoldServerName:341", LogSeconds,
                    $"ServerIdentity.BoldServerName: returns {boldServerName} (line 341)");
            }

            return boldServerName;
        }
    }

    /// <summary>
    ///     Reads the dedicated server's configured display name via reflection.
    /// </summary>
    /// <returns>The server's display name, or a generic fallback if unavailable.</returns>
    internal static string GetServerDisplayName()
    {
        try
        {
            FieldInfo field = AccessTools.Field(typeof(ZNet), "m_ServerName");

            string name = field != null ? field.GetValue(null) as string : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                string sanitizeUsername = RelayUsernames.SanitizeUsername(name.Trim());
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerIdentity.GetServerDisplayName:359", LogSeconds,
                        $"ServerIdentity.GetServerDisplayName: returns {sanitizeUsername} (line 359)");
                }

                return sanitizeUsername;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ServerIdentity.361: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Could not read server name: " + ex.Message);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerIdentity.GetServerDisplayName:366", LogSeconds,
                    $"ServerIdentity.GetServerDisplayName: returns \"Valheim Server\" (line 366) - no usable server " +
                    $"name (ZNet present={ZNet.instance != null})");
            }

            return "Valheim Server";
        }
    }

    /// <summary>
    ///     Consumes the clean-shutdown marker and reports whether the current startup is a restart, i.e. the marker
    ///     exists AND the shutdown it records happened within the configured restart window. An older marker (server
    ///     stayed off for a while) counts as a normal startup.
    /// </summary>
    /// <returns>True if this startup should be announced as a restart.</returns>
    internal static bool ConsumeCleanShutdownMarker()
    {
        bool restart = false;
        try
        {
            string path = ServerRelay._restartMarkerPath;
            restart = !string.IsNullOrWhiteSpace(path) && File.Exists(path) && IsRecentShutdown(TakeText(path));
        }
        catch (Exception ex)
        {
            RuleLog.Verbose(
                $"ServerIdentity.ConsumeCleanShutdownMarker: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Warning("Could not inspect clean-shutdown marker: " + ex.Message);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.ConsumeCleanShutdownMarker", LogSeconds,
                $"ServerIdentity.ConsumeCleanShutdownMarker: returns {restart}");
        }

        return restart;
    }

    /// <summary>Expected outcome: the text of the file, which is deleted even when it cannot be read.</summary>
    private static string TakeText(string path)
    {
        string text = null;
        try
        {
            text = File.ReadAllText(path);
        }
        finally
        {
            File.Delete(path);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.TakeText", LogSeconds, $"ServerIdentity.TakeText: path={path}: returns " +
                                                                $"{text}");
        }

        return text;
    }

    /// <summary>Expected outcome: true when the time in the marker lies inside the restart window.</summary>
    private static bool IsRecentShutdown(string marker)
    {
        bool isRestart = false;
        DateTimeOffset shutdownUtc;
        if (DateTimeOffset.TryParse(marker?.Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out shutdownUtc))
        {
            double downSeconds = (KyClock.UtcNow - shutdownUtc).TotalSeconds;
            int windowSeconds = ServerConfig.ServerRestartWindowSeconds.Value;
            isRestart = downSeconds >= 0 && downSeconds <= windowSeconds;
            RelayDiagnostics.Info(
                "Server startup " + downSeconds.ToString("F0", CultureInfo.InvariantCulture) +
                "s after last clean shutdown (restart window " + windowSeconds + "s): " +
                (isRestart ? "restart" : "normal startup") + ".");
        }
        else
        {
            RelayDiagnostics.Warning(
                "Clean-shutdown marker had no readable timestamp; reporting a normal startup.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.IsRecentShutdown", LogSeconds,
                $"ServerIdentity.IsRecentShutdown: marker={marker}: returns {isRestart}");
        }

        return isRestart;
    }

    internal static void WriteCleanShutdownMarker()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.WriteCleanShutdownMarker", LogSeconds,
                $"ServerIdentity.WriteCleanShutdownMarker: " +
                $"ServerRelay._restartMarkerPath={ServerRelay._restartMarkerPath}");
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(ServerRelay._restartMarkerPath))
            {
                File.WriteAllText(ServerRelay._restartMarkerPath,
                    KyClock.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ServerIdentity.432: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Could not write clean-shutdown marker: " + ex.Message);
        }
    }
}
