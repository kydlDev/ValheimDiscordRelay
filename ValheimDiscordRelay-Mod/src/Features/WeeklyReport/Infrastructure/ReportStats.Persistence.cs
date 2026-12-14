// ReportStats.Persistence.cs - Caller must hold Sync. Returns false if there is no usable file

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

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
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportStats
{
    private const int Number2Int = 2;
    private const int Number5 = 5;
    private const int Number4 = 4;
    private const int Number6 = 6;
    private const int Number3 = 3;
    private const int Number8 = 8;
    private const int Number7 = 7;

    // ---------------------------------------------------------------- persistence (plain tab-separated text)
    //
    //   line 1: header start <UTC time, round-trip format> reported <UTC time, same as start> (present only when
    //   Discord accepted the report of that period; builds before this line existed ignore it) player
    //   <name> <1 if joined, else 0> <mob kills> <deaths> <damage> hit <n> <highest hit damage>
    //   <weapon> <enemy> mobkill <n> <mob> <count> mobdeath <n> <mob> <count> deathcause <n> <cause> <count> mobhit
    //   <n> <mob> <highest hit on that mob> (builds before this line existed ignore it) deathhit
    //   <n> <cause> <highest finishing hit> <its damage type, may be empty> (builds before this line existed ignore it)
    //   boss <boss name> <killer> <UTC time> <instance key> <players it killed> <highest hit> <hit by> <hit weapon>
    //             (the last five only in files of this build and later; older builds read the first four and ignore the
    //             rest)
    //   bossfight <instance key> <players it killed> <highest hit> <hit by> <hit weapon> <UTC time of the last news>
    //             (a boss that was fought but not killed yet; builds before this line existed ignore it)
    //   bosskey <boss object key> <UTC time it was counted> (oldest first; builds before this line existed ignore it)
    //
    // Names are URL-escaped, so they can never contain a tab or a line break.

    /// <summary>Caller must hold Sync. Returns false if there is no usable file.</summary>
    private static bool Load()
    {
        try
        {
            if (string.IsNullOrEmpty(_path) || !File.Exists(_path))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ReportStats.Load: returns false (line 40) - when string.IsNullOrEmpty(_path) || " +
                        $"!File.Exists(_path): _path={_path}");
                }

                return false;
            }

            string[] lines = File.ReadAllLines(_path, Encoding.UTF8);
            if (lines.Length == 0 || !string.Equals(lines[0].Trim(), FileHeader, StringComparison.Ordinal))
            {
                RelayDiagnostics.Warning("[Report] '" + _path +
                                         "' is not a weekly report data file; starting a new period.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"ReportStats.Load: returns false (line 46) - returns {false}");
                    }

                    return false;
                }
            }

            bool haveStart = false;
            DateTime start = DateTime.UtcNow;
            DateTime reported = DateTime.MinValue;

            Players.Clear();
            BossKills.Clear();
            SeenBossKeys.Clear();
            BossFights.Clear();

            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split('\t');
                if (parts.Length == 0)
                {
                    continue;
                }

                if (parts[0] == "start" && parts.Length >= 2)
                {
                    haveStart = TryParseUtc(parts[1], out start);
                }
                else if (parts[0] == "reported" && parts.Length >= 2)
                {
                    if (!TryParseUtc(parts[1], out reported))
                    {
                        reported = DateTime.MinValue;
                    }
                }
                else if (parts[0] == "player" && parts.Length >= 6)
                {
                    string name = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    if (name == null)
                    {
                        continue;
                    }

                    ReportPlayer player = GetOrAddLocked(name);
                    if (player == null)
                    {
                        continue;
                    }

                    int kills;
                    int deaths;
                    double damage;
                    int.TryParse(parts[Number3], NumberStyles.Integer, CultureInfo.InvariantCulture, out kills);
                    int.TryParse(parts[Number4], NumberStyles.Integer, CultureInfo.InvariantCulture, out deaths);
                    double.TryParse(parts[Number5], NumberStyles.Float, CultureInfo.InvariantCulture, out damage);

                    player.Joined = parts[Number2Int] == "1";
                    player.MobKills = Math.Max(0, kills);
                    player.Deaths = Math.Max(0, deaths);
                    player.Damage = double.IsNaN(damage) || double.IsInfinity(damage) || damage < 0.0 ? 0.0 : damage;
                }
                else if (parts[0] == "hit" && parts.Length >= 5)
                {
                    string playerName = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    double hitDamage;
                    double.TryParse(parts[Number2Int], NumberStyles.Float, CultureInfo.InvariantCulture, out hitDamage);
                    if (playerName != null && hitDamage > 0 && !double.IsNaN(hitDamage) &&
                        !double.IsInfinity(hitDamage))
                    {
                        ReportPlayer player = GetOrAddLocked(playerName);
                        if (player != null)
                        {
                            player.HighestHitDamage = Math.Min(hitDamage, MaxDamagePerEntry);
                            player.HighestHitWeapon = Uri.UnescapeDataString(parts[Number3]);
                            // A file from an earlier build may hold a prefab name or key: shown in English from now on.
                            player.HighestHitEnemy =
                                CreatureLabel(Uri.UnescapeDataString(parts[Number4]), null, "Unknown enemy");
                        }
                    }
                }
                else if (parts[0] == "mobkill" && parts.Length >= 4)
                {
                    string playerName = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    string mobName = Uri.UnescapeDataString(parts[2]);
                    int count;
                    if (playerName != null &&
                        int.TryParse(parts[Number3], NumberStyles.Integer, CultureInfo.InvariantCulture, out count) &&
                        count > 0)
                    {
                        ReportPlayer player = GetOrAddLocked(playerName);
                        if (player != null)
                        {
                            // Files from an earlier build hold prefab names ("Greydwarf_Elite"): converted to English
                            // here. Two old names can become the same English name, so the counts are added, not
                            // replaced.
                            string label = CreatureLabel(mobName, null, null);
                            if (label != null)
                            {
                                AddCount(player.MobKillsByType, label, count);
                            }
                        }
                    }
                }
                else if (parts[0] == "mobdeath" && parts.Length >= 4)
                {
                    string playerName = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    string mobName = Uri.UnescapeDataString(parts[2]);
                    int count;
                    if (playerName != null &&
                        int.TryParse(parts[Number3], NumberStyles.Integer, CultureInfo.InvariantCulture, out count) &&
                        count > 0)
                    {
                        ReportPlayer player = GetOrAddLocked(playerName);
                        if (player != null)
                        {
                            string label = CreatureLabel(mobName, null, null);
                            if (label != null)
                            {
                                AddCount(player.DeathsByMob, label, count);
                            }
                        }
                    }
                }
                else if (parts[0] == "mobhit" && parts.Length >= 4)
                {
                    string playerName = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    string mobName = Uri.UnescapeDataString(parts[2]);
                    double hitDamage;
                    if (playerName != null &&
                        double.TryParse(parts[Number3], NumberStyles.Float, CultureInfo.InvariantCulture,
                            out hitDamage) &&
                        hitDamage > 0.0 && !double.IsNaN(hitDamage) && !double.IsInfinity(hitDamage))
                    {
                        ReportPlayer player = GetOrAddLocked(playerName);
                        string label = CreatureLabel(mobName, null, null);
                        if (player != null && label != null)
                        {
                            // Two saved names can become the same English name: the higher hit wins.
                            double known;
                            hitDamage = Math.Min(hitDamage, MaxDamagePerEntry);
                            if (!player.MobBestHits.TryGetValue(label, out known) || hitDamage > known)
                            {
                                player.MobBestHits[label] = hitDamage;
                            }
                        }
                    }
                }
                else if (parts[0] == "deathhit" && parts.Length >= 5)
                {
                    string playerName = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    string cause = Uri.UnescapeDataString(parts[2]);
                    string type = NormalizeName(Uri.UnescapeDataString(parts[4])) ?? string.Empty;
                    double hitDamage;
                    if (playerName != null &&
                        double.TryParse(parts[Number3], NumberStyles.Float, CultureInfo.InvariantCulture,
                            out hitDamage) &&
                        hitDamage > 0.0 && !double.IsNaN(hitDamage) && !double.IsInfinity(hitDamage))
                    {
                        ReportPlayer player = GetOrAddLocked(playerName);
                        string label = CreatureLabel(cause, null, null);
                        if (player != null && label != null)
                        {
                            // Two saved names can become the same English name: the higher hit wins.
                            hitDamage = Math.Min(hitDamage, MaxDamagePerEntry);
                            if (type.Length > MaxDamageTypeChars)
                            {
                                type = type.Substring(0, MaxDamageTypeChars);
                            }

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
                        }
                    }
                }
                else if (parts[0] == "deathcause" && parts.Length >= 4)
                {
                    string playerName = NormalizeName(Uri.UnescapeDataString(parts[1]));
                    string cause = Uri.UnescapeDataString(parts[2]);
                    int count;
                    if (playerName != null &&
                        int.TryParse(parts[Number3], NumberStyles.Integer, CultureInfo.InvariantCulture, out count) &&
                        count > 0)
                    {
                        ReportPlayer player = GetOrAddLocked(playerName);
                        if (player != null)
                        {
                            string label = CreatureLabel(cause, null, null);
                            if (label != null)
                            {
                                AddCount(player.DeathCauses, label, count);
                            }
                        }
                    }
                }
                else if (parts[0] == "boss" && parts.Length >= 4 && BossKills.Count < MaxBossKills)
                {
                    DateTime when;
                    if (!TryParseUtc(parts[Number3], out when))
                    {
                        when = DateTime.UtcNow;
                    }

                    var kill = new ReportBossKill
                    {
                        Boss = Uri.UnescapeDataString(parts[1]),
                        Killer = Uri.UnescapeDataString(parts[2]),
                        TimeUtc = when
                    };

                    // Fields 4-8 exist in files written by this build and later; a file from an earlier build has only
                    // the first four and loads with the per-boss numbers unknown (0 / empty).
                    if (parts.Length >= 9)
                    {
                        kill.InstanceKey = Uri.UnescapeDataString(parts[Number4]);

                        int playerKills;
                        double hit;
                        int.TryParse(parts[Number5], NumberStyles.Integer, CultureInfo.InvariantCulture,
                            out playerKills);
                        double.TryParse(parts[Number6], NumberStyles.Float, CultureInfo.InvariantCulture, out hit);

                        kill.PlayerKills = Math.Max(0, Math.Min(playerKills, MaxMobKillsPerEntry));
                        kill.HighestHit = double.IsNaN(hit) || double.IsInfinity(hit) || hit < 0.0
                            ? 0.0
                            : Math.Min(hit, MaxDamagePerEntry);
                        kill.HighestHitBy = Uri.UnescapeDataString(parts[Number7]);
                        kill.HighestHitWeapon = Uri.UnescapeDataString(parts[Number8]);
                    }

                    BossKills.Add(kill);
                }
                else if (parts[0] == "bossfight" && parts.Length >= 7 && BossFights.Count < MaxBossFights)
                {
                    string instanceKey = Uri.UnescapeDataString(parts[1]);
                    if (instanceKey.Length > 0 && instanceKey.Length <= ReportProtocol.MaxNameChars)
                    {
                        int playerKills;
                        double hit;
                        DateTime updated;
                        int.TryParse(parts[Number2Int], NumberStyles.Integer, CultureInfo.InvariantCulture,
                            out playerKills);
                        double.TryParse(parts[Number3], NumberStyles.Float, CultureInfo.InvariantCulture, out hit);
                        if (!TryParseUtc(parts[Number6], out updated))
                        {
                            updated = DateTime.UtcNow;
                        }

                        BossFights[instanceKey] = new BossFight
                        {
                            PlayerKills = Math.Max(0, Math.Min(playerKills, MaxMobKillsPerEntry)),
                            HighestHit = double.IsNaN(hit) || double.IsInfinity(hit) || hit < 0.0
                                ? 0.0
                                : Math.Min(hit, MaxDamagePerEntry),
                            HighestHitBy = Uri.UnescapeDataString(parts[Number4]),
                            HighestHitWeapon = Uri.UnescapeDataString(parts[Number5]),
                            LastUpdateUtc = updated
                        };
                    }
                }
                else if (parts[0] == "bosskey" && parts.Length >= 3)
                {
                    // Entries too old, unreadable or repeated are skipped by the helper.
                    SeenBossKeys.TryLoad(Uri.UnescapeDataString(parts[1]), parts[Number2Int]);
                }
                else
                {
                    // nothing else to do for this case
                }
            }

            if (!haveStart)
            {
                RelayDiagnostics.Warning("[Report] '" + _path + "' has no period start; starting a new period.");
                Players.Clear();
                BossKills.Clear();
                SeenBossKeys.Clear();
                BossFights.Clear();
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"ReportStats.Load: returns false (line 278) - returns {false}");
                    }

                    return false;
                }
            }

            PruneBossFightsLocked();

            _periodStartUtc = start;
            _deliveredPeriodStartUtc = reported;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ReportStats.Load: returns true (line 285) - returns {true}");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportStats.Persistence.286: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("[Report] Could not read '" + _path + "': " + ex.Message +
                                     " Starting a new period.");
            Players.Clear();
            BossKills.Clear();
            SeenBossKeys.Clear();
            BossFights.Clear();
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ReportStats.Load: returns false (line 294) - returns {false}");
                }

                return false;
            }
        }
    }
}
