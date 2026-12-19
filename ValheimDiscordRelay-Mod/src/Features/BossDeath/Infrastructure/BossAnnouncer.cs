// BossAnnouncer.cs - Collects per-player boss damage reported by the game client that owns the boss, and ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using BepInEx;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

/// <summary>
///     Collects per-player boss damage reported by the game client that owns the boss, and posts the "{Boss} has
///     fallen!" embed to the [Boss Death] webhook when the death report arrives. Valheim does not keep per-player
///     damage totals, so the boss owner's client reports each player's damage in small batches (BossDamage RPC) and
///     then the death (BossDeath RPC). The server aggregates by boss ZDOID, so the totals survive the boss changing
///     owner during the fight. The bosses already announced are remembered in
///     BepInEx/cache/ValheimDiscordRelay.BossAnnounced.txt, so a death that is reported again after a server restart is
///     not announced a second time.
/// </summary>
internal static partial class BossAnnouncer
{
    private const int MaxFights = 32;
    private const int MaxPlayersPerFight = 64;
    private const int MaxEntriesPerMessage = 64;
    private const int MaxNameChars = 64;
    private const float MaxDamagePerEntry = 100000000f;
    private const int MaxAnnouncedRemembered = 64;

    private const string AnnouncedFileName = "ValheimDiscordRelay.BossAnnounced.txt";
    private const string AnnouncedFileHeader = "ValheimDiscordRelay announced boss keys v1";
    private static readonly TimeSpan StaleFightAge = TimeSpan.FromHours(3);

    /// <summary>A saved key older than this is not loaded again (see RememberedKeys).</summary>
    private static readonly TimeSpan AnnouncedMaxAge = TimeSpan.FromHours(24);

    private static readonly Dictionary<string, Fight> Fights = new(StringComparer.Ordinal);
    private static readonly RememberedKeys Announced = new(MaxAnnouncedRemembered, AnnouncedMaxAge);
    private static readonly object Sync = new();
    private static string _announcedPath;

