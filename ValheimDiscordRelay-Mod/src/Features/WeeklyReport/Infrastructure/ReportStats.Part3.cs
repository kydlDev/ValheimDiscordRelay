// ReportStats.Part3.cs - more members of ReportStats (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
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
    /// <summary>Caller must hold Sync.</summary>
    private static void SaveLocked()
    {
        if (string.IsNullOrEmpty(_path))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStats.SaveLocked:303", Number2,
                    $"ReportStats.SaveLocked: returns (line 303) - when string.IsNullOrEmpty(_path): _path={_path}");
            }

            return;
        }

        try
        {
            var sb = new StringBuilder(1024);
            sb.Append(FileHeader).Append('\n');
            sb.Append("start\t").Append(_periodStartUtc.ToString("O", CultureInfo.InvariantCulture)).Append('\n');
            if (_deliveredPeriodStartUtc == _periodStartUtc)
            {
                sb.Append("reported\t").Append(_deliveredPeriodStartUtc.ToString("O", CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            foreach (ReportPlayer player in Players.Values)
            {
                sb.Append("player\t")
                    .Append(Uri.EscapeDataString(player.Name)).Append('\t')
                    .Append(player.Joined ? '1' : '0').Append('\t')
                    .Append(player.MobKills.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(player.Deaths.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(player.Damage.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }

            foreach (ReportPlayer player in Players.Values)
            {
                if (player.HighestHitDamage > 0)
                {
                    sb.Append("hit\t").Append(Uri.EscapeDataString(player.Name)).Append('\t')
                        .Append(player.HighestHitDamage.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(Uri.EscapeDataString(player.HighestHitWeapon ?? string.Empty)).Append('\t')
                        .Append(Uri.EscapeDataString(player.HighestHitEnemy ?? string.Empty)).Append('\n');
                }
            }

            foreach (ReportPlayer player in Players.Values)
            {
                foreach (KeyValuePair<string, int> mob in player.MobKillsByType)
                {
                    sb.Append("mobkill\t").Append(Uri.EscapeDataString(player.Name)).Append('\t')
                        .Append(Uri.EscapeDataString(mob.Key)).Append('\t')
                        .Append(mob.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
                }
            }

            foreach (ReportPlayer player in Players.Values)
            {
                foreach (KeyValuePair<string, int> mob in player.DeathsByMob)
                {
                    sb.Append("mobdeath\t").Append(Uri.EscapeDataString(player.Name)).Append('\t')
                        .Append(Uri.EscapeDataString(mob.Key)).Append('\t')
                        .Append(mob.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
                }
            }

            foreach (ReportPlayer player in Players.Values)
            {
                foreach (KeyValuePair<string, double> hit in player.MobBestHits)
                {
                    sb.Append("mobhit\t").Append(Uri.EscapeDataString(player.Name)).Append('\t')
                        .Append(Uri.EscapeDataString(hit.Key)).Append('\t')
                        .Append(hit.Value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
                }
            }

            foreach (ReportPlayer player in Players.Values)
            {
                foreach (KeyValuePair<string, ReportDeathHit> hit in player.DeathCauseHits)
                {
                    sb.Append("deathhit\t").Append(Uri.EscapeDataString(player.Name)).Append('\t')
                        .Append(Uri.EscapeDataString(hit.Key)).Append('\t')
                        .Append(hit.Value.Damage.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                        .Append(Uri.EscapeDataString(hit.Value.Type ?? string.Empty)).Append('\n');
                }
            }

            foreach (ReportPlayer player in Players.Values)
            {
                foreach (KeyValuePair<string, int> cause in player.DeathCauses)
                {
                    sb.Append("deathcause\t").Append(Uri.EscapeDataString(player.Name)).Append('\t')
                        .Append(Uri.EscapeDataString(cause.Key)).Append('\t')
                        .Append(cause.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
                }
            }

            foreach (ReportBossKill kill in BossKills)
            {
                sb.Append("boss\t")
                    .Append(Uri.EscapeDataString(kill.Boss ?? string.Empty)).Append('\t')
                    .Append(Uri.EscapeDataString(kill.Killer ?? string.Empty)).Append('\t')
                    .Append(kill.TimeUtc.ToString("O", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(Uri.EscapeDataString(kill.InstanceKey ?? string.Empty)).Append('\t')
                    .Append(kill.PlayerKills.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(kill.HighestHit.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(Uri.EscapeDataString(kill.HighestHitBy ?? string.Empty)).Append('\t')
                    .Append(Uri.EscapeDataString(kill.HighestHitWeapon ?? string.Empty)).Append('\n');
            }

            foreach (KeyValuePair<string, BossFight> fight in BossFights)
            {
                sb.Append("bossfight\t")
                    .Append(Uri.EscapeDataString(fight.Key)).Append('\t')
                    .Append(fight.Value.PlayerKills.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(fight.Value.HighestHit.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(Uri.EscapeDataString(fight.Value.HighestHitBy ?? string.Empty)).Append('\t')
                    .Append(Uri.EscapeDataString(fight.Value.HighestHitWeapon ?? string.Empty)).Append('\t')
                    .Append(fight.Value.LastUpdateUtc.ToString("O", CultureInfo.InvariantCulture)).Append('\n');
            }

            // Oldest first, so loading them in file order keeps the newest ones if there are more than the limit.
            foreach (KeyValuePair<string, DateTime> seen in SeenBossKeys.Entries)
            {
                sb.Append("bosskey\t")
                    .Append(Uri.EscapeDataString(seen.Key)).Append('\t')
                    .Append(RememberedKeys.FormatTime(seen.Value)).Append('\n');
            }

            string temp = _path + ".tmp";
            File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
            File.Copy(temp, _path, true);
            File.Delete(temp);

            _dirty = false;
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportStats.Persistence.395: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("[Report] Could not save '" + _path + "': " + ex.Message);
        }
    }

    private static bool TryParseUtc(string text, out DateTime value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.TryParseUtc(text={text})");
        }

        return DateTime.TryParse(
            text == null ? null : text.Trim(),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out value);
    }
}
