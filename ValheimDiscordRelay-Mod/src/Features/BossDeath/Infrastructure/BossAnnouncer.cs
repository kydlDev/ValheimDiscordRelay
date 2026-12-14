using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.Chat.Infrastructure;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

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
internal static class BossAnnouncer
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
            ModLog.Every("Fight.MakeKey", 2d, $"Fight.MakeKey(user={user}, id={id})");
        }

        {
            string toString = user.ToString(CultureInfo.InvariantCulture) + ":" +
                              id.ToString(CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.MakeKey:53", 2d, $"Fight.MakeKey: returns {toString} (line 53)");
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
            ModLog.Every("Fight.Register", 2d, $"Fight.Register(rpc={rpc})");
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
            ModLog.Every("Fight.AddDamage", 2d,
                $"Fight.AddDamage(key={key}, prefab={prefab}, player={player}, damage={damage})");
        }

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(player))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.AddDamage:174", 2d,
                    $"Fight.AddDamage: returns (line 174) - inputs (key={key}, prefab={prefab}, player={player}, " +
                    $"damage={damage})");
            }

            return;
        }

        if (float.IsNaN(damage) || float.IsInfinity(damage) || damage <= 0f)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.AddDamage:177", 2d,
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
                ModLog.Every("Fight.AddDamage:184", 2d,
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
                    ModLog.Every("Fight.AddDamage:189", 2d,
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
                        ModLog.Every("Fight.AddDamage:197", 2d,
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
                fight.Damage[player] = Math.Min(MaxDamagePerEntry * 10f, existing + damage);
            }
            else if (fight.Damage.Count < MaxPlayersPerFight)
            {
                fight.Damage[player] = damage;
            }
        }
    }

    /// <summary>
    ///     Builds and queues the death embed for a boss, using the damage collected so far.
    /// </summary>
    /// <param name="key">Boss identity from MakeKey.</param>
    /// <param name="prefab">Boss prefab name.</param>
    /// <param name="hoverName">The game's display name, used only when the boss is not in the catalog.</param>
    internal static void HandleDeath(string key, string prefab, string hoverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.HandleDeath", 2d,
                $"Fight.HandleDeath(key={key}, prefab={prefab}, hoverName={hoverName})");
        }

        if (!BossConfig.On || string.IsNullOrWhiteSpace(key))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.HandleDeath:228", 2d,
                    $"Fight.HandleDeath: returns (line 228) - inputs (key={key}, prefab={prefab}, " +
                    $"hoverName={hoverName})");
            }

            return;
        }

        // A non-final phase of a multi-phase boss (Kall Fimbulbringer) is not a kill. Its damage stays in Fights and is
        // merged into the announcement of the final phase. Also guards against clients that still report it.
        if (BossCatalog.IsIntermediatePhase(prefab))
        {
            RelayDiagnostics.Info("Boss phase ended (prefab '" + prefab +
                                  "'); waiting for the final phase before announcing.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Fight.HandleDeath:235", 2d,
                        $"Fight.HandleDeath: returns (line 235) - inputs (key={key}, prefab={prefab}, " +
                        $"hoverName={hoverName})");
                }

                return;
            }
        }

        var merged = new Dictionary<string, float>(StringComparer.Ordinal);

        lock (Sync)
        {
            if (!Announced.Add(key))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Fight.HandleDeath:243", 2d,
                        $"Fight.HandleDeath: returns (line 243) - inputs (key={key}, prefab={prefab}, " +
                        $"hoverName={hoverName})");
                }

                return;
            }

            // Written at once: a boss death is rare, and a crash right after must not forget it.
            SaveAnnouncedLocked();

            Fight fight;
            if (Fights.TryGetValue(key, out fight))
            {
                MergeDamage(merged, fight.Damage);
                Fights.Remove(key);
            }

            // Pull in the damage dealt in the earlier phases of the same boss (each phase is a separate object).
            List<string> sameBoss = null;
            foreach (KeyValuePair<string, Fight> other in Fights)
            {
                if (BossCatalog.IsSamePhaseFamily(other.Value.Prefab, prefab))
                {
                    if (sameBoss == null)
                    {
                        sameBoss = new List<string>();
                    }

                    sameBoss.Add(other.Key);
                }
            }

            if (sameBoss != null)
            {
                foreach (string otherKey in sameBoss)
                {
                    MergeDamage(merged, Fights[otherKey].Damage);
                    Fights.Remove(otherKey);
                }
            }
        }

        var players = new List<KeyValuePair<string, float>>(merged);

        string url = BossConfig.WebhookUrl.Value == null ? string.Empty : BossConfig.WebhookUrl.Value.Trim();
        if (url.Length == 0)
        {
            RelayDiagnostics.Warning("Boss death detected ('" + prefab +
                                     "'), but [Boss Death] Server - Webhook URL is empty on the server; nothing was " +
                                     "sent.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Fight.HandleDeath:283", 2d,
                        $"Fight.HandleDeath: returns (line 283) - inputs (key={key}, prefab={prefab}, " +
                        $"hoverName={hoverName})");
                }

                return;
            }
        }

        BossInfo info;
        bool known = BossCatalog.TryGet(prefab, out info);

        string bossName;
        if (known)
        {
            bossName = info.DisplayName;
        }
        else
        {
            string fallback = BossCatalog.StripTags(hoverName);
            if (fallback.Length == 0)
            {
                fallback = BossCatalog.CleanPrefabName(prefab);
            }

            if (fallback.Length == 0)
            {
                fallback = "Boss";
            }

            bossName = BossCatalog.CapitalizeFirst(fallback);

            RelayDiagnostics.Warning("Boss death for prefab '" + prefab +
                                     "' is not in the boss catalog; sending the announcement without images.");
        }

        string description = BuildDescription(bossName, players);
        string username =
            RelayUsernames.LimitUsername(RelayUsernames.SanitizeUsername(BossConfig.WebhookUsername.Value));

        string json = DiscordFormatting.BuildEmbedWebhookJson(
            username,
            known ? info.AvatarUrl : null,
            bossName + " has fallen!",
            description,
            known ? info.AvatarUrl : null,
            known ? BossCatalog.CenteredPhotoUrl(info.PhotoUrl) : null);

        RelayDiagnostics.Info("Boss death: prefab='" + prefab + "', name='" + bossName + "', damage dealers=" +
                              players.Count + ".");

        ServerRelay.EnqueueJson(url, json, "boss death (" + bossName + ")");
    }

    private static void MergeDamage(Dictionary<string, float> target, Dictionary<string, float> source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.MergeDamage", 2d, $"Fight.MergeDamage(target={target}, source={source})");
        }

        foreach (KeyValuePair<string, float> entry in source)
        {
            float existing;
            target.TryGetValue(entry.Key, out existing);
            target[entry.Key] = Math.Min(MaxDamagePerEntry * 10f, existing + entry.Value);
        }
    }

    /// <summary>
    ///     Party (2+ players dealt damage): a random party quote naming the top damage dealer. Solo (1 player): a
    ///     random solo quote with that player's damage. No recorded damage: plain fallback. The quotes themselves live
    ///     in BossQuotes.cs.
    /// </summary>
    private static string BuildDescription(string bossName, List<KeyValuePair<string, float>> players)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.BuildDescription", 2d,
                $"Fight.BuildDescription(bossName={bossName}, players={players})");
        }

        string boss = BossCatalog.EscapeDiscordMarkdown(BossCatalog.CapitalizeFirst(bossName));

        if (players.Count >= 2)
        {
            KeyValuePair<string, float> top = players[0];
            for (int i = 1; i < players.Count; i++)
            {
                if (players[i].Value > top.Value)
                {
                    top = players[i];
                }
            }

            string name = BossCatalog.EscapeDiscordMarkdown(BossCatalog.CapitalizeFirst(top.Key));
            {
                string pickParty = BossQuotes.PickParty(boss, name, FormatDamage(top.Value));
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Fight.BuildDescription:354", 2d,
                        $"Fight.BuildDescription: returns {pickParty} (line 354)");
                }

                return pickParty;
            }
        }

        if (players.Count == 1)
        {
            string name = BossCatalog.EscapeDiscordMarkdown(BossCatalog.CapitalizeFirst(players[0].Key));
            {
                string pickSolo = BossQuotes.PickSolo(boss, name, FormatDamage(players[0].Value));
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Fight.BuildDescription:360", 2d,
                        $"Fight.BuildDescription: returns {pickSolo} (line 360)");
                }

                return pickSolo;
            }
        }

        {
            string buildDescription = boss + " has been defeated.";
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.BuildDescription:363", 2d,
                    $"Fight.BuildDescription: returns {buildDescription} (line 363)");
            }

            return buildDescription;
        }
    }

    private static string FormatDamage(float damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.FormatDamage", 2d, $"Fight.FormatDamage(damage={damage})");
        }

        {
            string round = Math.Round(damage).ToString("N0", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.FormatDamage:369", 2d, $"Fight.FormatDamage: returns {round} (line 369)");
            }

            return round;
        }
    }

    // ---------------------------------------------------------------- persistence of the announced bosses
    //
    //   line 1: header then one line per boss, oldest first: <boss key, URL-escaped> <UTC time it was announced>

    /// <summary>Caller must hold Sync.</summary>
    private static void LoadAnnouncedLocked()
    {
        if (string.IsNullOrEmpty(_announcedPath) || !File.Exists(_announcedPath))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"Fight.LoadAnnouncedLocked: returns (line 382) - when string.IsNullOrEmpty(_announcedPath) || " +
                    $"!File.Exists(_announcedPath): _announcedPath={_announcedPath}");
            }

            return;
        }

        string[] lines = File.ReadAllLines(_announcedPath, Encoding.UTF8);
        if (lines.Length == 0 || !string.Equals(lines[0].Trim(), AnnouncedFileHeader, StringComparison.Ordinal))
        {
            RelayDiagnostics.Warning("[Boss] '" + _announcedPath + "' is not a list of announced bosses; ignoring it.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"Fight.LoadAnnouncedLocked: returns (line 388) - when lines.Length == 0 || " +
                        $"!string.Equals(lines[0].Trim(), AnnouncedFileHeader, String: " +
                        $"lines.Length={lines.Length}, lines={lines}, " +
                        $"AnnouncedFileHeader={AnnouncedFileHeader}, " +
                        $"StringComparison.Ordinal={StringComparison.Ordinal}");
                }

                return;
            }
        }

        Announced.Clear();

        int loaded = 0;
        for (int i = 1; i < lines.Length; i++)
        {
            string[] parts = lines[i].Split('\t');
            if (parts.Length >= 2 && Announced.TryLoad(Uri.UnescapeDataString(parts[0]), parts[1]))
            {
                loaded++;
            }
        }

        RelayDiagnostics.Debug("[Boss] Remembered " + loaded + " boss death(s) announced before the last shutdown.");
    }

    /// <summary>Caller must hold Sync. Never throws.</summary>
    private static void SaveAnnouncedLocked()
    {
        if (string.IsNullOrEmpty(_announcedPath))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.SaveAnnouncedLocked:409", 2d,
                    $"Fight.SaveAnnouncedLocked: returns (line 409) - when string.IsNullOrEmpty(_announcedPath): " +
                    $"_announcedPath={_announcedPath}");
            }

            return;
        }

        try
        {
            var sb = new StringBuilder(256);
            sb.Append(AnnouncedFileHeader).Append('\n');

            foreach (KeyValuePair<string, DateTime> entry in Announced.Entries)
            {
                sb.Append(Uri.EscapeDataString(entry.Key)).Append('\t')
                    .Append(RememberedKeys.FormatTime(entry.Value)).Append('\n');
            }

            Directory.CreateDirectory(Paths.CachePath);

            string temp = _announcedPath + ".tmp";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            File.Copy(temp, _announcedPath, true);
            File.Delete(temp);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossAnnouncer.430: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("[Boss] Could not save the list of announced bosses: " + ex.Message);
        }
    }

    private static void PurgeStaleFightsLocked()
    {
        if (Fights.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.PurgeStaleFightsLocked:439", 2d,
                    $"Fight.PurgeStaleFightsLocked: returns (line 439) - when Fights.Count == 0: " +
                    $"Fights.Count={Fights.Count}");
            }

            return;
        }

        DateTime cutoff = DateTime.UtcNow - StaleFightAge;
        List<string> stale = null;

        foreach (KeyValuePair<string, Fight> pair in Fights)
        {
            if (pair.Value.LastUpdateUtc < cutoff)
            {
                if (stale == null)
                {
                    stale = new List<string>();
                }

                stale.Add(pair.Key);
            }
        }

        if (stale == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.PurgeStaleFightsLocked:455", 2d,
                    $"Fight.PurgeStaleFightsLocked: returns (line 455) - when stale == null: stale={stale}");
            }

            return;
        }

        foreach (string key in stale)
        {
            Fights.Remove(key);
        }
    }

    private sealed class Fight
    {
        public readonly Dictionary<string, float> Damage = new(StringComparer.Ordinal);
        public DateTime LastUpdateUtc;
        public string Prefab;
    }
}
