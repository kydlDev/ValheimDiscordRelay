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
internal sealed partial class ClientCaptureService
{
    private const float Number99999 = 99999f;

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
            ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot", Number2,
                $"ClientCaptureService.CaptureAttackerSnapshot(hit={hit})");
        }

        try
        {
            if (hit == null || !hit.HaveAttacker() || ZNetScene.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot:50", Number2,
                        $"ClientCaptureService.CaptureAttackerSnapshot: returns (line 50) - inputs (hit={hit})");
                }

                return;
            }

            Character attacker = hit.GetAttacker();
            if (attacker == null || ReferenceEquals(attacker, Player.m_localPlayer))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CaptureAttackerSnapshot:54", Number2,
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
            ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath", Number2,
                $"ClientCaptureService.CheckLocalPlayerDeath(player={player}, fromOnDeathSignal={fromOnDeathSignal})");
        }

        if (SessionLifecycle.IsTearingDown)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:78", Number2,
                    $"ClientCaptureService.CheckLocalPlayerDeath: returns (line 78) - inputs (player={player}, " +
                    $"fromOnDeathSignal={fromOnDeathSignal})");
            }

            return;
        }

        if (player == null || player != Player.m_localPlayer || _deathEventHandledForCurrentPlayer)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:81", Number2,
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
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:86", Number2,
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
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:90", Number2,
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
                        ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:99", Number2,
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
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerDeath:103", Number2,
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
                        ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:133", Number2,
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
                        ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:139", Number2,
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
            _lastLocalPlayerHitTime = -Number99999;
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
                _lastLocalPlayerHitTime = -Number99999;
                _lastAttacker = null;
                _pendingDeathFrame = -1;
            }

            CheckLocalPlayerDeath(current);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:166", Number2,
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
                    ModLog.Every("ClientCaptureService.CheckLocalPlayerLifecycle:173", Number2,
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
