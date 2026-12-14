// ReportSnapshotCodec.Part3.cs - more members of ReportSnapshotCodec (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Presentation.Report;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportSnapshotCodec
{
    /// <summary>
    ///     Reads the third extension block (who died to each of the top mobs most often). Same rules as the blocks
    ///     before it: a reply without it simply ends here, and nothing is applied unless the whole block was read.
    /// </summary>
    private static bool ReadKillerMobExtension(ZPackage package, ReportWindowData data)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadKillerMobExtension", Number2,
                $"ReportSnapshotCodec.ReadKillerMobExtension(package={package}, data={data})");
        }

        try
        {
            if (package.ReadInt() != ReportProtocol.SnapshotKillerMobExtensionVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadKillerMobExtension:211", Number2,
                        $"ReportSnapshotCodec.ReadKillerMobExtension: returns false (line 211) - inputs " +
                        $"(package={package}, data={data})");
                }

                return false;
            }

            int count = package.ReadInt();
            if (count < 0 || count > MaxReadRankEntries)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadKillerMobExtension:215", Number2,
                        $"ReportSnapshotCodec.ReadKillerMobExtension: returns false (line 215) - inputs " +
                        $"(package={package}, data={data})");
                }

                return false;
            }

            var mostDeaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                string mob = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
                string who = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxMostDeathsChars);
                if (!string.IsNullOrWhiteSpace(mob) && !string.IsNullOrWhiteSpace(who))
                {
                    mostDeaths[mob] = who;
                }
            }

            foreach (KeyValuePair<string, string> entry in mostDeaths)
            {
                data.MobMostDeaths[entry.Key] = entry.Value;
            }

            data.HasKillerMobDetails = true;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadKillerMobExtension:230", Number2,
                        $"ReportSnapshotCodec.ReadKillerMobExtension: returns true (line 230) - inputs " +
                        $"(package={package}, data={data})");
                }

                return true;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.234: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug(
                "[Report] The report reply has no \"most deaths by whom\" (the server is an older build).");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadKillerMobExtension:235", Number2,
                        $"ReportSnapshotCodec.ReadKillerMobExtension: returns false (line 235) - inputs " +
                        $"(package={package}, data={data})");
                }

                return false;
            }
        }
    }

    /// <summary>
    ///     Reads the fourth extension block (the finishing hit of the top causes of death, and who died of each most
    ///     often). Same rules as the blocks before it: a reply without it simply ends here, and nothing is applied
    ///     unless the whole block was read.
    /// </summary>
    private static void ReadDeathCauseExtension(ZPackage package, ReportWindowData data)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadDeathCauseExtension", Number2,
                $"ReportSnapshotCodec.ReadDeathCauseExtension(package={package}, data={data})");
        }

        try
        {
            if (package.ReadInt() != ReportProtocol.SnapshotDeathCauseExtensionVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadDeathCauseExtension:249", Number2,
                        $"ReportSnapshotCodec.ReadDeathCauseExtension: returns (line 249) - inputs " +
                        $"(package={package}, data={data})");
                }

                return;
            }

            var perPlayer = new Dictionary<string, ReportDeathHit>[data.Players.Count];
            for (int i = 0; i < perPlayer.Length; i++)
            {
                perPlayer[i] = ReadDeathHits(package);
                if (perPlayer[i] == null)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportSnapshotCodec.ReadDeathCauseExtension:256", Number2,
                            $"ReportSnapshotCodec.ReadDeathCauseExtension: returns (line 256) - inputs " +
                            $"(package={package}, data={data})");
                    }

                    return;
                }
            }

            Dictionary<string, ReportDeathHit> combined = ReadDeathHits(package);
            if (combined == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadDeathCauseExtension:261", Number2,
                        $"ReportSnapshotCodec.ReadDeathCauseExtension: returns (line 261) - inputs " +
                        $"(package={package}, data={data})");
                }

                return;
            }

            int count = package.ReadInt();
            if (count < 0 || count > MaxReadRankEntries)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.ReadDeathCauseExtension:265", Number2,
                        $"ReportSnapshotCodec.ReadDeathCauseExtension: returns (line 265) - inputs " +
                        $"(package={package}, data={data})");
                }

                return;
            }

            var mostBy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                string cause = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
                string who = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxMostDeathsChars);
                if (!string.IsNullOrWhiteSpace(cause) && !string.IsNullOrWhiteSpace(who))
                {
                    mostBy[cause] = who;
                }
            }

            for (int i = 0; i < perPlayer.Length; i++)
            {
                foreach (KeyValuePair<string, ReportDeathHit> hit in perPlayer[i])
                {
                    data.Players[i].DeathCauseHits[hit.Key] = hit.Value;
                }
            }

            foreach (KeyValuePair<string, ReportDeathHit> hit in combined)
            {
                data.DeathCauseHits[hit.Key] = hit.Value;
            }

            foreach (KeyValuePair<string, string> entry in mostBy)
            {
                data.DeathCauseMostBy[entry.Key] = entry.Value;
            }

            data.HasDeathCauseDetails = true;
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.293: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug("[Report] The report reply has no finishing hits (the server is an older build).");
        }
    }

    /// <summary>Reads one list of finishing hits; null when its count is not believable.</summary>
    private static Dictionary<string, ReportDeathHit> ReadDeathHits(ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadDeathHits", Number2,
                $"ReportSnapshotCodec.ReadDeathHits(package={package})");
        }

        int count = package.ReadInt();
        if (count < 0 || count > MaxReadRankEntries)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.ReadDeathHits:302", Number2,
                    $"ReportSnapshotCodec.ReadDeathHits: returns null (line 302) - inputs (package={package})");
            }

            return null;
        }

        var hits = new Dictionary<string, ReportDeathHit>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            string cause = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            double damage = ClampDamage(package.ReadDouble());
            string type = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            if (!string.IsNullOrWhiteSpace(cause) && damage > 0.0)
            {
                hits[cause] = new ReportDeathHit { Damage = damage, Type = type ?? string.Empty };
            }
        }

        {
            Dictionary<string, ReportDeathHit> readDeathHits = hits;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.ReadDeathHits:314", Number2,
                    $"ReportSnapshotCodec.ReadDeathHits: returns {readDeathHits} (line 314)");
            }

            return readDeathHits;
        }
    }
}
