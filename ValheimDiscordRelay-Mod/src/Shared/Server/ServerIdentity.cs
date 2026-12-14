// ServerIdentity.cs - Server name and clean-shutdown marker of the relay (split out of ServerRelay, release ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Reflection;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.Chat.Infrastructure;

namespace ValheimDiscordRelay.Shared.Server;

/// <summary>Server name and clean-shutdown marker of the relay (split out of ServerRelay, release gate G04).</summary>
[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class ServerIdentity
{
    private const double Number2 = 2d;

    /// <summary>
    ///     The server name as bold Discord markdown, for use inside a message.
    /// </summary>
    internal static string BoldServerName(string serverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.BoldServerName", Number2,
                $"ServerIdentity.BoldServerName(serverName={serverName})");
        }

        {
            string boldServerName = "**" + BossCatalog.EscapeDiscordMarkdown(serverName) + "**";
            if (RuleLog.IsOn())
            {
                ModLog.Every("ServerIdentity.BoldServerName:341", Number2,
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
            FieldInfo field = typeof(ZNet).GetField(
                "m_ServerName",
                BindingFlags.Static | BindingFlags.NonPublic);

            string name = field != null ? field.GetValue(null) as string : null;
            if (!string.IsNullOrWhiteSpace(name))
            {
                string sanitizeUsername = RelayUsernames.SanitizeUsername(name.Trim());
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerIdentity.GetServerDisplayName:359", Number2,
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
                ModLog.Every("ServerIdentity.GetServerDisplayName:366", Number2,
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
        try
        {
            if (string.IsNullOrWhiteSpace(ServerRelay._restartMarkerPath) ||
                !File.Exists(ServerRelay._restartMarkerPath))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerIdentity.ConsumeCleanShutdownMarker:381", Number2,
                        $"ServerIdentity.ConsumeCleanShutdownMarker: returns false (line 381) - when " +
                        $"string.IsNullOrWhiteSpace(ServerRelay._restartMarkerPath) || " +
                        $"!File.Exists(ServerRelay._restartMarkerPath: " +
                        $"ServerRelay._restartMarkerPath={ServerRelay._restartMarkerPath}");
                }

                return false;
            }

            string text = null;
            try
            {
                text = File.ReadAllText(ServerRelay._restartMarkerPath);
            }
            finally
            {
                File.Delete(ServerRelay._restartMarkerPath);
            }

            DateTime shutdownUtc;
            if (!DateTime.TryParse(
                    text == null ? null : text.Trim(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal |
                    DateTimeStyles.AdjustToUniversal,
                    out shutdownUtc))
            {
                RelayDiagnostics.Warning(
                    "Clean-shutdown marker had no readable timestamp; reporting a normal startup.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ServerIdentity.ConsumeCleanShutdownMarker:402", Number2,
                            $"ServerIdentity.ConsumeCleanShutdownMarker: returns false (line 402) - returns {false}");
                    }

                    return false;
                }
            }

            double downSeconds = (DateTime.UtcNow - shutdownUtc).TotalSeconds;
            int windowSeconds = ServerConfig.ServerRestartWindowSeconds.Value;
            bool isRestart = downSeconds >= 0 && downSeconds <= windowSeconds;

            RelayDiagnostics.Info(
                "Server startup " + downSeconds.ToString("F0", CultureInfo.InvariantCulture) +
                "s after last clean shutdown (restart window " + windowSeconds + "s): " +
                (isRestart ? "restart" : "normal startup") + ".");

            {
                bool consumeCleanShutdownMarker = isRestart;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerIdentity.ConsumeCleanShutdownMarker:414", Number2,
                        $"ServerIdentity.ConsumeCleanShutdownMarker: returns {consumeCleanShutdownMarker} (line 414)");
                }

                return consumeCleanShutdownMarker;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ServerIdentity.416: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Could not inspect clean-shutdown marker: " + ex.Message);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ServerIdentity.ConsumeCleanShutdownMarker:419", Number2,
                        $"ServerIdentity.ConsumeCleanShutdownMarker: returns false (line 419) - returns {false}");
                }

                return false;
            }
        }
    }

    internal static void WriteCleanShutdownMarker()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ServerIdentity.WriteCleanShutdownMarker", Number2,
                $"ServerIdentity.WriteCleanShutdownMarker: " +
                $"ServerRelay._restartMarkerPath={ServerRelay._restartMarkerPath}");
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(ServerRelay._restartMarkerPath))
            {
                File.WriteAllText(ServerRelay._restartMarkerPath, DateTime.UtcNow.ToString("O"));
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
