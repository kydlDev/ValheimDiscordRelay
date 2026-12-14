// ReportStats.Bosses.cs - The boss side of the weekly report statistics (a part of ReportStats, split out of ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     The boss side of the weekly report statistics (a part of ReportStats, split out of ReportStats.Recording.cs,
///     release gate G04).
/// </summary>
[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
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
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportStats
{
    private const double Number2 = 2d;

    /// <summary>
    ///     Counts one boss kill. The numbers collected about this boss while it was alive (players it killed, the
    ///     highest hit it received) are moved onto the kill.
    /// </summary>
    /// <param name="key">Identity of the boss object (so the same kill is not counted twice); may be empty.</param>
    /// <param name="bossName">The boss's display name.</param>
    /// <param name="killer">The player who landed the killing blow; may be empty.</param>
    internal static void RecordBossKill(string key, string bossName, string killer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordBossKill", Number2,
                $"ReportStats.RecordBossKill(key={key}, bossName={bossName}, killer={killer})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordBossKill:265", Number2,
                    $"ReportStats.RecordBossKill: returns (line 265) - inputs (key={key}, bossName={bossName}, " +
                    $"killer={killer})");
            }

            return;
        }

        // Known bosses arrive with their English name; any other creature may arrive as a name key or prefab name.
        string boss = EnglishNames.CreatureToEnglish(BossCatalog.StripTags(bossName), null);
        if (boss.Length == 0)
        {
            boss = "Unknown boss";
        }

        if (boss.Length > ReportProtocol.MaxNameChars)
        {
            boss = boss.Substring(0, ReportProtocol.MaxNameChars);
        }

        string killerName = NormalizeName(killer) ?? string.Empty;

        // The same identity the players' games use for this boss when they report its hits and the players it killed.
        string instanceKey = BossCatalog.InstanceKeyForName(boss, key) ?? string.Empty;
        if (instanceKey.Length > ReportProtocol.MaxNameChars)
        {
            instanceKey = string.Empty;
        }

        int playerKills = 0;
        double hitDamage = 0.0;

        lock (Sync)
        {
            if (!string.IsNullOrEmpty(key))
            {
                if (!SeenBossKeys.Add(key))
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStats.RecordBossKill:289", Number2,
                            $"ReportStats.RecordBossKill: returns (line 289) - inputs (key={key}, " +
                            $"bossName={bossName}, killer={killer})");
                    }

                    return;
                }

                // Saved even when the kill list below is full, so the key is still remembered after a restart.
                _dirty = true;
            }

            if (BossKills.Count >= MaxBossKills)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordBossKill:296", Number2,
                        $"ReportStats.RecordBossKill: returns (line 296) - inputs (key={key}, bossName={bossName}, " +
                        $"killer={killer})");
                }

                return;
            }

            var row = new ReportBossKill
            {
                Boss = boss,
                Killer = killerName,
                TimeUtc = DateTime.UtcNow,
                InstanceKey = instanceKey
            };

            BossFight fight;
            if (instanceKey.Length > 0 && BossFights.TryGetValue(instanceKey, out fight))
            {
                row.PlayerKills = fight.PlayerKills;
                row.HighestHit = fight.HighestHit;
                row.HighestHitBy = fight.HighestHitBy;
                row.HighestHitWeapon = fight.HighestHitWeapon;
                BossFights.Remove(instanceKey);
            }

            BossKills.Add(row);

            // The player who landed the killing blow always has a row, so the Players tab can show their boss kill.
            if (killerName.Length > 0)
            {
                GetOrAddLocked(killerName);
            }

            playerKills = row.PlayerKills;
            hitDamage = row.HighestHit;
            _dirty = true;
        }

        RelayDiagnostics.Info("[Report] Boss kill recorded: '" + boss + "'" +
                              (killerName.Length > 0 ? " (killing blow by '" + killerName + "')" : string.Empty) +
                              ", players killed by it: " + playerKills.ToString(CultureInfo.InvariantCulture) +
                              ", highest hit received: " +
                              Math.Round(hitDamage).ToString(CultureInfo.InvariantCulture) + ".");
    }

    /// <summary>
    ///     A boss killed a player. Counted for that boss object (not for the boss type), every time: the same player
    ///     dying to the same boss three times is three.
    /// </summary>
    /// <param name="killerPrefab">The killer's prefab name (a phase of a multi-phase boss shares one fight).</param>
    /// <param name="objectKey">
    ///     The killer's object key (BossAnnouncer.MakeKey), reported by the dying player's game.
    /// </param>
    internal static void RecordBossPlayerKill(string killerPrefab, string objectKey)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordBossPlayerKill", Number2,
                $"ReportStats.RecordBossPlayerKill(killerPrefab={killerPrefab}, objectKey={objectKey})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordBossPlayerKill:337", Number2,
                    $"ReportStats.RecordBossPlayerKill: returns (line 337) - inputs (killerPrefab={killerPrefab}, " +
                    $"objectKey={objectKey})");
            }

            return;
        }

        string instanceKey = BossCatalog.InstanceKey(killerPrefab, (objectKey ?? string.Empty).Trim());
        if (string.IsNullOrEmpty(instanceKey) || instanceKey.Length > ReportProtocol.MaxNameChars)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordBossPlayerKill:341", Number2,
                    $"ReportStats.RecordBossPlayerKill: returns (line 341) - inputs (killerPrefab={killerPrefab}, " +
                    $"objectKey={objectKey})");
            }

            return;
        }

        lock (Sync)
        {
            ReportBossKill row = FindRecentBossKillLocked(instanceKey);
            if (row != null)
            {
                row.PlayerKills++;
            }
            else
            {
                GetOrAddBossFightLocked(instanceKey).PlayerKills++;
            }

            _dirty = true;
        }
    }

    /// <summary>
    ///     A hit a boss received. Only the biggest one per boss is kept. Games report the best hit they measured, and a
    ///     boss is measured by whichever game owns it at the moment, so this keeps the highest of everything it hears.
    /// </summary>
    /// <param name="instanceKey">
    ///     BossCatalog.InstanceKey of the boss, as worked out by the game that measured the hit.
    /// </param>
    /// <param name="playerName">The player who landed the hit.</param>
    /// <param name="damage">The health the hit removed.</param>
    /// <param name="weapon">The weapon (English, or a key that is turned into English here).</param>
    internal static void RecordBossHit(string instanceKey, string playerName, double damage, string weapon)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordBossHit", Number2,
                $"ReportStats.RecordBossHit(instanceKey={instanceKey}, playerName={playerName}, damage={damage}, " +
                $"weapon={weapon})");
        }

        if (!Collecting() || double.IsNaN(damage) || double.IsInfinity(damage) || damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordBossHit:367", Number2,
                    $"ReportStats.RecordBossHit: returns (line 367) - inputs (instanceKey={instanceKey}, " +
                    $"playerName={playerName}, damage={damage}, weapon={weapon})");
            }

            return;
        }

        instanceKey = (instanceKey ?? string.Empty).Trim();
        if (instanceKey.Length == 0 || instanceKey.Length > ReportProtocol.MaxNameChars)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordBossHit:371", Number2,
                    $"ReportStats.RecordBossHit: returns (line 371) - inputs (instanceKey={instanceKey}, " +
                    $"playerName={playerName}, damage={damage}, weapon={weapon})");
            }

            return;
        }

        damage = Math.Min(damage, MaxDamagePerEntry);
        string by = NormalizeName(playerName) ?? string.Empty;
        string weaponName = NormalizeName(EnglishNames.ToEnglish(weapon)) ?? "Unknown weapon";

        lock (Sync)
        {
            ReportBossKill row = FindRecentBossKillLocked(instanceKey);
            if (row != null)
            {
                if (damage > row.HighestHit)
                {
                    row.HighestHit = damage;
                    row.HighestHitBy = by;
                    row.HighestHitWeapon = weaponName;
                    _dirty = true;
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStats.RecordBossHit:389", Number2,
                            $"ReportStats.RecordBossHit: returns (line 389) - inputs (instanceKey={instanceKey}, " +
                            $"playerName={playerName}, damage={damage}, weapon={weapon})");
                    }

                    return;
                }
            }

            BossFight fight = GetOrAddBossFightLocked(instanceKey);
            if (damage > fight.HighestHit)
            {
                fight.HighestHit = damage;
                fight.HighestHitBy = by;
                fight.HighestHitWeapon = weaponName;
            }

            _dirty = true;
        }
    }

    /// <summary>
    ///     The newest boss kill of this boss that is recent enough to still take late news, or null. Caller must hold
    ///     Sync.
    /// </summary>
    private static ReportBossKill FindRecentBossKillLocked(string instanceKey)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.FindRecentBossKillLocked", Number2,
                $"ReportStats.FindRecentBossKillLocked(instanceKey={instanceKey})");
        }

        for (int i = BossKills.Count - 1; i >= 0; i--)
        {
            ReportBossKill kill = BossKills[i];
            if (!string.Equals(kill.InstanceKey, instanceKey, StringComparison.Ordinal))
            {
                continue;
            }

            // The newest kill of this boss is the only one that can be meant.
            {
                ReportBossKill findRecentBossKillLocked =
                    DateTime.UtcNow - kill.TimeUtc <= BossLateUpdateWindow ? kill : null;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.FindRecentBossKillLocked:417", Number2,
                        $"ReportStats.FindRecentBossKillLocked: returns {findRecentBossKillLocked} (line 417)");
                }

                return findRecentBossKillLocked;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.FindRecentBossKillLocked:420", Number2,
                    $"ReportStats.FindRecentBossKillLocked: returns null (line 420) - inputs " +
                    $"(instanceKey={instanceKey})");
            }

            return null;
        }
    }

    /// <summary>
    ///     The fight of this boss, created when it is not known yet (the oldest fight makes room when the list is
    ///     full). Caller must hold Sync.
    /// </summary>
    private static BossFight GetOrAddBossFightLocked(string instanceKey)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.GetOrAddBossFightLocked", Number2,
                $"ReportStats.GetOrAddBossFightLocked(instanceKey={instanceKey})");
        }

        BossFight fight;
        if (!BossFights.TryGetValue(instanceKey, out fight))
        {
            PruneBossFightsLocked();

            if (BossFights.Count >= MaxBossFights)
            {
                string oldestKey = null;
                DateTime oldest = DateTime.MaxValue;
                foreach (KeyValuePair<string, BossFight> entry in BossFights)
                {
                    if (entry.Value.LastUpdateUtc < oldest)
                    {
                        oldest = entry.Value.LastUpdateUtc;
                        oldestKey = entry.Key;
                    }
                }

                if (oldestKey != null)
                {
                    BossFights.Remove(oldestKey);
                }
            }

            fight = new BossFight();
            BossFights[instanceKey] = fight;
        }

        fight.LastUpdateUtc = DateTime.UtcNow;
        {
            BossFight getOrAddBossFightLocked = fight;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.GetOrAddBossFightLocked:457", Number2,
                    $"ReportStats.GetOrAddBossFightLocked: returns {getOrAddBossFightLocked} (line 457)");
            }

            return getOrAddBossFightLocked;
        }
    }

    /// <summary>Forgets the fights that have had no news for BossFightMaxAge. Caller must hold Sync.</summary>
    private static void PruneBossFightsLocked()
    {
        if (BossFights.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.PruneBossFightsLocked:465", Number2,
                    $"ReportStats.PruneBossFightsLocked: returns (line 465) - when BossFights.Count == 0: " +
                    $"BossFights.Count={BossFights.Count}");
            }

            return;
        }

        DateTime limit = DateTime.UtcNow - BossFightMaxAge;
        List<string> old = null;
        foreach (KeyValuePair<string, BossFight> entry in BossFights)
        {
            if (entry.Value.LastUpdateUtc < limit)
            {
                if (old == null)
                {
                    old = new List<string>();
                }

                old.Add(entry.Key);
            }
        }

        if (old == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.PruneBossFightsLocked:480", Number2,
                    $"ReportStats.PruneBossFightsLocked: returns (line 480) - when old == null: old={old}");
            }

            return;
        }

        foreach (string key in old)
        {
            BossFights.Remove(key);
        }
    }
}
