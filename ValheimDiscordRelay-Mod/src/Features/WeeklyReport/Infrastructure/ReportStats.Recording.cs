// ReportStats.Recording.cs - Report Stats

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportStats
{
    // ---------------------------------------------------------------- recording

    internal static void RecordJoin(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordJoin", LogSeconds, $"ReportStats.RecordJoin(name={name})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordJoin:19", LogSeconds,
                    $"ReportStats.RecordJoin: returns (line 19) - inputs (name={name})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordJoin:23", LogSeconds,
                    $"ReportStats.RecordJoin: returns (line 23) - inputs (name={name})");
            }

            return;
        }

        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordJoin:29", LogSeconds,
                        $"ReportStats.RecordJoin: returns (line 29) - inputs (name={name})");
                }

                return;
            }

            player.Joined = true;
            _dirty = true;
        }
    }

    internal static void RecordDeath(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordDeath", LogSeconds, $"ReportStats.RecordDeath(name={name})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeath:40", LogSeconds,
                    $"ReportStats.RecordDeath: returns (line 40) - inputs (name={name})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeath:44", LogSeconds,
                    $"ReportStats.RecordDeath: returns (line 44) - inputs (name={name})");
            }

            return;
        }

        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordDeath:50", LogSeconds,
                        $"ReportStats.RecordDeath: returns (line 50) - inputs (name={name})");
                }

                return;
            }

            player.Deaths++;
            _dirty = true;
        }

        RelayDiagnostics.Debug("[Report] Death recorded for '" + clean + "'.");
    }

    /// <param name="cause">
    ///     The cause of death: a creature's name (English, a name key or a prefab name, all turned into English here)
    ///     or a plain English description such as "Drowning".
    /// </param>
    /// <param name="killerPrefab">
    ///     The killer's prefab name, or null/empty for an environmental cause. It names a creature exactly like
    ///     RecordMobDeath does (the built-in creature table), so the Death causes and Killer mobs tabs always call a
    ///     creature the same.
    /// </param>
    internal static void RecordDeathCause(string playerName, string cause, string killerPrefab = null)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordDeathCause", LogSeconds,
                $"ReportStats.RecordDeathCause(playerName={playerName}, cause={cause}, killerPrefab={killerPrefab})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathCause:66", LogSeconds,
                    $"ReportStats.RecordDeathCause: returns (line 66) - inputs (playerName={playerName}, " +
                    $"cause={cause}, killerPrefab={killerPrefab})");
            }

            return;
        }

        string clean = NormalizeName(playerName);
        string label = CreatureLabel(cause, killerPrefab, "Unknown / environment");
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathCause:69", LogSeconds,
                    $"ReportStats.RecordDeathCause: returns (line 69) - inputs (playerName={playerName}, " +
                    $"cause={cause}, killerPrefab={killerPrefab})");
            }

            return;
        }

        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordDeathCause:73", LogSeconds,
                        $"ReportStats.RecordDeathCause: returns (line 73) - inputs (playerName={playerName}, " +
                        $"cause={cause}, killerPrefab={killerPrefab})");
                }

                return;
            }

            AddCount(player.DeathCauses, label, 1);
            _dirty = true;
        }
    }

    /// <summary>
    ///     The finishing hit of a death: the hit that took the player's health to zero. Only the biggest one per player
    ///     and cause of death is kept. The cause is named exactly like the one of RecordDeathCause, so a cause and its
    ///     finishing hit always meet under the same name.
    /// </summary>
    /// <param name="playerName">The player who died.</param>
    /// <param name="cause">The cause of death, as given to RecordDeathCause.</param>
    /// <param name="killerPrefab">
    ///     The killer's prefab name, as given to RecordDeathCause (null/empty for the environment).
    /// </param>
    /// <param name="damage">The total damage of the finishing hit.</param>
    /// <param name="damageType">The damage type of the hit ("Slash", "Fire"...); may be empty.</param>
    internal static void RecordDeathHit(string playerName, string cause, string killerPrefab, double damage,
        string damageType)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordDeathHit", LogSeconds,
                $"ReportStats.RecordDeathHit(playerName={playerName}, cause={cause}, killerPrefab={killerPrefab}, " +
                $"damage={damage}, damageType={damageType})");
        }

        bool usable = Collecting() && !double.IsNaN(damage) && !double.IsInfinity(damage) && damage > 0.0;
        string clean = usable ? NormalizeName(playerName) : null;

        if (clean != null)
        {
            string label = CreatureLabel(cause, killerPrefab, "Unknown / environment");
            string type = NormalizeName(damageType) ?? string.Empty;
            if (type.Length > MaxDamageTypeChars)
            {
                type = type.Substring(0, MaxDamageTypeChars);
            }

            double capped = Math.Min(damage, MaxDamagePerEntry);
            lock (Sync)
            {
                StoreDeathHitLocked(clean, label, type, capped);
            }
        }
    }

    /// <summary>Keeps the hit when it is the biggest of this cause (or the first). Caller holds Sync.</summary>
    private static void StoreDeathHitLocked(string clean, string label, string type, double damage)
    {
        bool changed = false;
        ReportPlayer player = GetOrAddLocked(clean);

        if (player != null)
        {
            ReportDeathHit known;
            if (player.DeathCauseHits.TryGetValue(label, out known))
            {
                if (damage > known.Damage)
                {
                    known.Damage = damage;
                    known.Type = type;
                    changed = true;
                }
            }
            else if (player.DeathCauseHits.Count < MaxDeathHitsPerPlayer)
            {
                player.DeathCauseHits[label] = new ReportDeathHit { Damage = damage, Type = type };
                changed = true;
            }
            else
            {
                // The player has as many death hits as are kept: this one is left out.
            }

            if (changed)
            {
                _dirty = true;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.StoreDeathHitLocked", LogSeconds,
                $"ReportStats.StoreDeathHitLocked: changed={changed}, player={clean}, label={label}, damage={damage}");
        }
    }

    /// <param name="mobPrefab">The killer's prefab name; empty when nothing killed the player (environment).</param>
    /// <param name="mobName">
    ///     The killer's name when the sender knows it (English or a name key); may be empty. Ignored when there is no
    ///     killer prefab.
    /// </param>
    internal static void RecordMobDeath(string playerName, string mobPrefab, string mobName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordMobDeath", LogSeconds,
                $"ReportStats.RecordMobDeath(playerName={playerName}, mobPrefab={mobPrefab}, mobName={mobName})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobDeath:130", LogSeconds,
                    $"ReportStats.RecordMobDeath: returns (line 130) - inputs (playerName={playerName}, " +
                    $"mobPrefab={mobPrefab}, mobName={mobName})");
            }

            return;
        }

        string clean = NormalizeName(playerName);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobDeath:132", LogSeconds,
                    $"ReportStats.RecordMobDeath: returns (line 132) - inputs (playerName={playerName}, " +
                    $"mobPrefab={mobPrefab}, mobName={mobName})");
            }

            return;
        }

        // No killer prefab means nothing killed the player (drowning, falling...): that is a cause of death, not a mob.
        if (string.IsNullOrWhiteSpace(mobPrefab))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobDeath:134", LogSeconds,
                    $"ReportStats.RecordMobDeath: returns (line 134) - inputs (playerName={playerName}, " +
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
                    ModLog.Every("ReportStats.RecordMobDeath:139", LogSeconds,
                        $"ReportStats.RecordMobDeath: returns (line 139) - inputs (playerName={playerName}, " +
                        $"mobPrefab={mobPrefab}, mobName={mobName})");
                }

                return;
            }

            AddCount(player.DeathsByMob, mob, 1);
            _dirty = true;
        }
    }

    /// <summary>
    ///     Adds damage dealt and mob kills made by one player. Implausible values are clamped or ignored.
    /// </summary>
    internal static void RecordActivity(string name, float damage, int mobKills)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordActivity", LogSeconds,
                $"ReportStats.RecordActivity(name={name}, damage={damage}, mobKills={mobKills})");
        }

        string clean = Collecting() ? NormalizeName(name) : null;

        if (clean != null)
        {
            float sane = float.IsNaN(damage) || float.IsInfinity(damage) || damage < 0f ? 0f : damage;
            double dealt = Math.Min(sane, MaxDamagePerEntry);
            int kills = Math.Max(0, Math.Min(mobKills, MaxMobKillsPerEntry));

            if (dealt > 0.0 || kills != 0)
            {
                lock (Sync)
                {
                    ReportPlayer player = GetOrAddLocked(clean);
                    if (player != null)
                    {
                        player.Damage += dealt;
                        player.MobKills += kills;
                        _dirty = true;
                    }
                }
            }
        }
    }
}
