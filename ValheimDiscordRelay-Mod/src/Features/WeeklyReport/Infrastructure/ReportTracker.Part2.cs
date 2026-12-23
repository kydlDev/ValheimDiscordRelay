// ReportTracker.Part2.cs - Part 2 of ReportTracker (split out so the class stays under the size limit)

using System;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>Part 2 of ReportTracker (split out so the class stays under the size limit).</summary>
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
                ModLog.Every("ReportTracker.Tick:21", LogSeconds,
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
                ModLog.Every("ReportTracker.Tick:25", LogSeconds,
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
            ModLog.Every("ReportTracker.FlushNow", LogSeconds,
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
            ModLog.Every("ReportTracker.ResetBestHitMemory", LogSeconds,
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
            ModLog.Every("ReportTracker.Collecting", LogSeconds,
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
                ModLog.Every("ReportTracker.IsServerProcess:86", LogSeconds,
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
        try
        {
            float healthAfter = HealthOf(state);
            float dealt = Mathf.Max(0f, state.HealthBefore - Mathf.Max(0f, healthAfter));
            bool died = dying || healthAfter <= 0f;

            // The size of the hit, for the "highest hit" numbers. For a hit that did not kill, it is the health
            // removed. A killing blow can only remove what the creature had left (a 200 damage hit on a creature with
            // 30 health left removes 30), so for a kill the full damage of the hit counts, like the damage number the
            // player sees. Total Damage keeps counting the health really removed.
            float hitSize = died ? Mathf.Max(dealt, FullHitDamage(state)) : dealt;

            // Before the kill is reported: the server then has the boss's best hit when it records the kill.
            if (hitSize > 0f)
            {
                ReportHit(state, hitSize);
            }

            if (died)
            {
                ReportKill(state);
            }

            if (hitSize > 0f)
            {
                ReportBestHit(state, hitSize);
            }

            AddActivity(state.Attacker, dealt, died && !state.IsBoss ? 1 : 0);
        }
        catch (Exception ex)
        {
            RuleLog.Verbose($"ReportTracker.Process: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Error("[Report] Could not track damage.", ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.Process", LogSeconds, $"ReportTracker.Process: state={state}, dying={dying}");
        }
    }

    /// <summary>Expected outcome: the creature's health; 0 when it is gone already.</summary>
    private static float HealthOf(HitState state)
    {
        float health;
        try
        {
            health = state.Target.GetHealth();
        }
        catch (Exception caught)
        {
            RuleLog.Verbose($"ReportTracker.HealthOf: caught {caught.GetType().FullName}: {caught.Message}");
            health = 0f;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.HealthOf", LogSeconds, $"ReportTracker.HealthOf: state={state}: returns " +
                                                               $"{health}");
        }

        return health;
    }

    private static void ReportHit(HitState state, float hitSize)
    {
        if (state.IsBoss)
        {
            ReportBossHit(state, hitSize);
        }
        else
        {
            ReportMobHit(state, hitSize);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportHit", LogSeconds, $"ReportTracker.ReportHit: state={state}, " +
                                                                $"size={hitSize}");
        }
    }

    private static void ReportKill(HitState state)
    {
        if (state.IsBoss)
        {
            ReportBossKill(state);
        }
        else
        {
            ReportMobKill(state.Attacker, state.Prefab, state.Enemy);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportKill", LogSeconds,
                $"ReportTracker.ReportKill: state={state}, boss={state.IsBoss}");
        }
    }

    private static void ReportBestHit(HitState state, float hitSize)
    {
        if (IsServerProcess())
        {
            ReportStats.RecordHighestHit(state.Attacker, hitSize, state.Weapon, state.Enemy);
        }
        else
        {
            QueueHighestHit(state.Attacker, hitSize, state.Weapon, state.Enemy);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportBestHit", LogSeconds,
                $"ReportTracker.ReportBestHit: attacker={state.Attacker}, size={hitSize}");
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
            ModLog.Every("ReportTracker.FullHitDamage", LogSeconds, $"ReportTracker.FullHitDamage(state={state})");
        }

        try
        {
            if (state.Hit == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.FullHitDamage:158", LogSeconds,
                        $"ReportTracker.FullHitDamage: returns 0f (line 158) - inputs (state={state})");
                }

                return 0f;
            }

            float total = state.Hit.GetTotalDamage();
            {
                float fullHitDamage = float.IsNaN(total) || float.IsInfinity(total) || total < 0f ? 0f : total;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.FullHitDamage:161", LogSeconds,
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
                    ModLog.Every("ReportTracker.FullHitDamage:165", LogSeconds,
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
            ModLog.Every("ReportTracker.AddActivity", LogSeconds,
                $"ReportTracker.AddActivity(player={player}, damage={damage}, mobKills={mobKills})");
        }

        if (damage <= 0f && mobKills == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.AddActivity:173", LogSeconds,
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
                    ModLog.Every("ReportTracker.AddActivity:178", LogSeconds,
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
                    ModLog.Every("ReportTracker.AddActivity:185", LogSeconds,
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
        PendingHit pending = BeatsSentHit(player, damage) ? PendingHitOf(player) : null;
        bool queued = pending != null && damage > pending.Damage;
        if (queued)
        {
            pending.Damage = damage;
            pending.Weapon = weapon;
            pending.Enemy = enemy;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.QueueHighestHit", LogSeconds,
                $"ReportTracker.QueueHighestHit: player={player}, damage={damage}, weapon={weapon}, enemy={enemy}: " +
                $"{queued}");
        }
    }

    /// <summary>Expected outcome: true for a real hit that is bigger than the best one already sent.</summary>
    private static bool BeatsSentHit(string player, float damage)
    {
        bool real = !string.IsNullOrEmpty(player) && damage > 0f && !float.IsInfinity(damage); // NaN is never above 0
        float sentBest;
        bool beats = real && (!SentBestHit.TryGetValue(player, out sentBest) || damage > sentBest);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.BeatsSentHit", LogSeconds,
                $"ReportTracker.BeatsSentHit: player={player}, damage={damage}: returns {beats}");
        }

        return beats;
    }

    /// <summary>Expected outcome: the waiting hit of the player, or null when too many players wait already.</summary>
    private static PendingHit PendingHitOf(string player)
    {
        PendingHit pending;
        if (!PendingHits.TryGetValue(player, out pending) && PendingHits.Count < MaxPendingPlayers)
        {
            pending = new PendingHit();
            PendingHits[player] = pending;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.PendingHitOf", LogSeconds,
                $"ReportTracker.PendingHitOf: player={player}: returns {pending} ({PendingHits.Count} waiting)");
        }

        return pending;
    }
}
