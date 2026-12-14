// ReportStats.Part2.cs - more members of ReportStats (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportStats
{
    internal static void RecordHighestHit(string playerName, double damage, string weapon, string enemy)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordHighestHit", Number2,
                $"ReportStats.RecordHighestHit(playerName={playerName}, damage={damage}, weapon={weapon}, " +
                $"enemy={enemy})");
        }

        if (!Collecting() || double.IsNaN(damage) || double.IsInfinity(damage) || damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordHighestHit:182", Number2,
                    $"ReportStats.RecordHighestHit: returns (line 182) - inputs (playerName={playerName}, " +
                    $"damage={damage}, weapon={weapon}, enemy={enemy})");
            }

            return;
        }

        string clean = NormalizeName(playerName);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordHighestHit:184", Number2,
                    $"ReportStats.RecordHighestHit: returns (line 184) - inputs (playerName={playerName}, " +
                    $"damage={damage}, weapon={weapon}, enemy={enemy})");
            }

            return;
        }

        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null || damage <= player.HighestHitDamage)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordHighestHit:188", Number2,
                        $"ReportStats.RecordHighestHit: returns (line 188) - inputs (playerName={playerName}, " +
                        $"damage={damage}, weapon={weapon}, enemy={enemy})");
                }

                return;
            }

            player.HighestHitDamage = Math.Min(damage, MaxDamagePerEntry);
            // Always stored as an English name, whatever language or form (key, prefab name) the sender's game used.
            player.HighestHitWeapon = NormalizeName(EnglishNames.ToEnglish(weapon)) ?? "Unknown weapon";
            // Same for the enemy: a name key or prefab name becomes the creature's English name.
            player.HighestHitEnemy = CreatureLabel(enemy, null, "Unknown enemy");
            if (player.HighestHitWeapon.Length > ReportProtocol.MaxNameChars)
            {
                player.HighestHitWeapon = player.HighestHitWeapon.Substring(0, ReportProtocol.MaxNameChars);
            }

            if (player.HighestHitEnemy.Length > ReportProtocol.MaxNameChars)
            {
                player.HighestHitEnemy = player.HighestHitEnemy.Substring(0, ReportProtocol.MaxNameChars);
            }

            _dirty = true;
        }
    }

    /// <param name="mobPrefab">The mob's prefab name (may carry "(Clone)").</param>
    /// <param name="mobName">The mob's name when the sender knows it (English or a name key); may be empty.</param>
    internal static void RecordMobKill(string playerName, string mobPrefab, string mobName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordMobKill", Number2,
                $"ReportStats.RecordMobKill(playerName={playerName}, mobPrefab={mobPrefab}, mobName={mobName})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobKill:205", Number2,
                    $"ReportStats.RecordMobKill: returns (line 205) - inputs (playerName={playerName}, " +
                    $"mobPrefab={mobPrefab}, mobName={mobName})");
            }

            return;
        }

        string clean = NormalizeName(playerName);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobKill:207", Number2,
                    $"ReportStats.RecordMobKill: returns (line 207) - inputs (playerName={playerName}, " +
                    $"mobPrefab={mobPrefab}, mobName={mobName})");
            }

            return;
        }

        string mob = CreatureLabel(mobName, mobPrefab, "Unknown mob");
        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordMobKill:212", Number2,
                        $"ReportStats.RecordMobKill: returns (line 212) - inputs (playerName={playerName}, " +
                        $"mobPrefab={mobPrefab}, mobName={mobName})");
                }

                return;
            }

            AddCount(player.MobKillsByType, mob, 1);
            _dirty = true;
        }
    }

    /// <summary>
    ///     A hit a player landed on a mob (not a boss). Only the biggest one per player and kind of mob is kept. The
    ///     name is worked out exactly like the one of a mob kill (RecordMobKill), so the two always meet under the same
    ///     key.
    /// </summary>
    /// <param name="playerName">The player who landed the hit.</param>
    /// <param name="mobPrefab">The mob's prefab name (may carry "(Clone)").</param>
    /// <param name="mobName">The mob's name when the sender knows it (English or a name key); may be empty.</param>
    /// <param name="damage">The health the hit removed.</param>
    internal static void RecordMobHit(string playerName, string mobPrefab, string mobName, double damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordMobHit", Number2,
                $"ReportStats.RecordMobHit(playerName={playerName}, mobPrefab={mobPrefab}, mobName={mobName}, " +
                $"damage={damage})");
        }

        if (!Collecting() || double.IsNaN(damage) || double.IsInfinity(damage) || damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobHit:229", Number2,
                    $"ReportStats.RecordMobHit: returns (line 229) - inputs (playerName={playerName}, " +
                    $"mobPrefab={mobPrefab}, mobName={mobName}, damage={damage})");
            }

            return;
        }

        string clean = NormalizeName(playerName);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobHit:231", Number2,
                    $"ReportStats.RecordMobHit: returns (line 231) - inputs (playerName={playerName}, " +
                    $"mobPrefab={mobPrefab}, mobName={mobName}, damage={damage})");
            }

            return;
        }

        string mob = CreatureLabel(mobName, mobPrefab, "Unknown mob");
        damage = Math.Min(damage, MaxDamagePerEntry);
        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordMobHit:237", Number2,
                        $"ReportStats.RecordMobHit: returns (line 237) - inputs (playerName={playerName}, " +
                        $"mobPrefab={mobPrefab}, mobName={mobName}, damage={damage})");
                }

                return;
            }

            double best;
            if (player.MobBestHits.TryGetValue(mob, out best))
            {
                if (damage <= best)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStats.RecordMobHit:242", Number2,
                            $"ReportStats.RecordMobHit: returns (line 242) - inputs (playerName={playerName}, " +
                            $"mobPrefab={mobPrefab}, mobName={mobName}, damage={damage})");
                    }

                    return;
                }
            }
            else if (player.MobBestHits.Count >= MaxMobHitsPerPlayer)
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStats.RecordMobHit:246", Number2,
                            $"ReportStats.RecordMobHit: returns (line 246) - inputs (playerName={playerName}, " +
                            $"mobPrefab={mobPrefab}, mobName={mobName}, damage={damage})");
                    }

                    return;
                }
            }
            else
            {
                // nothing else to do for this case
            }

            player.MobBestHits[mob] = damage;
            _dirty = true;
        }
    }
}
