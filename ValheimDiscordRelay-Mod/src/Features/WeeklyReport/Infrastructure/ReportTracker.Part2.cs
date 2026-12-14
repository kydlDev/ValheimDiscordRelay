// ReportTracker.Part2.cs - Part 2 of ReportTracker (split out so the class stays under the size limit)

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>Part 2 of ReportTracker (split out so the class stays under the size limit).</summary>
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
internal static partial class ReportTracker
{
    /// <summary>
    ///     Sends the batched damage / kills / highest hits to the server about every five seconds. A damage / kills
    ///     batch is only taken out of the queue when there is a server connection to send it on.
    /// </summary>
    internal static void Tick()
    {
        if (Pending.Count == 0 && PendingHits.Count == 0 && PendingBossHits.Count == 0 && PendingMobHits.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.Tick:21", Number2,
                    $"ReportTracker.Tick: returns (line 21) - when Pending.Count == 0 && PendingHits.Count == 0 && " +
                    $"PendingBossHits.Count == 0 && Pe: Pending.Count={Pending.Count}, " +
                    $"PendingHits.Count={PendingHits.Count}, PendingBossHits.Count={PendingBossHits.Count}, " +
                    $"PendingMobHits.Count={PendingMobHits.Count}");
            }

            return;
        }

        float now = Time.unscaledTime;
        if (now < _nextFlushTime)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.Tick:25", Number2,
                    $"ReportTracker.Tick: returns (line 25) - when now < _nextFlushTime: now={now}, " +
                    $"_nextFlushTime={_nextFlushTime}");
            }

            return;
        }

        _nextFlushTime = now + FlushIntervalSeconds;
        FlushNow();
    }

    /// <summary>
    ///     Sends whatever is still batched right away (used when the game session is being torn down).
    /// </summary>
    internal static void FlushNow()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.FlushNow", Number2,
                $"ReportTracker.FlushNow: pending activity entries={Pending.Count}");
        }

        FlushActivity();
        FlushHighestHits();
        FlushBossHits();
        FlushMobHits();
    }

    /// <summary>
    ///     The server started a new statistics period (see ReportWindowRpc): every player's highest hit starts from
    ///     zero again, so the hits this game remembered sending must not hold back the first hits of the new period.
    /// </summary>
    internal static void OnPeriodReset()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ReportTracker.OnPeriodReset: forgetting {SentBestHit.Count} sent best hit(s), {PendingHits.Count} " +
                $"pending");
        }

        SentBestHit.Clear();
        PendingHits.Clear();
        SentMobBest.Clear();
        PendingMobHits.Clear();
        RelayDiagnostics.Debug("[Report] New statistics period: forgot the highest hits sent so far.");
    }

    /// <summary>
    ///     A new connection to a server begins: nothing is known about what that server has recorded.
    /// </summary>
    internal static void ResetBestHitMemory()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResetBestHitMemory", Number2,
                $"ReportTracker.ResetBestHitMemory: {SentBestHit.Count} sent best hit(s), {Pending.Count} pending " +
                $"activity entries");
        }

        SentBestHit.Clear();
        PendingHits.Clear();
        SentBossBest.Clear();
        PendingBossHits.Clear();
        SentMobBest.Clear();
        PendingMobHits.Clear();

        // Damage and kills that could not be sent on the previous connection belong to that server's statistics.
        Pending.Clear();
    }

    // ---------------------------------------------------------------- internals

    private static bool Collecting()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.Collecting", Number2,
                $"ReportTracker.Collecting: On={ReportConfig.On}, ClientOn={ReportConfig.ClientOn}");
        }

        return ReportConfig.On &&
               ReportConfig.ClientOn;
    }

    private static bool IsServerProcess()
    {
        {
            bool isServerProcess = ZNet.instance != null && ZNet.instance.IsServer();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.IsServerProcess:86", Number2,
                    $"ReportTracker.IsServerProcess: returns {isServerProcess} (line 86)");
            }

            return isServerProcess;
        }
    }

    /// <summary>
    ///     Credits the health this hit removed to the attacking player, and the kill if the creature died.
    /// </summary>
    /// <param name="state">The hit being applied.</param>
    /// <param name="dying">True when called from the OnDeath patch, i.e. the creature is certainly dying.</param>
    private static void Process(HitState state, bool dying)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.Process", Number2, $"ReportTracker.Process(state={state}, dying={dying})");
        }

        try
        {
            float healthAfter = 0f;
            try
            {
                healthAfter = state.Target.GetHealth();
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportTracker.Part2.99: caught {caught.GetType().FullName}: {caught.Message}");
                }

                healthAfter = 0f;
            }

            float dealt = Mathf.Max(0f, state.HealthBefore - Mathf.Max(0f, healthAfter));
            bool died = dying || healthAfter <= 0f;

            // The size of the hit, for the "highest hit" numbers. For a hit that did not kill, it is the health
            // removed. A killing blow can only remove what the creature had left (a 200 damage hit on a creature with
            // 30 health left removes 30), so for a kill the full damage of the hit counts, like the damage number the
            // player sees. Total Damage keeps counting the health really removed.
            float hitSize = dealt;
            if (died)
            {
                hitSize = Mathf.Max(dealt, FullHitDamage(state));
            }

            // Before the kill is reported: the server then has the boss's best hit when it records the kill.
            if (state.IsBoss && hitSize > 0f)
            {
                ReportBossHit(state, hitSize);
            }
            else if (!state.IsBoss && hitSize > 0f)
            {
                ReportMobHit(state, hitSize);
            }
            else
            {
                // nothing else to do for this case
            }

            int mobKills = 0;
            if (died)
            {
                if (state.IsBoss)
                {
                    ReportBossKill(state);
                }
                else
                {
                    mobKills = 1;
                    ReportMobKill(state.Attacker, state.Prefab, state.Enemy);
                }
            }

            if (hitSize > 0f)
            {
                if (IsServerProcess())
                {
                    ReportStats.RecordHighestHit(state.Attacker, hitSize, state.Weapon, state.Enemy);
                }
                else
                {
                    QueueHighestHit(state.Attacker, hitSize, state.Weapon, state.Enemy);
                }
            }

            AddActivity(state.Attacker, dealt, mobKills);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Part2.140: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not track damage.", ex);
        }
    }

    /// <summary>
    ///     The total damage of the hit after the game applied its modifiers (0 when it cannot be read). Only meaningful
    ///     once the creature has been hit; see HitState.Hit.
    /// </summary>
    private static float FullHitDamage(HitState state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.FullHitDamage", Number2, $"ReportTracker.FullHitDamage(state={state})");
        }

        try
        {
            if (state.Hit == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.FullHitDamage:158", Number2,
                        $"ReportTracker.FullHitDamage: returns 0f (line 158) - inputs (state={state})");
                }

                return 0f;
            }

            float total = state.Hit.GetTotalDamage();
            {
                float fullHitDamage = float.IsNaN(total) || float.IsInfinity(total) || total < 0f ? 0f : total;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.FullHitDamage:161", Number2,
                        $"ReportTracker.FullHitDamage: returns {fullHitDamage} (line 161)");
                }

                return fullHitDamage;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Part2.162: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.FullHitDamage:165", Number2,
                        $"ReportTracker.FullHitDamage: returns 0f (line 165) - inputs (state={state})");
                }

                return 0f;
            }
        }
    }

    private static void AddActivity(string player, float damage, int mobKills)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.AddActivity", Number2,
                $"ReportTracker.AddActivity(player={player}, damage={damage}, mobKills={mobKills})");
        }

        if (damage <= 0f && mobKills == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.AddActivity:173", Number2,
                    $"ReportTracker.AddActivity: returns (line 173) - inputs (player={player}, damage={damage}, " +
                    $"mobKills={mobKills})");
            }

            return;
        }

        if (IsServerProcess())
        {
            ReportStats.RecordActivity(player, damage, mobKills);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.AddActivity:178", Number2,
                        $"ReportTracker.AddActivity: returns (line 178) - inputs (player={player}, damage={damage}, " +
                        $"mobKills={mobKills})");
                }

                return;
            }
        }

        PendingActivity pending;
        if (!Pending.TryGetValue(player, out pending))
        {
            if (Pending.Count >= MaxPendingPlayers)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.AddActivity:185", Number2,
                        $"ReportTracker.AddActivity: returns (line 185) - inputs (player={player}, damage={damage}, " +
                        $"mobKills={mobKills})");
                }

                return;
            }

            pending = new PendingActivity();
            Pending[player] = pending;
        }

        pending.Damage += damage;
        pending.Kills += mobKills;
    }

    /// <summary>
    ///     Remembers a player's hit if it can matter: only a hit above the best one this game has already sent for that
    ///     player can change the server's record, and of several such hits within one flush interval only the best is
    ///     kept. The event goes out at the next flush (see FlushHighestHits), so a long fight costs at most one small
    ///     message every few seconds, and none at all once the player's best hit is known to the server.
    /// </summary>
    private static void QueueHighestHit(string player, float damage, string weapon, string enemy)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.QueueHighestHit", Number2,
                $"ReportTracker.QueueHighestHit(player={player}, damage={damage}, weapon={weapon}, enemy={enemy})");
        }

        if (string.IsNullOrEmpty(player) || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.QueueHighestHit:205", Number2,
                    $"ReportTracker.QueueHighestHit: returns (line 205) - inputs (player={player}, damage={damage}, " +
                    $"weapon={weapon}, enemy={enemy})");
            }

            return;
        }

        float sentBest;
        if (SentBestHit.TryGetValue(player, out sentBest) && damage <= sentBest)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.QueueHighestHit:209", Number2,
                    $"ReportTracker.QueueHighestHit: returns (line 209) - inputs (player={player}, damage={damage}, " +
                    $"weapon={weapon}, enemy={enemy})");
            }

            return;
        }

        PendingHit pending;
        if (!PendingHits.TryGetValue(player, out pending))
        {
            if (PendingHits.Count >= MaxPendingPlayers)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.QueueHighestHit:215", Number2,
                        $"ReportTracker.QueueHighestHit: returns (line 215) - inputs (player={player}, " +
                        $"damage={damage}, weapon={weapon}, enemy={enemy})");
                }

                return;
            }

            pending = new PendingHit();
            PendingHits[player] = pending;
        }

        if (damage <= pending.Damage)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.QueueHighestHit:222", Number2,
                    $"ReportTracker.QueueHighestHit: returns (line 222) - inputs (player={player}, damage={damage}, " +
                    $"weapon={weapon}, enemy={enemy})");
            }

            return;
        }

        pending.Damage = damage;
        pending.Weapon = weapon;
        pending.Enemy = enemy;
    }
}
