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
[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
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
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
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
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.OnBossDamageRpc(sender={sender}, package={package})");
        }

        if (!BossConfig.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"Fight.OnBossDamageRpc: returns (line 91) - inputs (sender={sender}, package={package})");
            }

            return;
        }

        try
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"Fight.OnBossDamageRpc: returns (line 96) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            if (ZNet.instance.GetPeer(sender) == null)
            {
                RelayDiagnostics.Warning("Rejected boss damage report from unknown peer " + sender + ".");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"Fight.OnBossDamageRpc: returns (line 101) - inputs (sender={sender}, package={package})");
                    }

                    return;
                }
            }

            if (package.ReadInt() != RelayProtocol.ProtocolVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"Fight.OnBossDamageRpc: returns (line 105) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            long user = package.ReadLong();
            long id = package.ReadLong();
            string prefab = RelayProtocol.ReadSafeString(package, MaxNameChars);
            int count = package.ReadInt();

            if (count < 0 || count > MaxEntriesPerMessage)
            {
                RelayDiagnostics.Warning("Rejected boss damage report from " + sender + ": bad entry count " + count +
                                         ".");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"Fight.OnBossDamageRpc: returns (line 115) - inputs (sender={sender}, package={package})");
                    }

                    return;
                }
            }

            string key = MakeKey(user, id);
            for (int i = 0; i < count; i++)
            {
                string player = RelayProtocol.ReadSafeString(package, MaxNameChars);
                float damage = package.ReadSingle();
                AddDamage(key, prefab, player, damage);
            }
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

    private static void OnBossDeathRpc(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Fight.OnBossDeathRpc(sender={sender}, package={package})");
        }

        if (!BossConfig.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"Fight.OnBossDeathRpc: returns (line 136) - inputs (sender={sender}, package={package})");
            }

            return;
        }

        try
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"Fight.OnBossDeathRpc: returns (line 141) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            if (ZNet.instance.GetPeer(sender) == null)
            {
                RelayDiagnostics.Warning("Rejected boss death report from unknown peer " + sender + ".");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"Fight.OnBossDeathRpc: returns (line 146) - inputs (sender={sender}, package={package})");
                    }

                    return;
                }
            }

            if (package.ReadInt() != RelayProtocol.ProtocolVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"Fight.OnBossDeathRpc: returns (line 150) - inputs (sender={sender}, package={package})");
                }

                return;
            }

            long user = package.ReadLong();
            long id = package.ReadLong();
            string prefab = RelayProtocol.ReadSafeString(package, MaxNameChars);
            string hoverName = RelayProtocol.ReadSafeString(package, MaxNameChars);

            HandleDeath(MakeKey(user, id), prefab, hoverName);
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

    // ---------------------------------------------------------------- shared logic (RPC path and same-process path)

    /// <summary>
    ///     Adds damage dealt by one player to one boss fight. Ignores anything implausible.
    /// </summary>
    internal static void AddDamage(string key, string prefab, string player, float damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.AddDamage", Number2,
                $"Fight.AddDamage(key={key}, prefab={prefab}, player={player}, damage={damage})");
        }

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(player))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.AddDamage:174", Number2,
                    $"Fight.AddDamage: returns (line 174) - inputs (key={key}, prefab={prefab}, player={player}, " +
                    $"damage={damage})");
            }

            return;
        }

        if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.AddDamage:177", Number2,
                    $"Fight.AddDamage: returns (line 177) - inputs (key={key}, prefab={prefab}, player={player}, " +
                    $"damage={damage})");
            }

            return;
        }

        if (damage > MaxDamagePerEntry)
        {
            damage = MaxDamagePerEntry;
        }

        player = BossCatalog.StripTags(player);
        if (player.Length == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.AddDamage:184", Number2,
                    $"Fight.AddDamage: returns (line 184) - inputs (key={key}, prefab={prefab}, player={player}, " +
                    $"damage={damage})");
            }

            return;
        }

        lock (Sync)
        {
            if (Announced.Contains(key))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Fight.AddDamage:189", Number2,
                        $"Fight.AddDamage: returns (line 189) - inputs (key={key}, prefab={prefab}, player={player}, " +
                        $"damage={damage})");
                }

                return;
            }

            PurgeStaleFightsLocked();

            Fight fight;
            if (!Fights.TryGetValue(key, out fight))
            {
                if (Fights.Count >= MaxFights)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("Fight.AddDamage:197", Number2,
                            $"Fight.AddDamage: returns (line 197) - inputs (key={key}, prefab={prefab}, " +
                            $"player={player}, damage={damage})");
                    }

                    return;
                }

                fight = new Fight();
                Fights[key] = fight;
            }

            fight.Prefab = prefab;
            fight.LastUpdateUtc = DateTime.UtcNow;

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
        }
    }

    // ---------------------------------------------------------------- persistence of the announced bosses
    //
    //   line 1: header then one line per boss, oldest first: <boss key, URL-escaped> <UTC time it was announced>

    private sealed class Fight
    {
        internal readonly Dictionary<string, float> Damage = new(StringComparer.Ordinal);
        internal DateTime LastUpdateUtc;
        internal string Prefab;
    }
}
