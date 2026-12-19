// ClientCaptureService.Part2.cs - more members of ClientCaptureService (class split: no class over 500 lines)

using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    private const int Number2Int = 2;

    private static string DescribeForTests(DeathMessage message)
    {
        AttackerInfo killer = message == null ? null : message.Killer;
        string killerText = "none";
        int level = 0;
        bool boss = false;

        if (killer != null)
        {
            killerText = killer.PrefabName ?? killer.Name;
            level = killer.Level;
            boss = killer.IsBoss;
        }

        string cause = message == null ? string.Empty : message.CauseName;
        string text = message == null ? string.Empty : message.Game;
        string description = "killer=" + killerText + ";level=" + level + ";boss=" + boss + ";cause=" + cause +
                             ";text=" + text;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DescribeForTests", Number2Int,
                $"ClientCaptureService.DescribeForTests: returns {description} (line 33) - inputs (message={message})");
        }

        return description;
    }

    /// <summary>
    ///     Sends the in-game death shout and starts (or substitutes for) the death-video pipeline.
    /// </summary>
    /// <param name="playerName">The local player's display name.</param>
    /// <param name="message">The generated death-cause message (in-game and Discord forms).</param>
    internal void NotifyDeath(string playerName, DeathMessage message)
    {
        string gameText = message == null ? null : message.Game;

        if (SessionLifecycle.IsTearingDown)
        {
            RelayDiagnostics.Debug(
                "[DeathVideo] Suppressed death notification during session teardown. " +
                "Player='" + playerName + "'.");
        }
        else
        {
            HandleDeath(playerName, message, gameText);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.NotifyDeath", Number2Int,
                $"ClientCaptureService.NotifyDeath: playerName={playerName}, text={gameText}, " +
                $"teardown={SessionLifecycle.IsTearingDown}");
        }
    }

    private void HandleDeath(string playerName, DeathMessage message, string gameText)
    {
        RelayDiagnostics.Info(
            "Death detected. Player='" + playerName + "', Message='" + gameText + "'.");

        DeathCount++;
        LastDeathSummary = DescribeForTests(message);

        // Counted for the weekly report whatever the [Player Deaths] settings are (it has its own switches).
        ReportTracker.OnLocalPlayerDeath(BuildDeathReport(playerName, message, gameText));

        if (ClientConfig.DeathsActive)
        {
            RouteDeath(playerName, message, gameText);
        }
        else
        {
            RelayDiagnostics.Info(
                "Death detected, but [Player Deaths] Server - Enabled or Client - Enabled is turned off; no shout, " +
                "message or video will be sent.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.HandleDeath", Number2Int,
                $"ClientCaptureService.HandleDeath: playerName={playerName}, deathCount={DeathCount}");
        }
    }

    private static DeathReport BuildDeathReport(string playerName, DeathMessage message, string gameText)
    {
        AttackerInfo killer = message != null ? message.Killer : null;
        var report = new DeathReport
        {
            PlayerName = playerName,
            DeathText = gameText,
            FinishingDamage = message != null ? message.FinishingDamage : 0f,
            FinishingType = message != null ? message.FinishingType : null,
            EnvironmentCause = message != null ? message.CauseName : null
        };

        if (killer != null)
        {
            report.KillerPrefab = killer.PrefabName ?? killer.Name;
            report.KillerNameKey = killer.NameKey;
            report.KilledByPlayer = killer.IsPlayer;

            // Only a real boss gets its object key reported, so the weekly report can count the deaths per boss.
            report.KillerObjectKey = killer.IsGameBoss ? killer.ObjectKey : null;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.BuildDeathReport", Number2Int,
                $"ClientCaptureService.BuildDeathReport: returns {report.KillerPrefab} (line 105) - inputs " +
                $"(playerName={playerName}, gameText={gameText})");
        }

        return report;
    }

    /// <summary>Shouts the death in the game, then decides between a video, a message only and nothing.</summary>
    private void RouteDeath(string playerName, DeathMessage message, string gameText)
    {
        string deathMessage = DeathMessageBuilder.WrapForDiscord(message == null ? null : message.Discord);

        _host.StartCoroutine(SendDeathShoutDelayed(gameText));

        if (string.IsNullOrWhiteSpace(ClientConfig.DeathVideoWebhookUrl.Value))
        {
            RelayDiagnostics.Warning(
                "Death detected, but [Player Deaths] Server - Webhook URL is empty; no video or message will be sent.");
        }
        else if (!ClientConfig.DeathVideoEnabled.Value)
        {
            SendVideoOffMessage(playerName, deathMessage);
        }
        else
        {
            RouteVideoDeath(playerName, message, deathMessage);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RouteDeath", Number2Int,
                $"ClientCaptureService.RouteDeath: playerName={playerName}, deathMessage={deathMessage}");
        }
    }

    /// <summary>Videos are off: still announce the death in Discord, just without a video.</summary>
    private void SendVideoOffMessage(string playerName, string deathMessage)
    {
        string messageOnlyPlayer = string.IsNullOrWhiteSpace(playerName) ? "Valheim Player" : playerName;
        string messageOnlyText = string.IsNullOrWhiteSpace(deathMessage)
            ? DeathMessageBuilder.WrapForDiscord(messageOnlyPlayer.Replace("`", "'") + " got killed by Unknown.")
            : deathMessage;

        RelayDiagnostics.Info(
            "[Player Deaths] Client - Video Enabled is off; sending the death message without a video.");
        SendDeathMessageOnly(messageOnlyPlayer, messageOnlyText);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendVideoOffMessage", Number2Int,
                $"ClientCaptureService.SendVideoOffMessage: player={messageOnlyPlayer}, text={messageOnlyText}");
        }
    }

    private void RouteVideoDeath(string playerName, DeathMessage message, string deathMessage)
    {
        float now = Time.unscaledTime;
        bool repeatDeath = now - _lastDeathEventTime < RepeatDeathMessageWindowSeconds;
        _lastDeathEventTime = now;

        if (repeatDeath || _deathRecording || _deathProcessing)
        {
            SendRepeatDeathMessage(playerName, message);
        }
        else
        {
            StartDeathRecording(playerName, message, deathMessage);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RouteVideoDeath", Number2Int,
                $"ClientCaptureService.RouteVideoDeath: playerName={playerName}, repeat={repeatDeath}");
        }
    }

    private void SendRepeatDeathMessage(string playerName, DeathMessage message)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendRepeatDeathMessage", Number2Int,
                $"ClientCaptureService.SendRepeatDeathMessage: playerName={playerName}, message={repeatMessage}");
        }
    }

    private void StartDeathRecording(string playerName, DeathMessage message, string deathMessage)
    {
        string gameText = message == null ? null : message.Game;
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StartDeathRecording", Number2Int,
                $"ClientCaptureService.StartDeathRecording: player={_deathPlayer}, time={_deathTime}");
        }
    }
}
