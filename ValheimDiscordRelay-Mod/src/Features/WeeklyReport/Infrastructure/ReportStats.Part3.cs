// ReportStats.Part3.cs - more members of ReportStats (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportStats
{
    /// <summary>Caller must hold Sync.</summary>
    private static void SaveLocked()
    {
        if (!string.IsNullOrEmpty(_path))
        {
            try
            {
                var sb = new StringBuilder(1024);
                sb.Append(FileHeader).Append('\n');
                AppendRow(sb, "start", _periodStartUtc.ToString("O", CultureInfo.InvariantCulture));
                if (_deliveredPeriodStartUtc == _periodStartUtc)
                {
                    AppendRow(sb, "reported", _deliveredPeriodStartUtc.ToString("O", CultureInfo.InvariantCulture));
                }

                AppendPlayersLocked(sb);
                AppendHitsLocked(sb);
                AppendBossesLocked(sb);

                string temp = _path + ".tmp";
                File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
                File.Copy(temp, _path, true);
                File.Delete(temp);

                _dirty = false;
            }
            catch (Exception ex)
            {
                RuleLog.Verbose($"ReportStats.SaveLocked: caught {ex.GetType().FullName}: {ex.Message}");
                RelayDiagnostics.Warning("[Report] Could not save '" + _path + "': " + ex.Message);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.SaveLocked", LogSeconds,
                $"ReportStats.SaveLocked: path={_path}, still to save={_dirty}");
        }
    }

    /// <summary>The players, their highest hits and what they killed / died of.</summary>
    private static void AppendPlayersLocked(StringBuilder sb)
    {
        foreach (ReportPlayer player in Players.Values)
        {
            AppendRow(sb, "player", Escaped(player.Name), player.Joined ? "1" : "0", Text(player.MobKills),
                Text(player.Deaths), Text(player.Damage));
        }

        foreach (ReportPlayer player in Players.Values)
        {
            if (player.HighestHitDamage > 0)
            {
                AppendRow(sb, "hit", Escaped(player.Name), Text(player.HighestHitDamage),
                    Escaped(player.HighestHitWeapon), Escaped(player.HighestHitEnemy));
            }
        }

        AppendCountsLocked(sb, "mobkill", player => player.MobKillsByType);
        AppendCountsLocked(sb, "mobdeath", player => player.DeathsByMob);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.AppendPlayersLocked", LogSeconds,
                $"ReportStats.AppendPlayersLocked: {Players.Count} player(s), {sb.Length} characters");
        }
    }

    /// <summary>The best hit per creature, the hits that killed, and the causes of death.</summary>
    private static void AppendHitsLocked(StringBuilder sb)
    {
        foreach (ReportPlayer player in Players.Values)
        {
            foreach (KeyValuePair<string, double> hit in player.MobBestHits)
            {
                AppendRow(sb, "mobhit", Escaped(player.Name), Escaped(hit.Key), Text(hit.Value));
            }
        }

        foreach (ReportPlayer player in Players.Values)
        {
            foreach (KeyValuePair<string, ReportDeathHit> hit in player.DeathCauseHits)
            {
                AppendRow(sb, "deathhit", Escaped(player.Name), Escaped(hit.Key), Text(hit.Value.Damage),
                    Escaped(hit.Value.Type));
            }
        }

        AppendCountsLocked(sb, "deathcause", player => player.DeathCauses);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.AppendHitsLocked", LogSeconds,
                $"ReportStats.AppendHitsLocked: {Players.Count} player(s), {sb.Length} characters");
        }
    }

    private static void AppendBossesLocked(StringBuilder sb)
    {
        foreach (ReportBossKill kill in BossKills)
        {
            AppendRow(sb, "boss", Escaped(kill.Boss), Escaped(kill.Killer),
                kill.TimeUtc.ToString("O", CultureInfo.InvariantCulture), Escaped(kill.InstanceKey),
                Text(kill.PlayerKills), Text(kill.HighestHit), Escaped(kill.HighestHitBy),
                Escaped(kill.HighestHitWeapon));
        }

        foreach (KeyValuePair<string, BossFight> fight in BossFights)
        {
            AppendRow(sb, "bossfight", Escaped(fight.Key), Text(fight.Value.PlayerKills),
                Text(fight.Value.HighestHit), Escaped(fight.Value.HighestHitBy),
                Escaped(fight.Value.HighestHitWeapon),
                fight.Value.LastUpdateUtc.ToString("O", CultureInfo.InvariantCulture));
        }

        // Oldest first, so loading them in file order keeps the newest ones if there are more than the limit.
        foreach (KeyValuePair<string, DateTimeOffset> seen in SeenBossKeys.Entries)
        {
            AppendRow(sb, "bosskey", Escaped(seen.Key), RememberedKeys.FormatTime(seen.Value));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.AppendBossesLocked", LogSeconds,
                $"ReportStats.AppendBossesLocked: {BossKills.Count} kill(s), {BossFights.Count} open fight(s)");
        }
    }

    private static void AppendCountsLocked(StringBuilder sb, string kind, CountsOf countsOf)
    {
        foreach (ReportPlayer player in Players.Values)
        {
            foreach (KeyValuePair<string, int> count in countsOf(player))
            {
                AppendRow(sb, kind, Escaped(player.Name), Escaped(count.Key), Text(count.Value));
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.AppendCountsLocked", LogSeconds,
                $"ReportStats.AppendCountsLocked: kind={kind}, {sb.Length} characters");
        }
    }

    /// <summary>One line of the file: the kind and its values, separated by tabs.</summary>
    private static void AppendRow(StringBuilder sb, string kind, params string[] values)
    {
        sb.Append(kind);
        foreach (string value in values)
        {
            sb.Append('\t').Append(value);
        }

        sb.Append('\n');
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.AppendRow", LogSeconds,
                $"ReportStats.AppendRow: {kind} with {values.Length} value(s)");
        }
    }

    private static string Escaped(string text)
    {
        string escaped = Uri.EscapeDataString(text ?? string.Empty);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.Escaped", LogSeconds, $"ReportStats.Escaped: returns {escaped}");
        }

        return escaped;
    }

    private static string Text(int number)
    {
        string text = number.ToString(CultureInfo.InvariantCulture);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.Text", LogSeconds, $"ReportStats.Text: returns {text}");
        }

        return text;
    }

    private static string Text(double number)
    {
        string text = number.ToString("R", CultureInfo.InvariantCulture);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStats.Text", LogSeconds, $"ReportStats.Text: returns {text}");
        }

        return text;
    }

    private static bool TryParseUtc(string text, out DateTimeOffset value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.TryParseUtc(text={text})");
        }

        return DateTimeOffset.TryParse(
            text == null ? null : text.Trim(),
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out value);
    }

    /// <summary>One of the counters of a player (kills by mob, deaths by mob, causes of death).</summary>
    private delegate Dictionary<string, int> CountsOf(ReportPlayer player);
}