    internal static string MakeKey(long user, long id)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.MakeKey", Number2, $"Fight.MakeKey(user={user}, id={id})");
        }

        {
            string toString = user.ToString(CultureInfo.InvariantCulture) + ":" +
                              id.ToString(CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.MakeKey:53", Number2, $"Fight.MakeKey: returns {toString} (line 53)");
            }

            return toString;
        }
    }

    /// <summary>
    ///     Loads the bosses announced before the last shutdown. Called once from the plugin Awake(). Never throws.
    /// </summary>
    internal static void Initialize()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.Initialize: _announcedPath={_announcedPath}");
        }

        lock (Sync)
        {
            try
            {
                _announcedPath = Path.Combine(Paths.CachePath, AnnouncedFileName);
                LoadAnnouncedLocked();
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"BossAnnouncer.69: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Warning("[Boss] Could not read the list of announced bosses: " + ex.Message);
            }
        }
    }

    internal static void Register(ZRoutedRpc rpc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.Register", Number2, $"Fight.Register(rpc={rpc})");
        }

        rpc.Register<ZPackage>(RelayProtocol.BossDamageRpcName, OnBossDamageRpc);
        rpc.Register<ZPackage>(RelayProtocol.BossDeathRpcName, OnBossDeathRpc);
        RelayDiagnostics.Info("Registered RPC " + RelayProtocol.BossDamageRpcName);
        RelayDiagnostics.Info("Registered RPC " + RelayProtocol.BossDeathRpcName);
    }

    // ---------------------------------------------------------------- RPC entry points

    private static void OnBossDamageRpc(long sender, ZPackage package)
    {
        bool bossOn = BossConfig.On;

        if (bossOn)
        {
            try
            {
                HandleBossDamage(sender, package);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"BossAnnouncer.127: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Failed to process boss damage report.", ex);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.OnBossDamageRpc: sender={sender}, bossOn={bossOn}");
        }
    }

    private static void HandleBossDamage(long sender, ZPackage package)
    {
        int count = 0;

        if (KnownServerPeer(sender, "boss damage report") && package.ReadInt() == RelayProtocol.ProtocolVersion)
        {
            long user = package.ReadLong();
            long id = package.ReadLong();
            string prefab = RelayProtocol.ReadSafeString(package, MaxNameChars);
            count = package.ReadInt();

            if (count < 0 || count > MaxEntriesPerMessage)
            {
                RelayDiagnostics.Warning("Rejected boss damage report from " + sender + ": bad entry count " + count +
                                         ".");
            }
            else
            {
                ReadDamageEntries(package, MakeKey(user, id), prefab, count);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.HandleBossDamage: sender={sender}, count={count}");
        }
    }

    private static void ReadDamageEntries(ZPackage package, string key, string prefab, int count)
    {
        for (int i = 0; i < count; i++)
        {
            string player = RelayProtocol.ReadSafeString(package, MaxNameChars);
            float damage = package.ReadSingle();
            AddDamage(key, prefab, player, damage);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.ReadDamageEntries: key={key}, prefab={prefab}, count={count}");
        }
    }

    /// <summary>True when this game is the server and the sender is a connected peer.</summary>
    private static bool KnownServerPeer(long sender, string what)
    {
        bool known = false;

        if (ZNet.instance != null && ZNet.instance.IsServer())
        {
            known = ZNet.instance.GetPeer(sender) != null;

            if (!known)
            {
                RelayDiagnostics.Warning("Rejected " + what + " from unknown peer " + sender + ".");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.KnownServerPeer: returns {known} (line 101) - sender={sender}, what={what}");
        }

        return known;
    }

    private static void OnBossDeathRpc(long sender, ZPackage package)
    {
        bool bossOn = BossConfig.On;

        if (bossOn)
        {
            try
            {
                HandleBossDeath(sender, package);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"BossAnnouncer.161: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Failed to process boss death report.", ex);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.OnBossDeathRpc: sender={sender}, bossOn={bossOn}");
        }
    }

    private static void HandleBossDeath(long sender, ZPackage package)
    {
        bool handled = KnownServerPeer(sender, "boss death report") &&
                       package.ReadInt() == RelayProtocol.ProtocolVersion;

        if (handled)
        {
            long user = package.ReadLong();
            long id = package.ReadLong();
            string prefab = RelayProtocol.ReadSafeString(package, MaxNameChars);
            string hoverName = RelayProtocol.ReadSafeString(package, MaxNameChars);

            HandleDeath(MakeKey(user, id), prefab, hoverName);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.HandleBossDeath: sender={sender}, handled={handled}");
        }
    }

    // ---------------------------------------------------------------- shared logic (RPC path and same-process path)

    /// <summary>
    ///     Adds damage dealt by one player to one boss fight. Ignores anything implausible.
    /// </summary>
    internal static void AddDamage(string key, string prefab, string player, float damage)
    {
        bool recorded = false;

        if (IsUsableDamageReport(key, player, damage))
        {
            string name = BossCatalog.StripTags(player);

            if (name.Length > 0)
            {
                recorded = RecordDamage(key, prefab, name, Math.Min(damage, MaxDamagePerEntry));
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.AddDamage", Number2,
                $"Fight.AddDamage: recorded={recorded} (line 174) - key={key}, prefab={prefab}, player={player}, " +
                $"damage={damage}");
        }
    }

    private static bool IsUsableDamageReport(string key, string player, float damage)
    {
        bool named = !string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(player);
        bool plausible = !float.IsNaN(damage) && !float.IsInfinity(damage) && damage > 0f;
        bool usable = named && plausible;

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.IsUsableDamageReport", Number2,
                $"Fight.IsUsableDamageReport: returns {usable} (line 177) - key={key}, player={player}, " +
                $"damage={damage}");
        }

        return usable;
    }

    /// <summary>Adds the damage to the fight of this boss; false when announced already or no fight fits.</summary>
    private static bool RecordDamage(string key, string prefab, string player, float damage)
    {
        bool recorded = false;

        lock (Sync)
        {
            if (!Announced.Contains(key))
            {
                PurgeStaleFightsLocked();

                Fight fight = FightFor(key);

                if (fight != null)
                {
                    AddToFight(fight, prefab, player, damage);
                    recorded = true;
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.RecordDamage", Number2,
                $"Fight.RecordDamage: returns {recorded} (line 189) - key={key}, player={player}, damage={damage}");
        }

        return recorded;
    }

    /// <summary>The fight of this boss, a new one when there is room for it, else null. Call under the lock.</summary>
    private static Fight FightFor(string key)
    {
        Fight fight;
        if (!Fights.TryGetValue(key, out fight))
        {
            fight = Fights.Count >= MaxFights ? null : new Fight();

            if (fight != null)
            {
                Fights[key] = fight;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.FightFor", Number2, $"Fight.FightFor: returns {fight} (line 197) - key={key}");
        }

        return fight;
    }

    private static void AddToFight(Fight fight, string prefab, string player, float damage)
    {
        fight.Prefab = prefab;
        fight.LastUpdateUtc = WallClock.UtcNow;

        float existing;
        if (fight.Damage.TryGetValue(player, out existing))
        {
            fight.Damage[player] = Math.Min(MaxDamagePerEntry * Number10, existing + damage);
        }
        else if (fight.Damage.Count < MaxPlayersPerFight)
        {
            fight.Damage[player] = damage;
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.AddToFight", Number2,
                $"Fight.AddToFight: player={player}, damage={damage}, players={fight.Damage.Count}");
        }
    }

    // ---------------------------------------------------------------- persistence of the announced bosses
    //
    //   line 1: header then one line per boss, oldest first: <boss key, URL-escaped> <UTC time it was announced>

    private sealed class Fight
    {
        internal readonly Dictionary<string, float> Damage = new(StringComparer.Ordinal);
        internal DateTimeOffset LastUpdateUtc;
        internal string Prefab;
    }
}
