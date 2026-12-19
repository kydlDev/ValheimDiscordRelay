// ReportStats.PersistenceLines.cs - readers for the data lines of the report file (class split: no class over 500
// lines)

using System;
using System.Collections.Generic;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportStats
{
    private static void LoadMobKill(string[] parts, LoadState state)
    {
        ReportPlayer player;
        string label;
        int count;
        bool usable = TryCount(parts, out player, out label, out count);
        if (usable)
        {
            // Two old names can become the same English name, so the counts are added, not replaced.
            AddCount(player.MobKillsByType, label, count);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadMobKill: usable={usable} label={label} count={count}");
        }
    }

    private static void LoadMobDeath(string[] parts, LoadState state)
    {
        ReportPlayer player;
        string label;
        int count;
        bool usable = TryCount(parts, out player, out label, out count);
        if (usable)
        {
            AddCount(player.DeathsByMob, label, count);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadMobDeath: usable={usable} label={label} count={count}");
        }
    }

    private static void LoadDeathCause(string[] parts, LoadState state)
    {
        ReportPlayer player;
        string label;
        int count;
        bool usable = TryCount(parts, out player, out label, out count);
        if (usable)
        {
            AddCount(player.DeathCauses, label, count);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadDeathCause: usable={usable} label={label} count={count}");
        }
    }

    private static void LoadMobHit(string[] parts, LoadState state)
    {
        string name = NormalizeName(Unescape(parts[1]));
        double hitDamage = ParseDouble(parts[Number3]);
        ReportPlayer player = null;
        string label = null;
        if (name != null && ValidHit(hitDamage))
        {
            player = GetOrAddLocked(name);
            label = CreatureLabel(Unescape(parts[Number2Int]), null, null);
        }

        if (player != null && label != null)
        {
            KeepBestMobHit(player, label, Math.Min(hitDamage, MaxDamagePerEntry));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadMobHit: name={name} damage={hitDamage} label={label}");
        }
    }

    /// <summary>Two saved names can become the same English name: the higher hit wins.</summary>
    private static void KeepBestMobHit(ReportPlayer player, string label, double hitDamage)
    {
        double known;
        bool better = !player.MobBestHits.TryGetValue(label, out known) || hitDamage > known;
        if (better)
        {
            player.MobBestHits[label] = hitDamage;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.KeepBestMobHit: label={label} damage={hitDamage} better={better}");
        }
    }

    private static void LoadDeathHit(string[] parts, LoadState state)
    {
        string name = NormalizeName(Unescape(parts[1]));
        double hitDamage = ParseDouble(parts[Number3]);
        ReportPlayer player = null;
        string label = null;
        if (name != null && ValidHit(hitDamage))
        {
            player = GetOrAddLocked(name);
            label = CreatureLabel(Unescape(parts[Number2Int]), null, null);
        }

        if (player != null && label != null)
        {
            KeepBestDeathHit(player, label, Math.Min(hitDamage, MaxDamagePerEntry), DamageTypeOf(parts[Number4]));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadDeathHit: name={name} damage={hitDamage} label={label}");
        }
    }

    private static string DamageTypeOf(string escaped)
    {
        string type = NormalizeName(Unescape(escaped)) ?? string.Empty;
        string cut = type.Length > MaxDamageTypeChars ? type.Substring(0, MaxDamageTypeChars) : type;
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.DamageTypeOf: returns {cut}");
        }

        return cut;
    }

    /// <summary>Two saved names can become the same English name: the higher hit wins.</summary>
    private static void KeepBestDeathHit(ReportPlayer player, string label, double hitDamage, string type)
    {
        ReportDeathHit known;
        if (!player.DeathCauseHits.TryGetValue(label, out known))
        {
            player.DeathCauseHits[label] = new ReportDeathHit { Damage = hitDamage, Type = type };
        }
        else if (hitDamage > known.Damage)
        {
            known.Damage = hitDamage;
            known.Type = type;
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.KeepBestDeathHit: label={label} damage={hitDamage} type={type}");
        }
    }

    private static void LoadBoss(string[] parts, LoadState state)
    {
        bool room = BossKills.Count < MaxBossKills;
        if (room)
        {
            DateTimeOffset when;
            if (!TryParseUtc(parts[Number3], out when))
            {
                when = WallClock.UtcNow;
            }

            var kill = new ReportBossKill
            {
                Boss = Unescape(parts[1]),
                Killer = Unescape(parts[Number2Int]),
                TimeUtc = when
            };

            // Fields 4-8 exist in files written by this build and later; a file from an earlier build has only
            // the first four and loads with the per-boss numbers unknown (0 / empty).
            if (parts.Length >= 9)
            {
                FillBossKill(kill, parts);
            }

            BossKills.Add(kill);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadBoss: room={room} kills={BossKills.Count}");
        }
    }

    private static void FillBossKill(ReportBossKill kill, string[] parts)
    {
        kill.InstanceKey = Unescape(parts[Number4]);
        kill.PlayerKills = ClampKills(ParseInt(parts[Number5]));
        kill.HighestHit = ClampHit(ParseDouble(parts[Number6]));
        kill.HighestHitBy = Unescape(parts[Number7]);
        kill.HighestHitWeapon = Unescape(parts[Number8]);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.FillBossKill: key={kill.InstanceKey} kills={kill.PlayerKills}");
        }
    }

    private static void LoadBossFight(string[] parts, LoadState state)
    {
        string instanceKey = Unescape(parts[1]);
        bool usable = BossFights.Count < MaxBossFights && instanceKey.Length > 0 &&
                      instanceKey.Length <= ReportProtocol.MaxNameChars;
        if (usable)
        {
            BossFights[instanceKey] = NewBossFight(parts);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadBossFight: key={instanceKey} usable={usable}");
        }
    }

    private static BossFight NewBossFight(string[] parts)
    {
        DateTimeOffset updated;
        if (!TryParseUtc(parts[Number6], out updated))
        {
            updated = WallClock.UtcNow;
        }

        var fight = new BossFight
        {
            PlayerKills = ClampKills(ParseInt(parts[Number2Int])),
            HighestHit = ClampHit(ParseDouble(parts[Number3])),
            HighestHitBy = Unescape(parts[Number4]),
            HighestHitWeapon = Unescape(parts[Number5]),
            LastUpdateUtc = updated
        };
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.NewBossFight: returns kills={fight.PlayerKills} hit={fight.HighestHit}");
        }

        return fight;
    }

    private static void LoadBossKey(string[] parts, LoadState state)
    {
        // Entries too old, unreadable or repeated are skipped by the helper.
        SeenBossKeys.TryLoad(Unescape(parts[1]), parts[Number2Int]);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadBossKey: key={parts[1]}");
        }
    }
}
