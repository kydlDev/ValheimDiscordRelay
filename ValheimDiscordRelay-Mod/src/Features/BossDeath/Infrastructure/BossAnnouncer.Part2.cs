// BossAnnouncer.Part2.cs - more members of BossAnnouncer (class split: no class over 500 lines)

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

internal static partial class BossAnnouncer
{
    private const double LogSeconds = 2d;
    private const float TotalPerEntry = 10f;

    /// <summary>
    ///     Builds and queues the death embed for a boss, using the damage collected so far.
    /// </summary>
    /// <param name="key">Boss identity from MakeKey.</param>
    /// <param name="prefab">Boss prefab name.</param>
    /// <param name="hoverName">The game's display name, used only when the boss is not in the catalog.</param>
    internal static void HandleDeath(string key, string prefab, string hoverName)
    {
        bool wanted = BossConfig.On && !string.IsNullOrWhiteSpace(key);

        // A non-final phase of a multi-phase boss (Kall Fimbulbringer) is not a kill. Its damage stays in Fights and is
        // merged into the announcement of the final phase. Also guards against clients that still report it.
        bool phase = wanted && BossCatalog.IsIntermediatePhase(prefab);
        if (phase)
        {
            RelayDiagnostics.Info("Boss phase ended (prefab '" + prefab +
                                  "'); waiting for the final phase before announcing.");
        }

        List<KeyValuePair<string, float>> players = wanted && !phase ? TakeDamageOf(key, prefab) : null;
        if (players != null)
        {
            Announce(prefab, hoverName, players.ToArray());
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.HandleDeath", LogSeconds,
                $"Fight.HandleDeath: key={key}, prefab={prefab}: wanted={wanted}, phase={phase}, " +
                $"first={players != null}");
        }
    }

    /// <summary>
    ///     The damage of the fight and of the earlier phases of the same boss (each phase is a separate object); both
    ///     are forgotten. Expected outcome: null when this death was announced before.
    /// </summary>
    private static List<KeyValuePair<string, float>> TakeDamageOf(string key, string prefab)
    {
        List<KeyValuePair<string, float>> players = null;
        lock (Sync)
        {
            if (Announced.Add(key))
            {
                // Written at once: a boss death is rare, and a crash right after must not forget it.
                SaveAnnouncedLocked();
                var merged = new Dictionary<string, float>(StringComparer.Ordinal);
                TakeFightLocked(key, merged);
                var sameBoss = new List<string>();
                foreach (KeyValuePair<string, Fight> other in Fights)
                {
                    if (BossCatalog.IsSamePhaseFamily(other.Value.Prefab, prefab))
                    {
                        sameBoss.Add(other.Key);
                    }
                }

                sameBoss.ForEach(otherKey => TakeFightLocked(otherKey, merged));
                players = new List<KeyValuePair<string, float>>(merged);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.TakeDamageOf", LogSeconds,
                $"Fight.TakeDamageOf: key={key}: returns {players?.Count ?? -1} player(s)");
        }

        return players;
    }

    private static void TakeFightLocked(string key, Dictionary<string, float> merged)
    {
        Fight fight;
        bool known = Fights.TryGetValue(key, out fight);
        if (known)
        {
            MergeDamage(merged, fight.Damage);
            Fights.Remove(key);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.TakeFightLocked", LogSeconds, $"Fight.TakeFightLocked: key={key}: known={known}");
        }
    }

    private static void Announce(string prefab, string hoverName, KeyValuePair<string, float>[] players)
    {
        string url = BossConfig.WebhookUrl.Value == null ? string.Empty : BossConfig.WebhookUrl.Value.Trim();
        if (url.Length == 0)
        {
            RelayDiagnostics.Warning("Boss death detected ('" + prefab +
                                     "'), but [Boss Death] Server - Webhook URL is empty on the server; nothing was " +
                                     "sent.");
        }
        else
        {
            BossInfo info;
            bool known = BossCatalog.TryGet(prefab, out info);
            string bossName = known ? info.DisplayName : NameOfUnknown(prefab, hoverName);
            string avatar = known ? info.AvatarUrl : null;
            string username =
                RelayUsernames.LimitUsername(RelayUsernames.SanitizeUsername(BossConfig.WebhookUsername.Value));
            string json = DiscordFormatting.BuildEmbedWebhookJson(username, avatar, bossName + " has fallen!",
                BuildDescription(bossName, players), avatar,
                known ? BossCatalog.CenteredPhoto(info.PhotoUrl) : null);
            RelayDiagnostics.Info("Boss death: prefab='" + prefab + "', name='" + bossName + "', damage dealers=" +
                                  players.Length + ".");
            ServerRelay.EnqueueJson(url, json, "boss death (" + bossName + ")");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.Announce", LogSeconds,
                $"Fight.Announce: prefab={prefab}, {players.Length} player(s), webhook set={url.Length > 0}");
        }
    }

    /// <summary>
    ///     A boss that is not in the catalog: the name the game shows, else its prefab name, else "Boss".
    /// </summary>
    private static string NameOfUnknown(string prefab, string hoverName)
    {
        string fallback = BossCatalog.StripTags(hoverName);
        if (fallback.Length == 0)
        {
            fallback = BossCatalog.CleanPrefabName(prefab);
        }

        string bossName = BossCatalog.CapitalizeFirst(fallback.Length == 0 ? "Boss" : fallback);
        RelayDiagnostics.Warning("Boss death for prefab '" + prefab +
                                 "' is not in the boss catalog; sending the announcement without images.");
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.NameOfUnknown", LogSeconds,
                $"Fight.NameOfUnknown: prefab={prefab}: returns {bossName}");
        }

        return bossName;
    }

    private static void MergeDamage(Dictionary<string, float> target, Dictionary<string, float> source)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.MergeDamage", LogSeconds, $"Fight.MergeDamage(target={target}, source={source})");
        }

        foreach (KeyValuePair<string, float> entry in source)
        {
            float existing;
            target.TryGetValue(entry.Key, out existing);
            target[entry.Key] = Math.Min(MaxDamagePerEntry * TotalPerEntry, existing + entry.Value);
        }
    }

    /// <summary>
    ///     Party (2+ players dealt damage): a random party quote naming the top damage dealer. Solo (1 player): a
    ///     random solo quote with that player's damage. No recorded damage: plain fallback. The quotes themselves live
    ///     in BossQuotes.cs.
    /// </summary>
    private static string BuildDescription(string bossName, KeyValuePair<string, float>[] players)
    {
        string boss = BossCatalog.EscapeDiscordMarkdown(BossCatalog.CapitalizeFirst(bossName));
        string description = boss + " has been defeated.";
        if (players.Length > 0)
        {
            KeyValuePair<string, float> top = players[0];
            foreach (KeyValuePair<string, float> player in players)
            {
                top = player.Value > top.Value ? player : top;
            }

            string name = BossCatalog.EscapeDiscordMarkdown(BossCatalog.CapitalizeFirst(top.Key));
            description = players.Length > 1
                ? BossQuotes.PickParty(boss, name, FormatDamage(top.Value))
                : BossQuotes.PickSolo(boss, name, FormatDamage(top.Value));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.BuildDescription", LogSeconds,
                $"Fight.BuildDescription: boss={bossName}, {players.Length} player(s): returns {description}");
        }

        return description;
    }

    private static string FormatDamage(float damage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Fight.FormatDamage", LogSeconds, $"Fight.FormatDamage(damage={damage})");
        }

        {
            string round = Math.Round(damage).ToString("N0", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("Fight.FormatDamage:369", LogSeconds, $"Fight.FormatDamage: returns {round} (line 369)");
            }

            return round;
        }
    }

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
                        $"!string.Equals(lines[0].Trim(), AnnouncedFileHeader, String: lines.Length={lines.Length}, " +
                        $"lines={lines}, AnnouncedFileHeader={AnnouncedFileHeader}, " +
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
                ModLog.Every("Fight.SaveAnnouncedLocked:409", LogSeconds,
                    $"Fight.SaveAnnouncedLocked: returns (line 409) - when string.IsNullOrEmpty(_announcedPath): " +
                    $"_announcedPath={_announcedPath}");
            }

            return;
        }

        try
        {
            var sb = new StringBuilder(256);
            sb.Append(AnnouncedFileHeader).Append('\n');

            foreach (KeyValuePair<string, DateTimeOffset> entry in Announced.Entries)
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
                ModLog.Every("Fight.PurgeStaleFightsLocked:439", LogSeconds,
                    $"Fight.PurgeStaleFightsLocked: returns (line 439) - when Fights.Count == 0: " +
                    $"Fights.Count={Fights.Count}");
            }

            return;
        }

        DateTimeOffset cutoff = KyClock.UtcNow - StaleFightAge;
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
                ModLog.Every("Fight.PurgeStaleFightsLocked:455", LogSeconds,
                    $"Fight.PurgeStaleFightsLocked: returns (line 455) - when stale == null: stale={stale}");
            }

            return;
        }

        foreach (string key in stale)
        {
            Fights.Remove(key);
        }
    }
}
