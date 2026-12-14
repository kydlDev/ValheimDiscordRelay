// ClientCaptureService.Part2.cs - more members of ClientCaptureService (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Shared.Capture;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService
{
    private const int Number2Int = 2;

    private const int Number4 = 4;

    private static string DescribeForTests(DeathMessage message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DescribeForTests", Number2Int,
                $"ClientCaptureService.DescribeForTests(message={message})");
        }

        AttackerInfo killer = message == null ? null : message.Killer;
        return "killer=" + (killer == null ? "none" : killer.PrefabName ?? killer.Name) +
               ";level=" + (killer == null ? 0 : killer.Level) +
               ";boss=" + (killer != null && killer.IsBoss) +
               ";cause=" + (message == null ? string.Empty : message.CauseName) +
               ";text=" + (message == null ? string.Empty : message.Game);
    }

    /// <summary>
    ///     Sends the in-game death shout and starts (or substitutes for) the death-video pipeline.
    /// </summary>
    /// <param name="playerName">The local player's display name.</param>
    /// <param name="message">The generated death-cause message (in-game and Discord forms).</param>
    internal void NotifyDeath(string playerName, DeathMessage message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.NotifyDeath", Number2Int,
                $"ClientCaptureService.NotifyDeath(playerName={playerName}, message={message})");
        }

        string gameText = message == null ? null : message.Game;
        string deathMessage = DeathMessageBuilder.WrapForDiscord(message == null ? null : message.Discord);

        if (SessionLifecycle.IsTearingDown)
        {
            RelayDiagnostics.Debug(
                "[DeathVideo] Suppressed death notification during session teardown. " +
                "Player='" + playerName + "'.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.NotifyDeath:270", Number2Int,
                        $"ClientCaptureService.NotifyDeath: returns (line 270) - inputs (playerName={playerName}, " +
                        $"message={message})");
                }

                return;
            }
        }

        RelayDiagnostics.Info(
            "Death detected. Player='" + playerName + "', Message='" + gameText + "'.");

        DeathCount++;
        LastDeathSummary = DescribeForTests(message);

        // Counted for the weekly report whatever the [Player Deaths] settings are (it has its own switches).
        AttackerInfo killer = message != null ? message.Killer : null;
        ReportTracker.OnLocalPlayerDeath(new DeathReport
        {
            PlayerName = playerName,
            KillerPrefab = killer != null ? killer.PrefabName ?? killer.Name : null,
            KillerNameKey = killer != null ? killer.NameKey : null,
            DeathText = gameText,
            KilledByPlayer = killer != null && killer.IsPlayer,
            // Only a real boss gets its object key reported, so the weekly report can count the deaths per boss.
            KillerObjectKey = killer != null && killer.IsGameBoss ? killer.ObjectKey : null,
            FinishingDamage = message != null ? message.FinishingDamage : 0f,
            FinishingType = message != null ? message.FinishingType : null,
            EnvironmentCause = message != null ? message.CauseName : null
        });

        if (!ClientConfig.DeathsActive)
        {
            RelayDiagnostics.Info(
                "Death detected, but [Player Deaths] Server - Enabled or Client - Enabled is turned off; no shout, " +
                "message or video will be sent.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.NotifyDeath:299", Number2Int,
                        $"ClientCaptureService.NotifyDeath: returns (line 299) - inputs (playerName={playerName}, " +
                        $"message={message})");
                }

                return;
            }
        }

        _host.StartCoroutine(SendDeathShoutDelayed(gameText));

        if (string.IsNullOrWhiteSpace(ClientConfig.DeathVideoWebhookUrl.Value))
        {
            RelayDiagnostics.Warning(
                "Death detected, but [Player Deaths] Server - Webhook URL is empty; no video or message will be sent.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.NotifyDeath:308", Number2Int,
                        $"ClientCaptureService.NotifyDeath: returns (line 308) - inputs (playerName={playerName}, " +
                        $"message={message})");
                }

                return;
            }
        }

        if (!ClientConfig.DeathVideoEnabled.Value)
        {
            // Videos are off: still announce the death in Discord, just without a video.
            string messageOnlyPlayer = string.IsNullOrWhiteSpace(playerName) ? "Valheim Player" : playerName;
            string messageOnlyText = string.IsNullOrWhiteSpace(deathMessage)
                ? DeathMessageBuilder.WrapForDiscord(messageOnlyPlayer.Replace("`", "'") + " got killed by Unknown.")
                : deathMessage;

            RelayDiagnostics.Info(
                "[Player Deaths] Client - Video Enabled is off; sending the death message without a video.");
            SendDeathMessageOnly(messageOnlyPlayer, messageOnlyText);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.NotifyDeath:321", Number2Int,
                        $"ClientCaptureService.NotifyDeath: returns (line 321) - inputs (playerName={playerName}, " +
                        $"message={message})");
                }

                return;
            }
        }

        float now = Time.unscaledTime;
        bool repeatDeath = now - _lastDeathEventTime < RepeatDeathMessageWindowSeconds;
        _lastDeathEventTime = now;

        if (repeatDeath || _deathRecording || _deathProcessing)
        {
            string repeatPlayer = string.IsNullOrWhiteSpace(playerName) ? "Valheim Player" : playerName;
            string repeatPlayerSafe = repeatPlayer.Replace("`", "'");

            // The normal (random) death quote, in its raw Discord form (colour codes intact, not yet wrapped).
            string quote = message == null ? null : message.Discord;
            if (string.IsNullOrWhiteSpace(quote))
            {
                quote = repeatPlayerSafe + " got killed by Unknown.";
            }

            // Quote, then the "died again" line, then the "no video" line, one per line, in a single code block.
            string repeatMessage =
                quote.Trim() + "\n" +
                repeatPlayerSafe + " died again in a very short time, maybe fight an enemy of your size: T.W.I.G." +
                "\n" +
                "No video recording of this unfortunate death will be presented.";

            RelayDiagnostics.Info(
                "Repeat death detected within the 30-second death-video window; sending message only.");
            SendDeathMessageOnly(playerName, DeathMessageBuilder.WrapForDiscord(repeatMessage));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.NotifyDeath:346", Number2Int,
                        $"ClientCaptureService.NotifyDeath: returns (line 346) - inputs (playerName={playerName}, " +
                        $"message={message})");
                }

                return;
            }
        }

        DebugLog("Death detected. Player='" + playerName + "', Message='" + gameText + "'.");
        DebugLog("Settings: FPS=" + ClientConfig.DeathVideoFps.Value +
                 ", Resolution=" + ClientConfig.DeathVideoResolution.Value +
                 ", Pre=" + ClientConfig.DeathVideoPreDuration.Value +
                 ", Post=" + ClientConfig.DeathVideoPostDuration.Value);

        lock (_sync)
        {
            _deathRecording = true;
            _deathPlayer = string.IsNullOrWhiteSpace(playerName) ? "Valheim Player" : playerName;
            _deathMessage = string.IsNullOrWhiteSpace(deathMessage)
                ? DeathMessageBuilder.WrapForDiscord(_deathPlayer.Replace("`", "'") + " got killed by Unknown.")
                : deathMessage;
            _deathTime = Time.unscaledTime;
            _deathQuote = message == null ? null : message.Discord;
            Interlocked.Exchange(ref _deathDelivery, 0);
        }

        // Only for a death that is actually being recorded: the camera move exists for the video.
        DeathCamera.Begin(
            message == null ? null : message.Killer,
            Mathf.Clamp(ClientConfig.DeathVideoPostDuration.Value, Number2Int, Number4));

        _host.StartCoroutine(FinishDeathRecording());
    }
}
