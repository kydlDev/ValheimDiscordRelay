// ReportStats.Part2.cs - more members of ReportStats (class split: no class over 500 lines)

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportStats
{
    internal static void RecordHighestHit(string playerName, double damage, string weapon, string enemy)
    {
        string clean = CountsAsHit(damage) ? NormalizeName(playerName) : null;
        if (clean != null)
        {
            lock (Sync)
            {
                ReportPlayer player = GetOrAddLocked(clean);
                if (player != null && damage > player.HighestHitDamage)
                {
                    player.HighestHitDamage = Math.Min(damage, MaxDamagePerEntry);
                    // Always stored as an English name, whatever language or form (key, prefab name) the sender's game
                    // used.
                    player.HighestHitWeapon =
                        Shortened(NormalizeName(EnglishNames.ToEnglish(weapon)) ?? "Unknown weapon");
                    // Same for the enemy: a name key or prefab name becomes the creature's English name.
                    player.HighestHitEnemy = Shortened(CreatureLabel(enemy, null, "Unknown enemy"));
                    _dirty = true;
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordHighestHit", LogSeconds,
                $"ReportStats.RecordHighestHit: player={clean}, damage={damage}, weapon={weapon}, enemy={enemy}");
        }
    }

    /// <summary>Expected outcome: true for a real, positive amount while statistics are collected.</summary>
    private static bool CountsAsHit(double damage)
    {
        bool counts = damage > 0.0 && !double.IsInfinity(damage) && Collecting(); // NaN is never above 0
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.CountsAsHit", LogSeconds,
                $"ReportStats.CountsAsHit: damage={damage}: returns {counts}");
        }

        return counts;
    }

    private static string Shortened(string name)
    {
        string shortened = name.Length > ReportProtocol.MaxNameChars
            ? name.Substring(0, ReportProtocol.MaxNameChars)
            : name;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.Shortened", LogSeconds, $"ReportStats.Shortened: returns {shortened}");
        }

        return shortened;
    }

    /// <param name="mobPrefab">The mob's prefab name (may carry "(Clone)").</param>
    /// <param name="mobName">The mob's name when the sender knows it (English or a name key); may be empty.</param>
    internal static void RecordMobKill(string playerName, string mobPrefab, string mobName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordMobKill", LogSeconds,
                $"ReportStats.RecordMobKill(playerName={playerName}, mobPrefab={mobPrefab}, mobName={mobName})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobKill:205", LogSeconds,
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
                ModLog.Every("ReportStats.RecordMobKill:207", LogSeconds,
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
                    ModLog.Every("ReportStats.RecordMobKill:212", LogSeconds,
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
        string clean = CountsAsHit(damage) ? NormalizeName(playerName) : null;
        bool stored = false;
        if (clean != null)
        {
            string mob = CreatureLabel(mobName, mobPrefab, "Unknown mob");
            double capped = Math.Min(damage, MaxDamagePerEntry);
            lock (Sync)
            {
                ReportPlayer player = GetOrAddLocked(clean);
                stored = player != null && IsBestHitLocked(player, mob, capped);
                if (stored)
                {
                    player.MobBestHits[mob] = capped;
                    _dirty = true;
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordMobHit", LogSeconds,
                $"ReportStats.RecordMobHit: player={clean}, prefab={mobPrefab}, name={mobName}, damage={damage}: " +
                $"{stored}");
        }
    }

    /// <summary>
    ///     Expected outcome: true when the hit beats the player's best one on that creature, or is the first one and
    ///     the list still has room.
    /// </summary>
    private static bool IsBestHitLocked(ReportPlayer player, string mob, double damage)
    {
        double best;
        bool known = player.MobBestHits.TryGetValue(mob, out best);
        bool isBest = known ? damage > best : player.MobBestHits.Count < MaxMobHitsPerPlayer;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.IsBestHitLocked", LogSeconds,
                $"ReportStats.IsBestHitLocked: mob={mob}, damage={damage}, best={best}: returns {isBest}");
        }

        return isBest;
    }
}
