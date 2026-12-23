// ReportData.cs - The biggest single hit landed on one kind of mob, and who landed it

using System;
using System.Collections.Generic;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>The biggest single hit landed on one kind of mob, and who landed it.</summary>
internal sealed class ReportMobHit
{
    internal string By = string.Empty;
    internal double Damage;
}

/// <summary>
///     The finishing hit (the hit that killed the player) of a cause of death: its total damage and its damage type.
/// </summary>
internal sealed class ReportDeathHit
{
    internal double Damage;

    /// <summary>
    ///     The damage type that made up most of the hit ("Slash", "Fire"...); empty when it is plain/generic damage.
    /// </summary>
    internal string Type = string.Empty;
}

/// <summary>One player's numbers for the current report period.</summary>
internal sealed class ReportPlayer
{
    /// <summary>
    ///     The biggest finishing hit (the hit that killed this player) per cause of death, by the same name as
    ///     DeathCauses. Every cause is tracked; the window only shows the entries of the causes in the player's top
    ///     five.
    /// </summary>
    internal readonly Dictionary<string, ReportDeathHit> DeathCauseHits = new(StringComparer.OrdinalIgnoreCase);

    internal readonly Dictionary<string, int> DeathCauses = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, int> DeathsByMob = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     The biggest single hit THIS player landed on each kind of mob (health removed), by the same English mob name
    ///     as MobKillsByType. Bosses are not in here (they have their own numbers). Every kind of mob is tracked; the
    ///     window only shows the entries of the mobs in the player's top five.
    /// </summary>
    internal readonly Dictionary<string, double> MobBestHits = new(StringComparer.OrdinalIgnoreCase);

    internal readonly Dictionary<string, int> MobKillsByType = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Bosses whose killing blow this player landed this period. Not stored in the running totals: it is counted
    ///     from the boss kill list when a snapshot is taken (see ReportStats.Snapshot).
    /// </summary>
    internal int BossesKilled;

    internal double Damage;
    internal int Deaths;
    internal double HighestHitDamage;
    internal string HighestHitEnemy = string.Empty;
    internal string HighestHitWeapon = string.Empty;
    internal bool Joined;
    internal int MobKills;
    internal string Name;
}

/// <summary>One boss kill in the current report period.</summary>
internal sealed class ReportBossKill
{
    internal string Boss;

    /// <summary>
    ///     The biggest single hit this boss received (health removed), who landed it and with what weapon. 0 = unknown.
    /// </summary>
    internal double HighestHit;

    internal string HighestHitBy = string.Empty;
    internal string HighestHitWeapon = string.Empty;

    /// <summary>
    ///     Identity of this boss for the numbers below (BossCatalog.InstanceKey). Empty for a kill saved by an older
    ///     build. Not sent to the players' games.
    /// </summary>
    internal string InstanceKey = string.Empty;

    internal string Killer;

    /// <summary>
    ///     How many times THIS boss killed a player before it died. The same player dying to it several times counts
    ///     every time; deaths to another boss of the same kind (another instance) are not included.
    /// </summary>
    internal int PlayerKills;

    internal DateTimeOffset TimeUtc;
}

/// <summary>
///     A frozen copy of the statistics, safe to format without holding any lock.
/// </summary>
internal sealed class ReportSnapshot
{
    private const double LogSeconds = 2d;

    internal readonly List<ReportBossKill> BossKills = new();
    internal readonly Dictionary<string, int> DeathCauses = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, int> DeathsByMob = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<string, int> MobKillsByType = new(StringComparer.OrdinalIgnoreCase);
    internal readonly List<ReportPlayer> Players = new();
    internal DateTimeOffset EndUtc;
    internal DateTimeOffset StartUtc;

    /// <summary>Number of different players that joined during the period.</summary>
    internal int JoinedCount
    {
        get
        {
            int count = 0;
            foreach (ReportPlayer player in Players)
            {
                if (player.Joined)
                {
                    count++;
                }
            }

            return count;
        }
    }

    internal int TotalMobKills
    {
        get
        {
            int total = 0;
            foreach (ReportPlayer player in Players)
            {
                total += player.MobKills;
            }

            return total;
        }
    }

    internal int TotalDeaths
    {
        get
        {
            int total = 0;
            foreach (ReportPlayer player in Players)
            {
                total += player.Deaths;
            }

            return total;
        }
    }

    /// <summary>The player with the most damage dealt, or null if nobody dealt any.</summary>
    internal ReportPlayer TopDamage()
    {
        ReportPlayer top = null;
        foreach (ReportPlayer player in Players)
        {
            if (player.Damage > 0.0 && (top == null || player.Damage > top.Damage))
            {
                top = player;
            }
        }

        {
            ReportPlayer topDamage = top;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshot.TopDamage:148", LogSeconds,
                    $"ReportSnapshot.TopDamage: returns {topDamage} (line 148)");
            }

            return topDamage;
        }
    }
}
