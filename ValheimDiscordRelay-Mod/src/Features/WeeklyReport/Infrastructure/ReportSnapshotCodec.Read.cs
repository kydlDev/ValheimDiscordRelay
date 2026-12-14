// ReportSnapshotCodec.Read.cs - Reads a snapshot reply. Returns null when it cannot be understood (other protocol ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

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
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportSnapshotCodec
{
    // ---------------------------------------------------------------- reading (client side)

    /// <summary>
    ///     Reads a snapshot reply. Returns null when it cannot be understood (other protocol version, bad counts).
    /// </summary>
    internal static ReportWindowData Read(ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.Read", Number2, $"ReportSnapshotCodec.Read(package={package})");
        }

        if (package.ReadInt() != ReportProtocol.ProtocolVersion)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.Read:20", Number2,
                    $"ReportSnapshotCodec.Read: returns null (line 20) - inputs (package={package})");
            }

            return null;
        }

        var data = new ReportWindowData();
        data.Status = package.ReadInt();

        if (data.Status != ReportProtocol.SnapshotStatusOk)
        {
            ReportWindowData readResult = data;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.Read:26", Number2,
                    $"ReportSnapshotCodec.Read: returns {readResult} (line 26)");
            }

            return readResult;
        }

        data.ServerName = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxServerNameChars);
        data.StartUtc = TicksToUtc(package.ReadLong());
        data.EndUtc = TicksToUtc(package.ReadLong());
        data.NextDueUtc = TicksToUtc(package.ReadLong());

        data.JoinedTotal = ClampCount(package.ReadInt());
        data.KillsTotal = ClampCount(package.ReadInt());
        data.DeathsTotal = ClampCount(package.ReadInt());
        data.BossTotal = ClampCount(package.ReadInt());
        data.HiddenPlayers = ClampCount(package.ReadInt());

        data.TopDamageName = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
        data.TopDamage = ClampDamage(package.ReadDouble());

        int playerCount = package.ReadInt();
        if (playerCount < 0 || playerCount > ReportProtocol.MaxSnapshotPlayers)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.Read:44", Number2,
                    $"ReportSnapshotCodec.Read: returns null (line 44) - inputs (package={package})");
            }

            return null;
        }

        for (int i = 0; i < playerCount; i++)
        {
            var player = new ReportPlayer();
            player.Name = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            player.Joined = package.ReadBool();
            player.MobKills = ClampCount(package.ReadInt());
            player.Deaths = ClampCount(package.ReadInt());
            player.Damage = ClampDamage(package.ReadDouble());
            player.HighestHitDamage = ClampDamage(package.ReadDouble());
            player.HighestHitWeapon = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            player.HighestHitEnemy = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            ReadCounts(package, player.MobKillsByType);
            ReadCounts(package, player.DeathsByMob);
            ReadCounts(package, player.DeathCauses);
            data.Players.Add(player);
        }

        ReadCounts(package, data.MobKillsByType);
        ReadCounts(package, data.DeathsByMob);
        ReadCounts(package, data.DeathCauses);

        int bossCount = package.ReadInt();
        if (bossCount < 0 || bossCount > ReportProtocol.MaxSnapshotBossKills)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.Read:68", Number2,
                    $"ReportSnapshotCodec.Read: returns null (line 68) - inputs (package={package})");
            }

            return null;
        }

        for (int i = 0; i < bossCount; i++)
        {
            var kill = new ReportBossKill();
            kill.Boss = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            kill.Killer = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            kill.TimeUtc = TicksToUtc(package.ReadLong());
            data.BossKills.Add(kill);
        }

        // Each block follows the one before it: when one is missing (an older server) there is nothing to look for
        // after it.
        if (ReadExtension(package, data) && ReadMobHitExtension(package, data) && ReadKillerMobExtension(package, data))
        {
            ReadDeathCauseExtension(package, data);
        }

        {
            ReportWindowData readValue = data;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.Read:83", Number2,
                    $"ReportSnapshotCodec.Read: returns {readValue} (line 83)");
            }

            return readValue;
        }
    }

    /// <summary>
    ///     Reads the extension block after the boss list. A reply from a server of an older build ends before it:
    ///     reading past the end of the package throws, which only means "nothing more to read" here. Nothing is applied
    ///     unless the whole block was read, so a half-readable block never gives half-filled numbers.
    /// </summary>
    private static bool ReadExtension(ZPackage package, ReportWindowData data)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadExtension", Number2,
                $"ReportSnapshotCodec.ReadExtension(package={package}, data={data})");
        }

        try
        {
            if (package.ReadInt() != ReportProtocol.SnapshotExtensionVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadExtension:97", Number2,
                        $"ReportSnapshotCodec.ReadExtension: returns false (line 97) - inputs (package={package}, " +
                        $"data={data})");
                }

                return false;
            }

            int[] bossesKilled = new int[data.Players.Count];
            for (int i = 0; i < bossesKilled.Length; i++)
            {
                bossesKilled[i] = ClampCount(package.ReadInt());
            }

            int bossCount = data.BossKills.Count;
            int[] playersKilled = new int[bossCount];
            double[] highestHit = new double[bossCount];
            string[] hitBy = new string[bossCount];
            string[] hitWeapon = new string[bossCount];
            for (int i = 0; i < bossCount; i++)
            {
                playersKilled[i] = ClampCount(package.ReadInt());
                highestHit[i] = ClampDamage(package.ReadDouble());
                hitBy[i] = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
                hitWeapon[i] = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            }

            for (int i = 0; i < bossesKilled.Length; i++)
            {
                data.Players[i].BossesKilled = bossesKilled[i];
            }

            for (int i = 0; i < bossCount; i++)
            {
                ReportBossKill kill = data.BossKills[i];
                kill.PlayerKills = playersKilled[i];
                kill.HighestHit = highestHit[i];
                kill.HighestHitBy = hitBy[i];
                kill.HighestHitWeapon = hitWeapon[i];
            }

            data.HasBossDetails = true;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadExtension:129", Number2,
                        $"ReportSnapshotCodec.ReadExtension: returns true (line 129) - inputs (package={package}, " +
                        $"data={data})");
                }

                return true;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.131: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug("[Report] The report reply has no per-boss numbers (the server is an older build).");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadExtension:134", Number2,
                        $"ReportSnapshotCodec.ReadExtension: returns false (line 134) - inputs (package={package}, " +
                        $"data={data})");
                }

                return false;
            }
        }
    }

    /// <summary>
    ///     Reads the second extension block (the best hit per kind of mob). Same rules as ReadExtension: a reply
    ///     without it simply ends here, and nothing is applied unless the whole block was read.
    /// </summary>
    private static bool ReadMobHitExtension(ZPackage package, ReportWindowData data)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension", Number2,
                $"ReportSnapshotCodec.ReadMobHitExtension(package={package}, data={data})");
        }

        try
        {
            if (package.ReadInt() != ReportProtocol.SnapshotMobHitExtensionVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension:148", Number2,
                        $"ReportSnapshotCodec.ReadMobHitExtension: returns false (line 148) - inputs " +
                        $"(package={package}, data={data})");
                }

                return false;
            }

            var perPlayer = new Dictionary<string, double>[data.Players.Count];
            for (int i = 0; i < perPlayer.Length; i++)
            {
                perPlayer[i] = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

                int count = package.ReadInt();
                if (count < 0 || count > MaxReadRankEntries)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension:157", Number2,
                            $"ReportSnapshotCodec.ReadMobHitExtension: returns false (line 157) - inputs " +
                            $"(package={package}, data={data})");
                    }

                    return false;
                }

                for (int j = 0; j < count; j++)
                {
                    string mob = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
                    double damage = ClampDamage(package.ReadDouble());
                    if (!string.IsNullOrWhiteSpace(mob) && damage > 0.0)
                    {
                        perPlayer[i][mob] = damage;
                    }
                }
            }

            var combined = new Dictionary<string, ReportMobHit>(StringComparer.OrdinalIgnoreCase);
            int combinedCount = package.ReadInt();
            if (combinedCount < 0 || combinedCount > MaxReadRankEntries)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension:171", Number2,
                        $"ReportSnapshotCodec.ReadMobHitExtension: returns false (line 171) - inputs " +
                        $"(package={package}, data={data})");
                }

                return false;
            }

            for (int j = 0; j < combinedCount; j++)
            {
                string mob = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
                double damage = ClampDamage(package.ReadDouble());
                string by = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
                if (!string.IsNullOrWhiteSpace(mob) && damage > 0.0)
                {
                    combined[mob] = new ReportMobHit { Damage = damage, By = by ?? string.Empty };
                }
            }

            for (int i = 0; i < perPlayer.Length; i++)
            {
                foreach (KeyValuePair<string, double> hit in perPlayer[i])
                {
                    data.Players[i].MobBestHits[hit.Key] = hit.Value;
                }
            }

            foreach (KeyValuePair<string, ReportMobHit> hit in combined)
            {
                data.MobBestHits[hit.Key] = hit.Value;
            }

            data.HasMobHitDetails = true;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension:192", Number2,
                        $"ReportSnapshotCodec.ReadMobHitExtension: returns true (line 192) - inputs " +
                        $"(package={package}, data={data})");
                }

                return true;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.195: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug("[Report] The report reply has no per-mob hits (the server is an older build).");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadMobHitExtension:197", Number2,
                        $"ReportSnapshotCodec.ReadMobHitExtension: returns false (line 197) - inputs " +
                        $"(package={package}, data={data})");
                }

                return false;
            }
        }
    }
}
