// ReportTracker.Hits.cs - Report Tracker

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportTracker
{
    private static void ReportBossKill(HitState state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportBossKill", Number2, $"ReportTracker.ReportBossKill(state={state})");
        }

        // Multi-phase bosses (Kall Fimbulbringer) die once per phase; only the final phase is a real kill.
        if (!BossCatalog.IsIntermediatePhase(state.Prefab))
        {
            string bossName = BossNameOf(state);

            if (IsServerProcess())
            {
                ReportStats.RecordBossKill(state.Key, bossName, state.Attacker);
            }
            else
            {
                // The boss's best hit goes first (messages arrive in the order they were sent), so the kill finds it
                // already there.
                FlushBossHits();

                SendEvent(ReportProtocol.EventBossKill, state.Key ?? string.Empty, bossName, state.Attacker);
            }
        }
    }

    private static string BossNameOf(HitState state)
    {
        string bossName;
        BossInfo info;
        if (BossCatalog.TryGet(state.Prefab, out info))
        {
            bossName = info.DisplayName;
        }
        else
        {
            // Not a boss the mod knows: the creature's English name (see ResolveEnemyName), never the sender's
            // language.
            bossName = state.Enemy;
            if (string.IsNullOrWhiteSpace(bossName))
            {
                bossName = EnglishNames.CreatureToEnglish(state.Prefab, null);
            }

            bossName = BossCatalog.CapitalizeFirst(bossName);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.BossNameOf", Number2,
                $"ReportTracker.BossNameOf: returns {bossName} (line 33) - prefab={state.Prefab}");
        }

        return bossName;
    }

    /// <summary>
    ///     A player hit a boss this game owns. Only the best hit per boss matters, so this keeps it for the next flush
    ///     and sends nothing for a hit that does not beat the best one this game already sent for that boss.
    /// </summary>
    private static void ReportBossHit(HitState state, float damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportBossHit", Number2,
                $"ReportTracker.ReportBossHit(state={state}, damage={damage})");
        }

        if (!string.IsNullOrEmpty(state.InstanceKey) && !float.IsNaN(damage) && !float.IsInfinity(damage))
        {
            try
            {
                HandleBossHit(state, damage);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportTracker.Hits.85: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Could not record a boss hit.", ex);
            }
        }
    }

    private static void HandleBossHit(HitState state, float damage)
    {
        if (IsServerProcess())
        {
            ReportStats.RecordBossHit(state.InstanceKey, state.Attacker, damage, state.Weapon);
        }
        else
        {
            PendingBossHit pending = PendingBossToBeat(state.InstanceKey, damage);
            if (pending != null)
            {
                pending.Damage = damage;
                pending.Player = state.Attacker;
                pending.Weapon = state.Weapon;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.HandleBossHit", Number2,
                $"ReportTracker.HandleBossHit: key={state.InstanceKey}, damage={damage}");
        }
    }

    /// <summary>The pending best hit of this boss when <paramref name="damage" /> beats it, else null.</summary>
    private static PendingBossHit PendingBossToBeat(string instanceKey, float damage)
    {
        PendingBossHit result = null;

        float sentBest;
        if (!(SentBossBest.TryGetValue(instanceKey, out sentBest) && damage <= sentBest))
        {
            PendingBossHit pending;
            if (!PendingBossHits.TryGetValue(instanceKey, out pending) && PendingBossHits.Count < MaxPendingPlayers)
            {
                pending = new PendingBossHit();
                PendingBossHits[instanceKey] = pending;
            }

            if (pending != null && damage > pending.Damage)
            {
                result = pending;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.PendingBossToBeat", Number2,
                $"ReportTracker.PendingBossToBeat: returns {result} (line 95) - key={instanceKey}, damage={damage}");
        }

        return result;
    }

    /// <summary>
    ///     A player hit a mob (not a boss) this game owns. Only the best hit per player and kind of mob matters, so
    ///     this keeps it for the next flush and sends nothing for a hit that does not beat the best one this game
    ///     already sent.
    /// </summary>
    private static void ReportMobHit(HitState state, float damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportMobHit", Number2,
                $"ReportTracker.ReportMobHit(state={state}, damage={damage})");
        }

        if (!string.IsNullOrEmpty(state.Attacker) && !float.IsNaN(damage) && !float.IsInfinity(damage))
        {
            try
            {
                HandleMobHit(state, damage);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportTracker.Hits.132: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Could not record a mob hit.", ex);
            }
        }
    }

    private static void HandleMobHit(HitState state, float damage)
    {
        if (IsServerProcess())
        {
            ReportStats.RecordMobHit(state.Attacker, state.Prefab, state.Enemy, damage);
        }
        else
        {
            PendingMobHit pending = PendingMobToBeat(state, damage);
            if (pending != null)
            {
                pending.Damage = damage;
                pending.Enemy = state.Enemy;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.HandleMobHit", Number2,
                $"ReportTracker.HandleMobHit: attacker={state.Attacker}, damage={damage}");
        }
    }

    /// <summary>The pending best hit of this player on this kind of mob when the damage beats it, else null.</summary>
    private static PendingMobHit PendingMobToBeat(HitState state, float damage)
    {
        PendingMobHit result = null;
        string key = MobHitKey(state.Attacker, state.Prefab);

        float sentBest;
        if (!(SentMobBest.TryGetValue(key, out sentBest) && damage <= sentBest))
        {
            PendingMobHit pending;
            if (!PendingMobHits.TryGetValue(key, out pending) && PendingMobHits.Count < MaxPendingMobHits)
            {
                pending = new PendingMobHit { Player = state.Attacker, Prefab = state.Prefab ?? string.Empty };
                PendingMobHits[key] = pending;
            }

            if (pending != null && damage > pending.Damage)
            {
                result = pending;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.PendingMobToBeat", Number2,
                $"ReportTracker.PendingMobToBeat: returns {result} (line 150) - key={key}, damage={damage}");
        }

        return result;
    }

    /// <summary>
    ///     The dictionary key of a (player, kind of mob) pair. The unit separator cannot be part of a prefab name.
    /// </summary>
    private static string MobHitKey(string player, string prefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.MobHitKey", Number2,
                $"ReportTracker.MobHitKey(player={player}, prefab={prefab})");
        }

        {
            string mobHitKey = (player ?? string.Empty) + "\u001f" + (prefab ?? string.Empty);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.MobHitKey:141", Number2,
                    $"ReportTracker.MobHitKey: returns {mobHitKey} (line 141)");
            }

            return mobHitKey;
        }
    }

    private static void ReportMobKill(string player, string mobPrefab, string mobName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportMobKill", Number2,
                $"ReportTracker.ReportMobKill(player={player}, mobPrefab={mobPrefab}, mobName={mobName})");
        }

        try
        {
            if (IsServerProcess())
            {
                ReportStats.RecordMobKill(player, mobPrefab, mobName);
            }
            else
            {
                SendEvent(ReportProtocol.EventMobKill, mobPrefab ?? string.Empty, mobName ?? string.Empty,
                    player ?? string.Empty);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Hits.158: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not record mob type kill.", ex);
        }
    }

    /// <summary>The hit being applied right now, between the RPC_Damage prefix and postfix.</summary>
    private sealed class HitState
    {
        internal string Attacker;

        /// <summary>The creature's name for the report: English, or a name key the server turns into English.</summary>
        internal string Enemy;

        internal bool Finalized;
        internal int Frame;
        internal float HealthBefore;

        /// <summary>
        ///     The hit being applied. Valheim lowers it in place (resistances, backstab, stagger) before it takes the
        ///     health off, so once the creature has died its total is the full damage of the blow, also the part that
        ///     was more than the creature had left (see Process).
        /// </summary>
        internal HitData Hit;

        /// <summary>
        ///     For a boss: the identity the server uses for the per-boss numbers (BossCatalog.InstanceKey), or null
        ///     when the boss's object could not be identified.
        /// </summary>
        internal string InstanceKey;

        internal bool IsBoss;
        internal string Key;
        internal string Prefab;
        internal Character Target;

        internal string Weapon;
    }

    /// <summary>The best single hit of one player since this game last sent one (waiting for the next flush).</summary>
    private sealed class PendingHit
    {
        internal float Damage;
        internal string Enemy;
        internal string Weapon;
    }

    /// <summary>The best hit one boss received since this game last sent one (waiting for the next flush).</summary>
    private sealed class PendingBossHit
    {
        internal float Damage;
        internal string Player;
        internal string Weapon;
    }

    /// <summary>
    ///     The best hit one player landed on one kind of mob since this game last sent one (waiting for the next
    ///     flush).
    /// </summary>
    private sealed class PendingMobHit
    {
        internal float Damage;
        internal string Enemy;
        internal string Player;
        internal string Prefab;
    }

    private sealed class PendingActivity
    {
        internal float Damage;
        internal int Kills;
    }
}
