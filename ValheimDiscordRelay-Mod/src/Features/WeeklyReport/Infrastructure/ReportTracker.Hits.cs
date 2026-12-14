// ReportTracker.Hits.cs - Report Tracker

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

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
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportTracker
{
    private static void ReportBossKill(HitState state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportBossKill", Number2, $"ReportTracker.ReportBossKill(state={state})");
        }

        // Multi-phase bosses (Kall Fimbulbringer) die once per phase; only the final phase is a real kill.
        if (BossCatalog.IsIntermediatePhase(state.Prefab))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ReportBossKill:17", Number2,
                    $"ReportTracker.ReportBossKill: returns (line 17) - inputs (state={state})");
            }

            return;
        }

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

        if (IsServerProcess())
        {
            ReportStats.RecordBossKill(state.Key, bossName, state.Attacker);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ReportBossKill:37", Number2,
                        $"ReportTracker.ReportBossKill: returns (line 37) - inputs (state={state})");
                }

                return;
            }
        }

        // The boss's best hit goes first (messages arrive in the order they were sent), so the kill finds it already
        // there.
        FlushBossHits();

        SendEvent(ReportProtocol.EventBossKill, state.Key ?? string.Empty, bossName, state.Attacker);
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

        if (string.IsNullOrEmpty(state.InstanceKey) || float.IsNaN(damage) || float.IsInfinity(damage))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ReportBossHit:54", Number2,
                    $"ReportTracker.ReportBossHit: returns (line 54) - inputs (state={state}, damage={damage})");
            }

            return;
        }

        try
        {
            if (IsServerProcess())
            {
                ReportStats.RecordBossHit(state.InstanceKey, state.Attacker, damage, state.Weapon);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.ReportBossHit:61", Number2,
                            $"ReportTracker.ReportBossHit: returns (line 61) - inputs (state={state}, " +
                            $"damage={damage})");
                    }

                    return;
                }
            }

            float sentBest;
            if (SentBossBest.TryGetValue(state.InstanceKey, out sentBest) && damage <= sentBest)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ReportBossHit:66", Number2,
                        $"ReportTracker.ReportBossHit: returns (line 66) - inputs (state={state}, damage={damage})");
                }

                return;
            }

            PendingBossHit pending;
            if (!PendingBossHits.TryGetValue(state.InstanceKey, out pending))
            {
                if (PendingBossHits.Count >= MaxPendingPlayers)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.ReportBossHit:72", Number2,
                            $"ReportTracker.ReportBossHit: returns (line 72) - inputs (state={state}, " +
                            $"damage={damage})");
                    }

                    return;
                }

                pending = new PendingBossHit();
                PendingBossHits[state.InstanceKey] = pending;
            }

            if (damage <= pending.Damage)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ReportBossHit:79", Number2,
                        $"ReportTracker.ReportBossHit: returns (line 79) - inputs (state={state}, damage={damage})");
                }

                return;
            }

            pending.Damage = damage;
            pending.Player = state.Attacker;
            pending.Weapon = state.Weapon;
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

        if (string.IsNullOrEmpty(state.Attacker) || float.IsNaN(damage) || float.IsInfinity(damage))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ReportMobHit:99", Number2,
                    $"ReportTracker.ReportMobHit: returns (line 99) - inputs (state={state}, damage={damage})");
            }

            return;
        }

        try
        {
            if (IsServerProcess())
            {
                ReportStats.RecordMobHit(state.Attacker, state.Prefab, state.Enemy, damage);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.ReportMobHit:106", Number2,
                            $"ReportTracker.ReportMobHit: returns (line 106) - inputs (state={state}, " +
                            $"damage={damage})");
                    }

                    return;
                }
            }

            string key = MobHitKey(state.Attacker, state.Prefab);

            float sentBest;
            if (SentMobBest.TryGetValue(key, out sentBest) && damage <= sentBest)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ReportMobHit:113", Number2,
                        $"ReportTracker.ReportMobHit: returns (line 113) - inputs (state={state}, damage={damage})");
                }

                return;
            }

            PendingMobHit pending;
            if (!PendingMobHits.TryGetValue(key, out pending))
            {
                if (PendingMobHits.Count >= MaxPendingMobHits)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.ReportMobHit:119", Number2,
                            $"ReportTracker.ReportMobHit: returns (line 119) - inputs (state={state}, " +
                            $"damage={damage})");
                    }

                    return;
                }

                pending = new PendingMobHit { Player = state.Attacker, Prefab = state.Prefab ?? string.Empty };
                PendingMobHits[key] = pending;
            }

            if (damage <= pending.Damage)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ReportMobHit:126", Number2,
                        $"ReportTracker.ReportMobHit: returns (line 126) - inputs (state={state}, damage={damage})");
                }

                return;
            }

            pending.Damage = damage;
            pending.Enemy = state.Enemy;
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
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.ReportMobKill:152", Number2,
                            $"ReportTracker.ReportMobKill: returns (line 152) - inputs (player={player}, " +
                            $"mobPrefab={mobPrefab}, mobName={mobName})");
                    }

                    return;
                }
            }

            SendEvent(ReportProtocol.EventMobKill, mobPrefab ?? string.Empty, mobName ?? string.Empty,
                player ?? string.Empty);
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
