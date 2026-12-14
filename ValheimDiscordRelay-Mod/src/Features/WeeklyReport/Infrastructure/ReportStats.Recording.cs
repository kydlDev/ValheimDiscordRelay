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
            ModLog.Every("ReportStats.RecordJoin", 2d, $"ReportStats.RecordJoin(name={name})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordJoin:19", 2d,
                    $"ReportStats.RecordJoin: returns (line 19) - inputs (name={name})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordJoin:23", 2d,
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
                    ModLog.Every("ReportStats.RecordJoin:29", 2d,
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
            ModLog.Every("ReportStats.RecordDeath", 2d, $"ReportStats.RecordDeath(name={name})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeath:40", 2d,
                    $"ReportStats.RecordDeath: returns (line 40) - inputs (name={name})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeath:44", 2d,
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
                    ModLog.Every("ReportStats.RecordDeath:50", 2d,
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
            ModLog.Every("ReportStats.RecordDeathCause", 2d,
                $"ReportStats.RecordDeathCause(playerName={playerName}, cause={cause}, killerPrefab={killerPrefab})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathCause:66", 2d,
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
                ModLog.Every("ReportStats.RecordDeathCause:69", 2d,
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
                    ModLog.Every("ReportStats.RecordDeathCause:73", 2d,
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
            ModLog.Every("ReportStats.RecordDeathHit", 2d,
                $"ReportStats.RecordDeathHit(playerName={playerName}, cause={cause}, killerPrefab={killerPrefab}, " +
                $"damage={damage}, damageType={damageType})");
        }

        if (!Collecting() || double.IsNaN(damage) || double.IsInfinity(damage) || damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathHit:92", 2d,
                    $"ReportStats.RecordDeathHit: returns (line 92) - inputs (playerName={playerName}, " +
                    $"cause={cause}, killerPrefab={killerPrefab}, damage={damage}, damageType={damageType})");
            }

            return;
        }

        string clean = NormalizeName(playerName);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathHit:94", 2d,
                    $"ReportStats.RecordDeathHit: returns (line 94) - inputs (playerName={playerName}, " +
                    $"cause={cause}, killerPrefab={killerPrefab}, damage={damage}, damageType={damageType})");
            }

            return;
        }

        string label = CreatureLabel(cause, killerPrefab, "Unknown / environment");
        string type = NormalizeName(damageType) ?? string.Empty;
        if (type.Length > MaxDamageTypeChars)
        {
            type = type.Substring(0, MaxDamageTypeChars);
        }

        damage = Math.Min(damage, MaxDamagePerEntry);
        lock (Sync)
        {
            ReportPlayer player = GetOrAddLocked(clean);
            if (player == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStats.RecordDeathHit:102", 2d,
                        $"ReportStats.RecordDeathHit: returns (line 102) - inputs (playerName={playerName}, " +
                        $"cause={cause}, killerPrefab={killerPrefab}, damage={damage}, damageType={damageType})");
                }

                return;
            }

            ReportDeathHit known;
            if (player.DeathCauseHits.TryGetValue(label, out known))
            {
                if (damage <= known.Damage)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStats.RecordDeathHit:107", 2d,
                            $"ReportStats.RecordDeathHit: returns (line 107) - inputs (playerName={playerName}, " +
                            $"cause={cause}, killerPrefab={killerPrefab}, damage={damage}, " +
                            $"damageType={damageType})");
                    }

                    return;
                }

                known.Damage = damage;
                known.Type = type;
            }
            else if (player.DeathCauseHits.Count >= MaxDeathHitsPerPlayer)
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStats.RecordDeathHit:113", 2d,
                            $"ReportStats.RecordDeathHit: returns (line 113) - inputs (playerName={playerName}, " +
                            $"cause={cause}, killerPrefab={killerPrefab}, damage={damage}, " +
                            $"damageType={damageType})");
                    }

                    return;
                }
            }
            else
            {
                player.DeathCauseHits[label] = new ReportDeathHit { Damage = damage, Type = type };
            }

            _dirty = true;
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
            ModLog.Every("ReportStats.RecordMobDeath", 2d,
                $"ReportStats.RecordMobDeath(playerName={playerName}, mobPrefab={mobPrefab}, mobName={mobName})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobDeath:130", 2d,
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
                ModLog.Every("ReportStats.RecordMobDeath:132", 2d,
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
                ModLog.Every("ReportStats.RecordMobDeath:134", 2d,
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
                    ModLog.Every("ReportStats.RecordMobDeath:139", 2d,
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
            ModLog.Every("ReportStats.RecordActivity", 2d,
                $"ReportStats.RecordActivity(name={name}, damage={damage}, mobKills={mobKills})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordActivity:152", 2d,
                    $"ReportStats.RecordActivity: returns (line 152) - inputs (name={name}, damage={damage}, " +
                    $"mobKills={mobKills})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordActivity:156", 2d,
                    $"ReportStats.RecordActivity: returns (line 156) - inputs (name={name}, damage={damage}, " +
                    $"mobKills={mobKills})");
            }

            return;
        }

        if (float.IsNaN(damage) || float.IsInfinity(damage) || damage < 0f)
        {
            damage = 0f;
        }

        double dealt = Math.Min(damage, MaxDamagePerEntry);
        int kills = Math.Max(0, Math.Min(mobKills, MaxMobKillsPerEntry));

        if (dealt <= 0.0 && kills == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordActivity:165", 2d,
                    $"ReportStats.RecordActivity: returns (line 165) - inputs (name={name}, damage={damage}, " +
                    $"mobKills={mobKills})");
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
                    ModLog.Every("ReportStats.RecordActivity:171", 2d,
                        $"ReportStats.RecordActivity: returns (line 171) - inputs (name={name}, damage={damage}, " +
                        $"mobKills={mobKills})");
                }

                return;
            }

            player.Damage += dealt;
            player.MobKills += kills;
            _dirty = true;
        }
    }
}
