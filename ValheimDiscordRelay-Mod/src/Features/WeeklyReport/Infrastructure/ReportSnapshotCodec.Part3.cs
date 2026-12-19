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
        bool applied = false;

        try
        {
            applied = ApplyKillerMobBlock(package, data);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.234: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug(
                "[Report] The report reply has no \"most deaths by whom\" (the server is an older build).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadKillerMobExtension", Number2,
                $"ReportSnapshotCodec.ReadKillerMobExtension: returns {applied} (line 235) - inputs " +
                $"(package={package}, data={data})");
        }

        return applied;
    }

    private static bool ApplyKillerMobBlock(ZPackage package, ReportWindowData data)
    {
        bool applied = package.ReadInt() == ReportProtocol.SnapshotKillerMobExtensionVersion;
        int count = applied ? package.ReadInt() : 0;
        applied = applied && count >= 0 && count <= MaxReadRankEntries;

        if (applied)
        {
            CopyInto(data.MobMostDeaths, ReadNamePairs(package, count));
            data.HasKillerMobDetails = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ApplyKillerMobBlock", Number2,
                $"ReportSnapshotCodec.ApplyKillerMobBlock: returns {applied} (line 230) - count={count}");
        }

        return applied;
    }

    /// <summary>Reads <paramref name="count" /> pairs of a name and its most-named player.</summary>
    private static Dictionary<string, string> ReadNamePairs(ZPackage package, int count)
    {
        var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < count; i++)
        {
            string name = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            string who = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxMostDeathsChars);
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(who))
            {
                pairs[name] = who;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadNamePairs", Number2,
                $"ReportSnapshotCodec.ReadNamePairs: returns {pairs.Count} pairs (line 225) - count={count}");
        }

        return pairs;
    }

    private static void CopyInto(Dictionary<string, string> target, Dictionary<string, string> source)
    {
        foreach (KeyValuePair<string, string> entry in source)
        {
            target[entry.Key] = entry.Value;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.CopyInto", Number2,
                $"ReportSnapshotCodec.CopyInto: copied {source.Count} entries");
        }
    }

    /// <summary>
    ///     Reads the fourth extension block (the finishing hit of the top causes of death, and who died of each most
    ///     often). Same rules as the blocks before it: a reply without it simply ends here, and nothing is applied
    ///     unless the whole block was read.
    /// </summary>
    private static void ReadDeathCauseExtension(ZPackage package, ReportWindowData data)
    {
        try
        {
            ApplyDeathCauseBlock(package, data);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSnapshotCodec.Read.293: caught {caught.GetType().FullName}: {caught.Message}");
            }

            RelayDiagnostics.Debug("[Report] The report reply has no finishing hits (the server is an older build).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadDeathCauseExtension", Number2,
                $"ReportSnapshotCodec.ReadDeathCauseExtension: package={package}, data={data}");
        }
    }

    private static void ApplyDeathCauseBlock(ZPackage package, ReportWindowData data)
    {
        Dictionary<string, ReportDeathHit>[] perPlayer = null;
        Dictionary<string, ReportDeathHit> combined = null;
        Dictionary<string, string> mostBy = null;
        bool complete = package.ReadInt() == ReportProtocol.SnapshotDeathCauseExtensionVersion &&
                        TryReadDeathCauseBlock(package, data.Players.Count, out perPlayer, out combined, out mostBy);

        if (complete)
        {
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

            CopyInto(data.DeathCauseMostBy, mostBy);
            data.HasDeathCauseDetails = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ApplyDeathCauseBlock", Number2,
                $"ReportSnapshotCodec.ApplyDeathCauseBlock: complete={complete}, players={data.Players.Count}");
        }
    }

    /// <summary>
    ///     Reads the finishing hits of every player, the combined ones and the "most by" pairs. False when any count
    ///     in it is not believable (nothing should be applied then).
    /// </summary>
    private static bool TryReadDeathCauseBlock(
        ZPackage package,
        int players,
        out Dictionary<string, ReportDeathHit>[] perPlayer,
        out Dictionary<string, ReportDeathHit> combined,
        out Dictionary<string, string> mostBy)
    {
        perPlayer = new Dictionary<string, ReportDeathHit>[players];
        combined = null;
        mostBy = null;
        bool ok = true;

        for (int i = 0; i < perPlayer.Length && ok; i++)
        {
            ok = TryReadDeathHits(package, out perPlayer[i]);
        }

        ok = ok && TryReadDeathHits(package, out combined);

        int count = ok ? package.ReadInt() : 0;
        ok = ok && count >= 0 && count <= MaxReadRankEntries;

        if (ok)
        {
            mostBy = ReadNamePairs(package, count);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.TryReadDeathCauseBlock", Number2,
                $"ReportSnapshotCodec.TryReadDeathCauseBlock: returns {ok} (line 265) - players={players}");
        }

        return ok;
    }

    /// <summary>Reads one list of finishing hits; false when its count is not believable.</summary>
    private static bool TryReadDeathHits(ZPackage package, out Dictionary<string, ReportDeathHit> hits)
    {
        hits = new Dictionary<string, ReportDeathHit>(StringComparer.OrdinalIgnoreCase);

        int count = package.ReadInt();
        bool believable = count >= 0 && count <= MaxReadRankEntries;

        for (int i = 0; believable && i < count; i++)
        {
            string cause = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            double damage = ClampDamage(package.ReadDouble());
            string type = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            if (!string.IsNullOrWhiteSpace(cause) && damage > 0.0)
            {
                hits[cause] = new ReportDeathHit { Damage = damage, Type = type ?? string.Empty };
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.TryReadDeathHits", Number2,
                $"ReportSnapshotCodec.TryReadDeathHits: returns {believable} (line 314) - count={count}");
        }

        return believable;
    }
}
