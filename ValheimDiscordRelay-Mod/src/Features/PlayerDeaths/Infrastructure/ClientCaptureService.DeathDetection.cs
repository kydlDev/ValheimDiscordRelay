// ClientCaptureService.DeathDetection.cs - Tracks local-player hit/death state and decides when a death has occurred

using System;
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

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
            ModLog.Every("ClientCaptureService.RecordLocalPlayerHit", Number2,
                $"ClientCaptureService.RecordLocalPlayerHit(hit={hit})");
        }

        if (hit == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.RecordLocalPlayerHit:23", Number2,
                    $"ClientCaptureService.RecordLocalPlayerHit: returns (line 23) - inputs (hit={hit})");
            }

            return;
        }

        _lastLocalPlayerHit = hit;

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
        try
        {
            Character attacker = SnapshotAttackerOf(hit);
            if (attacker != null)
            {
                var info = AttackerInfo.FromCharacter(attacker, hit.m_attacker);
                if (info != null)
                {
                    _lastAttacker = info;
                }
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot", Number2,
                $"ClientCaptureService.CaptureAttackerSnapshot(hit={hit}): lastAttacker={_lastAttacker}");
        }
    }

    /// <summary>The attacker of the hit, or null when there is none worth remembering (none, or the player).</summary>
    private static Character SnapshotAttackerOf(HitData hit)
    {
        Character attacker = null;

        if (hit != null && hit.HaveAttacker() && ZNetScene.instance != null)
        {
            Character found = hit.GetAttacker();
            if (found != null && !ReferenceEquals(found, Player.m_localPlayer))
            {
                attacker = found;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SnapshotAttackerOf", Number2,
                $"ClientCaptureService.SnapshotAttackerOf: returns {attacker} (line 104) - inputs (hit={hit})");
        }

        return attacker;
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
        bool handle = !SessionLifecycle.IsTearingDown &&
                      player != null && player == Player.m_localPlayer && !_deathEventHandledForCurrentPlayer &&
                      HealthIsZero(player) && DeathHitHasSettled(fromOnDeathSignal);

        if (handle)
        {
            HandleDeathIndependentOfHitData(player);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath", Number2,
                $"ClientCaptureService.CheckLocalPlayerDeath(player={player}, " +
                $"fromOnDeathSignal={fromOnDeathSignal}): handled={handle}");
        }
    }

    /// <summary>True when the player's health is zero or less; a failing health read counts as alive.</summary>
    private static bool HealthIsZero(Player player)
    {
        bool zero = false;

        try
        {
            zero = player.GetHealth() <= 0f;
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.DeathDetection.89: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.HealthIsZero", Number2,
                $"ClientCaptureService.HealthIsZero: returns {zero} (line 150) - inputs (player={player})");
        }

        return zero;
    }

    /// <summary>The death signal is final at once; the other triggers wait one frame for m_lastHit to settle.</summary>
    private bool DeathHitHasSettled(bool fromOnDeathSignal)
    {
        bool settled = true;

        if (!fromOnDeathSignal)
        {
            int frame = Time.frameCount;
            if (_pendingDeathFrame < 0)
            {
                _pendingDeathFrame = frame;
                settled = false;
            }
            else
            {
                settled = frame > _pendingDeathFrame;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DeathHitHasSettled", Number2,
                $"ClientCaptureService.DeathHitHasSettled: returns {settled} (line 176) - inputs " +
                $"(fromOnDeathSignal={fromOnDeathSignal}, pendingDeathFrame={_pendingDeathFrame})");
        }

        return settled;
    }

    /// <summary>
    ///     Detects local-player identity changes and death across frames.
    /// </summary>
    private void CheckLocalPlayerLifecycle()
    {
        Player current = Player.m_localPlayer;
        bool carryOn = !SessionLifecycle.IsTearingDown || LeaveTeardown(current);

        if (carryOn)
        {
            ContinueLifecycle(current);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle", Number2,
                $"ClientCaptureService.CheckLocalPlayerLifecycle: current={current}, carryOn={carryOn}");
        }
    }

    /// <summary>
    ///     While the session is tearing down: true when a new player appeared and the session state was reset, so
    ///     the normal lifecycle may go on.
    /// </summary>
    private bool LeaveTeardown(Player current)
    {
        bool gameStillShuttingDown = false;
        bool carryOn = false;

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

        if (current == null || gameStillShuttingDown || ReferenceEquals(current, _lastKnownLocalPlayer))
        {
            _haveKnownLocalPlayer = false;
        }
        else
        {
            SessionLifecycle.ResetForNewSession();
            _lastKnownLocalPlayer = null;
            ForgetHitState();
            carryOn = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.LeaveTeardown", Number2,
                $"ClientCaptureService.LeaveTeardown: returns {carryOn} (line 240) - inputs (current={current}, " +
                $"gameStillShuttingDown={gameStillShuttingDown})");
        }

        return carryOn;
    }

    private void ForgetHitState()
    {
        _deathEventHandledForCurrentPlayer = false;
        _lastLocalPlayerHit = null;
        _lastAttacker = null;
        _pendingDeathFrame = -1;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ForgetHitState", Number2,
                $"ClientCaptureService.ForgetHitState: pendingDeathFrame={_pendingDeathFrame}");
        }
    }

    private void ContinueLifecycle(Player current)
    {
        if (current != null)
        {
            if (!ReferenceEquals(current, _lastKnownLocalPlayer))
            {
                _lastKnownLocalPlayer = current;
                _lastKnownPlayerName = ClientTextUtils.GetLocalPlayerName();
                _haveKnownLocalPlayer = true;
                ForgetHitState();
            }

            CheckLocalPlayerDeath(current);
        }
        else if (Game.instance != null && Game.instance.IsShuttingDown())
        {
            _haveKnownLocalPlayer = false;
            SessionLifecycle.MarkTearingDown("Game.IsShuttingDown");
        }
        else if (_haveKnownLocalPlayer && !_deathEventHandledForCurrentPlayer)
        {
            HandleDeathIndependentOfHitData(null);
            _haveKnownLocalPlayer = false;
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ContinueLifecycle", Number2,
                $"ClientCaptureService.ContinueLifecycle: current={current}, known={_haveKnownLocalPlayer}");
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
            ModLog.Every("ClientCaptureService.HandleDeathIndependentOfHitData", Number2,
                $"ClientCaptureService.HandleDeathIndependentOfHitData(player={player})");
        }

        if (_deathEventHandledForCurrentPlayer)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.HandleDeathIndependentOfHitData:191", Number2,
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
            ModLog.Every("ClientCaptureService.ScheduleGameChatShout", Number2,
                $"ClientCaptureService.ScheduleGameChatShout(gameText={gameText})");
        }

        _host.StartCoroutine(SendDeathShoutDelayed(gameText));
    }

    private IEnumerator SendDeathShoutDelayed(string gameText)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendDeathShoutDelayed", Number2,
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
}
