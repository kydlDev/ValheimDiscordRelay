using System;
using System.Collections;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Tracks local-player hit/death state and decides when a death has occurred.
/// </summary>
internal sealed partial class ClientCaptureService
{
    /// <summary>
    ///     How long the in-game death shout is held back. The recorder keeps at most 4 seconds after the death ([Player
    ///     Deaths] Client - Video Post Duration is clamped to 2-4), so a shout sent 5 seconds after the death can never
    ///     end up in the clip, where it would cover part of the view.
    /// </summary>
    private const float DeathShoutDelaySeconds = 5f;

    /// <summary>How many deaths this game session has reported (read by the in-game tests).</summary>
    internal static int DeathCount { get; private set; }

    /// <summary>
    ///     The last reported death as "killer=Boar;level=2;boss=False;cause=;text=..." (read by the in-game tests).
    /// </summary>
    internal static string LastDeathSummary { get; private set; } = string.Empty;

    /// <summary>
    ///     Records the most recent hit taken by the local player, for use as death-cause context.
    /// </summary>
    /// <param name="hit">The hit data reported by Valheim.</param>
    internal void RecordLocalPlayerHit(HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RecordLocalPlayerHit", 2d,
                $"ClientCaptureService.RecordLocalPlayerHit(hit={hit})");
        }

        if (hit == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.RecordLocalPlayerHit:23", 2d,
                    $"ClientCaptureService.RecordLocalPlayerHit: returns (line 23) - inputs (hit={hit})");
            }

            return;
        }

        _lastLocalPlayerHit = hit;
        _lastLocalPlayerHitTime = Time.unscaledTime;

        CaptureAttackerSnapshot(hit);

        Player player = Player.m_localPlayer;
        if (player != null)
        {
            _lastKnownLocalPlayer = player;
            _lastKnownPlayerName = ClientTextUtils.GetLocalPlayerName();
            _haveKnownLocalPlayer = true;
        }
    }

    /// <summary>
    ///     Remembers who hit the local player while that attacker is still alive and resolvable, so a later death (or a
    ///     damage-over-time tick with no attacker) can still be attributed correctly.
    /// </summary>
    /// <param name="hit">The hit data reported by Valheim.</param>
    private void CaptureAttackerSnapshot(HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot", 2d,
                $"ClientCaptureService.CaptureAttackerSnapshot(hit={hit})");
        }

        try
        {
            if (hit == null || !hit.HaveAttacker() || ZNetScene.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot:50", 2d,
                        $"ClientCaptureService.CaptureAttackerSnapshot: returns (line 50) - inputs (hit={hit})");
                }

                return;
            }

            Character attacker = hit.GetAttacker();
            if (attacker == null || ReferenceEquals(attacker, Player.m_localPlayer))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot:54", 2d,
                        $"ClientCaptureService.CaptureAttackerSnapshot: returns (line 54) - inputs (hit={hit})");
                }

                return;
            }

            var info = AttackerInfo.FromCharacter(attacker, hit.m_attacker);
            if (info != null)
            {
                _lastAttacker = info;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.DeathDetection.60: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not snapshot attacker: " + ex.Message);
        }
    }

    /// <summary>
    ///     Checks whether the given player's health has reached zero and, if so, handles the death.
    /// </summary>
    /// <param name="player">The player to check.</param>
    /// <param name="fromOnDeathSignal">
    ///     True when called from Valheim's own Player.OnDeath, at which point Character.m_lastHit is final. Other
    ///     triggers (SetHealth, per-frame polling) wait one frame so m_lastHit has settled too.
    /// </param>
    internal void CheckLocalPlayerDeath(Player player, bool fromOnDeathSignal = false)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath", 2d,
                $"ClientCaptureService.CheckLocalPlayerDeath(player={player}, fromOnDeathSignal={fromOnDeathSignal})");
        }

        if (SessionLifecycle.IsTearingDown)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:78", 2d,
                    $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 78) - inputs (player={player}, " +
                    $"fromOnDeathSignal={fromOnDeathSignal})");
            }

            return;
        }

        if (player == null || player != Player.m_localPlayer || _deathEventHandledForCurrentPlayer)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:81", 2d,
                    $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 81) - inputs (player={player}, " +
                    $"fromOnDeathSignal={fromOnDeathSignal})");
            }

            return;
        }

        try
        {
            if (player.GetHealth() > 0f)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:86", 2d,
                        $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 86) - inputs (player={player}, " +
                        $"fromOnDeathSignal={fromOnDeathSignal})");
                }

                return;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.DeathDetection.89: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:90", 2d,
                        $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 90) - inputs (player={player}, " +
                        $"fromOnDeathSignal={fromOnDeathSignal})");
                }

                return;
            }
        }

        if (!fromOnDeathSignal)
        {
            int frame = Time.frameCount;
            if (_pendingDeathFrame < 0)
            {
                _pendingDeathFrame = frame;
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:99", 2d,
                            $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 99) - inputs " +
                            $"(player={player}, fromOnDeathSignal={fromOnDeathSignal})");
                    }

                    return;
                }
            }

            if (frame <= _pendingDeathFrame)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:103", 2d,
                        $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 103) - inputs (player={player}, " +
                        $"fromOnDeathSignal={fromOnDeathSignal})");
                }

                return;
            }
        }

        HandleDeathIndependentOfHitData(player);
    }

    /// <summary>
    ///     Detects local-player identity changes and death across frames.
    /// </summary>
    private void CheckLocalPlayerLifecycle()
    {
        Player current = Player.m_localPlayer;

        if (SessionLifecycle.IsTearingDown)
        {
            bool gameStillShuttingDown = false;

            try
            {
                gameStillShuttingDown =
                    Game.instance != null && Game.instance.IsShuttingDown();
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ClientCaptureService.DeathDetection.127: " +
                        $"caught {caught.GetType().FullName}: {caught.Message}");
                }
            }

            if (current == null || gameStillShuttingDown)
            {
                _haveKnownLocalPlayer = false;
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:133", 2d,
                            $"ClientCaptureService.CheckLocalPlayerLifecycle: returns (line 133) - when current == " +
                            $"null || gameStillShuttingDown: current={current}, " +
                            $"gameStillShuttingDown={gameStillShuttingDown}");
                    }

                    return;
                }
            }

            if (ReferenceEquals(current, _lastKnownLocalPlayer))
            {
                _haveKnownLocalPlayer = false;
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:139", 2d,
                            $"ClientCaptureService.CheckLocalPlayerLifecycle: returns (line 139) - when " +
                            $"ReferenceEquals(current, _lastKnownLocalPlayer): current={current}, " +
                            $"_lastKnownLocalPlayer={_lastKnownLocalPlayer}");
                    }

                    return;
                }
            }

            SessionLifecycle.ResetForNewSession();
            _lastKnownLocalPlayer = null;
            _deathEventHandledForCurrentPlayer = false;
            _lastLocalPlayerHit = null;
            _lastLocalPlayerHitTime = -99999f;
            _lastAttacker = null;
            _pendingDeathFrame = -1;
        }

        if (current != null)
        {
            if (!ReferenceEquals(current, _lastKnownLocalPlayer))
            {
                _lastKnownLocalPlayer = current;
                _lastKnownPlayerName = ClientTextUtils.GetLocalPlayerName();
                _haveKnownLocalPlayer = true;
                _deathEventHandledForCurrentPlayer = false;
                _lastLocalPlayerHit = null;
                _lastLocalPlayerHitTime = -99999f;
                _lastAttacker = null;
                _pendingDeathFrame = -1;
            }

            CheckLocalPlayerDeath(current);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:166", 2d,
                        $"ClientCaptureService.CheckLocalPlayerLifecycle: returns (line 166) - when current != null: " +
                        $"current={current}");
                }

                return;
            }
        }

        if (Game.instance != null && Game.instance.IsShuttingDown())
        {
            _haveKnownLocalPlayer = false;
            SessionLifecycle.MarkTearingDown("Game.IsShuttingDown");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:173", 2d,
                        $"ClientCaptureService.CheckLocalPlayerLifecycle: returns (line 173) - when Game.instance != " +
                        $"null && Game.instance.IsShuttingDown(): Game.instance={Game.instance}");
                }

                return;
            }
        }

        if (_haveKnownLocalPlayer && !_deathEventHandledForCurrentPlayer)
        {
            HandleDeathIndependentOfHitData(null);
            _haveKnownLocalPlayer = false;
        }
    }

    /// <summary>
    ///     Handles a detected death using the best available cause context, independent of any HitData event.
    /// </summary>
    /// <param name="player">The player who died, or null if already torn down.</param>
    private void HandleDeathIndependentOfHitData(Player player)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.HandleDeathIndependentOfHitData", 2d,
                $"ClientCaptureService.HandleDeathIndependentOfHitData(player={player})");
        }

        if (_deathEventHandledForCurrentPlayer)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.HandleDeathIndependentOfHitData:191", 2d,
                    $"ClientCaptureService.HandleDeathIndependentOfHitData: returns (line 191) - inputs " +
                    $"(player={player})");
            }

            return;
        }

        _deathEventHandledForCurrentPlayer = true;

        string playerName = _lastKnownPlayerName;
        if (player != null)
        {
            playerName = ClientTextUtils.GetLocalPlayerName();
        }

        HitData recentHit = _lastLocalPlayerHit;
        DeathMessage deathMessage = DeathMessageBuilder.GetDeathMessage(recentHit, playerName, _lastAttacker);

        // How hard the killing blow was, for the weekly report's Death causes tab.
        DeathMessageBuilder.AttachFinishingHit(deathMessage, recentHit);
        NotifyDeath(playerName, deathMessage);
    }

    /// <summary>
    ///     Says this text in the in-game chat after the same delay as a death shout, so it stays out of the recorded
    ///     clip.
    /// </summary>
    /// <param name="gameText">The text to say.</param>
    internal void ScheduleGameChatShout(string gameText)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ScheduleGameChatShout", 2d,
                $"ClientCaptureService.ScheduleGameChatShout(gameText={gameText})");
        }

        _host.StartCoroutine(SendDeathShoutDelayed(gameText));
    }

    private IEnumerator SendDeathShoutDelayed(string gameText)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendDeathShoutDelayed", 2d,
                $"ClientCaptureService.SendDeathShoutDelayed(gameText={gameText})");
        }

        float sendAt = Time.unscaledTime + DeathShoutDelaySeconds;

        while (Time.unscaledTime < sendAt)
        {
            yield return null;
        }

        // The player may have quit, or left the world, while the shout was waiting.
        if (QuitRequested || SessionLifecycle.IsTearingDown)
        {
            yield break;
        }

        ValheimDiscordRelayPlugin.SendDeathShout(gameText);
    }

    private static string DescribeForTests(DeathMessage message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DescribeForTests", 2d,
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
            ModLog.Every("ClientCaptureService.NotifyDeath", 2d,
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
                    ModLog.Every("ClientCaptureService.NotifyDeath:270", 2d,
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
                    ModLog.Every("ClientCaptureService.NotifyDeath:299", 2d,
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
                    ModLog.Every("ClientCaptureService.NotifyDeath:308", 2d,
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
                    ModLog.Every("ClientCaptureService.NotifyDeath:321", 2d,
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
                    ModLog.Every("ClientCaptureService.NotifyDeath:346", 2d,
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
            Mathf.Clamp(ClientConfig.DeathVideoPostDuration.Value, 2, 4));

        _host.StartCoroutine(FinishDeathRecording());
    }
}
