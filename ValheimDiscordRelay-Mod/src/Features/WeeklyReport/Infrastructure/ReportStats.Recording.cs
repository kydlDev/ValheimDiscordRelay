// ReportStats.Recording.cs - Report Stats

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
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportStats
{
    // ---------------------------------------------------------------- recording

    internal static void RecordJoin(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.RecordJoin", Number2, $"ReportStats.RecordJoin(name={name})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordJoin:19", Number2,
                    $"ReportStats.RecordJoin: returns (line 19) - inputs (name={name})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordJoin:23", Number2,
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
                    ModLog.Every("ReportStats.RecordJoin:29", Number2,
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
            ModLog.Every("ReportStats.RecordDeath", Number2, $"ReportStats.RecordDeath(name={name})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeath:40", Number2,
                    $"ReportStats.RecordDeath: returns (line 40) - inputs (name={name})");
            }

            return;
        }

        string clean = NormalizeName(name);
        if (clean == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeath:44", Number2,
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
                    ModLog.Every("ReportStats.RecordDeath:50", Number2,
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
            ModLog.Every("ReportStats.RecordDeathCause", Number2,
                $"ReportStats.RecordDeathCause(playerName={playerName}, cause={cause}, killerPrefab={killerPrefab})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathCause:66", Number2,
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
                ModLog.Every("ReportStats.RecordDeathCause:69", Number2,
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
                    ModLog.Every("ReportStats.RecordDeathCause:73", Number2,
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
            ModLog.Every("ReportStats.RecordDeathHit", Number2,
                $"ReportStats.RecordDeathHit(playerName={playerName}, cause={cause}, killerPrefab={killerPrefab}, " +
                $"damage={damage}, damageType={damageType})");
        }

        if (!Collecting() || double.IsNaN(damage) || double.IsInfinity(damage) || damage <= 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordDeathHit:92", Number2,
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
                ModLog.Every("ReportStats.RecordDeathHit:94", Number2,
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
                    ModLog.Every("ReportStats.RecordDeathHit:102", Number2,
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
                        ModLog.Every("ReportStats.RecordDeathHit:107", Number2,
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
                        ModLog.Every("ReportStats.RecordDeathHit:113", Number2,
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
            ModLog.Every("ReportStats.RecordMobDeath", Number2,
                $"ReportStats.RecordMobDeath(playerName={playerName}, mobPrefab={mobPrefab}, mobName={mobName})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordMobDeath:130", Number2,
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
                ModLog.Every("ReportStats.RecordMobDeath:132", Number2,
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
                ModLog.Every("ReportStats.RecordMobDeath:134", Number2,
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
                    ModLog.Every("ReportStats.RecordMobDeath:139", Number2,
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
            ModLog.Every("ReportStats.RecordActivity", Number2,
                $"ReportStats.RecordActivity(name={name}, damage={damage}, mobKills={mobKills})");
        }

        if (!Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.RecordActivity:152", Number2,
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
                ModLog.Every("ReportStats.RecordActivity:156", Number2,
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
                ModLog.Every("ReportStats.RecordActivity:165", Number2,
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
                    ModLog.Every("ReportStats.RecordActivity:171", Number2,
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
