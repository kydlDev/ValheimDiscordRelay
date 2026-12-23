// ReportSnapshotCodec.Part2.cs - more members of ReportSnapshotCodec (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportSnapshotCodec
{
    private const double LogSeconds = 2d;

    /// <summary>Adds every entry of <paramref name="from" /> to <paramref name="into" />.</summary>
    private static void AddAll(Dictionary<string, int> into, Dictionary<string, int> from)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.AddAll", LogSeconds,
                $"ReportSnapshotCodec.AddAll(into={into}, from={from})");
        }

        foreach (KeyValuePair<string, int> entry in from)
        {
            int n;
            into.TryGetValue(entry.Key, out n);
            into[entry.Key] = n + entry.Value;
        }
    }

    /// <summary>
    ///     Copies the top ReportProtocol.MaxSnapshotRankEntries entries of <paramref name="from" /> into
    ///     <paramref name="into" />: highest count first, ties by name, the order the window ranks them in.
    /// </summary>
    private static void CopyTop(Dictionary<string, int> from, Dictionary<string, int> into)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.CopyTop", LogSeconds,
                $"ReportSnapshotCodec.CopyTop(from={from}, into={into})");
        }

        if (from.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.CopyTop:320", LogSeconds,
                    $"ReportSnapshotCodec.CopyTop: returns (line 320) - inputs (from={from}, into={into})");
            }

            return;
        }

        var entries = new List<KeyValuePair<string, int>>(from);
        entries.Sort((a, b) =>
        {
            int byCount = b.Value.CompareTo(a.Value);
            {
                int copyTop = byCount != 0 ? byCount : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportSnapshotCodec.CopyTop:326", LogSeconds,
                        $"ReportSnapshotCodec.CopyTop: returns {copyTop} (line 326)");
                }

                return copyTop;
            }
        });

        int keep = Math.Min(ReportProtocol.MaxSnapshotRankEntries, entries.Count);
        for (int i = 0; i < keep; i++)
        {
            into[entries[i].Key] = entries[i].Value;
        }
    }

    private static void WriteCounts(ZPackage package, Dictionary<string, int> counts)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.WriteCounts", LogSeconds,
                $"ReportSnapshotCodec.WriteCounts(package={package}, counts={counts})");
        }

        package.Write(counts.Count);
        foreach (KeyValuePair<string, int> entry in counts)
        {
            package.Write(entry.Key ?? string.Empty);
            package.Write(entry.Value);
        }
    }

    private static void ReadCounts(ZPackage package, Dictionary<string, int> counts)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ReadCounts", LogSeconds,
                $"ReportSnapshotCodec.ReadCounts(package={package}, counts={counts})");
        }

        int count = package.ReadInt();
        // A server of this build sends at most MaxSnapshotRankEntries; the reader allows far more so a reply from a
        // build that did not cut its tables is still understood (the window shows only the top entries), but still
        // bounds the allocation.
        if (count < 0 || count > MaxReadRankEntries)
        {
            throw new InvalidOperationException("Invalid mob ranking count.");
        }

        for (int i = 0; i < count; i++)
        {
            string name = RelayProtocol.ReadSafeString(package, ReportProtocol.MaxNameChars);
            int value = ClampCount(package.ReadInt());
            if (!string.IsNullOrWhiteSpace(name) && value > 0)
            {
                counts[name] = value;
            }
        }
    }

    private static DateTimeOffset TicksToUtc(long ticks)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.TicksToUtc", LogSeconds, $"ReportSnapshotCodec.TicksToUtc(ticks={ticks}" +
                                                                       $")");
        }

        if (ticks < DateTimeOffset.MinValue.Ticks || ticks > DateTimeOffset.MaxValue.Ticks)
        {
            DateTimeOffset ticksToUtc = KyClock.UtcNow;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.TicksToUtc:357", LogSeconds,
                    $"ReportSnapshotCodec.TicksToUtc: returns {ticksToUtc} (line 357)");
            }

            return ticksToUtc;
        }

        {
            var ticksToUtcResult = new DateTimeOffset(ticks, TimeSpan.Zero);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.TicksToUtc:359", LogSeconds,
                    $"ReportSnapshotCodec.TicksToUtc: returns {ticksToUtcResult} (line 359)");
            }

            return ticksToUtcResult;
        }
    }

    private static int ClampCount(int value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ClampCount", LogSeconds, $"ReportSnapshotCodec.ClampCount(value={value}" +
                                                                       $")");
        }

        {
            int max = Math.Max(0, value);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.ClampCount:365", LogSeconds,
                    $"ReportSnapshotCodec.ClampCount: returns {max} (line 365)");
            }

            return max;
        }
    }

    private static double ClampDamage(double value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportSnapshotCodec.ClampDamage", LogSeconds, $"ReportSnapshotCodec.ClampDamage(value=" +
                                                                        $"{value})");
        }

        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.ClampDamage:372", LogSeconds,
                    $"ReportSnapshotCodec.ClampDamage: returns 0.0 (line 372) - inputs (value={value})");
            }

            return 0.0;
        }

        {
            double clampDamage = value;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportSnapshotCodec.ClampDamage:374", LogSeconds,
                    $"ReportSnapshotCodec.ClampDamage: returns {clampDamage} (line 374)");
            }

            return clampDamage;
        }
    }
}
