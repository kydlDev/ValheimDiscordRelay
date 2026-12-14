// PlaybackReport.cs - What a recorded video will look like when played: how fast its footage was captured, ...

using System;
using System.Diagnostics.CodeAnalysis;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.Clips.Domain;

/// <summary>
///     What a recorded video will look like when played: how fast its footage was captured, and how long it plays
///     compared with how long the footage really lasted. Pure logic: no game or engine types, unit tested.
/// </summary>
[SuppressMessage("Major Code Smell", "S3898:Value types should implement \"IEquatable<T>\"",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal readonly struct PlaybackReport
{
    /// <summary>
    ///     Creates a report.
    /// </summary>
    /// <param name="rate">How fast the footage was captured.</param>
    /// <param name="playbackMs">How long the finished video plays, in milliseconds.</param>
    internal PlaybackReport(CaptureRate rate, long playbackMs)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("PlaybackReport.PlaybackReport", 2d,
                $"PlaybackReport.PlaybackReport(rate={rate}, playbackMs={playbackMs})");
        }

        Rate = rate;
        PlaybackMs = playbackMs;
    }

    /// <summary>How fast the footage was captured.</summary>
    internal CaptureRate Rate { get; }

    /// <summary>How long the finished video plays, in milliseconds.</summary>
    internal long PlaybackMs { get; }

    /// <summary>
    ///     Playing time divided by the length of the footage. 1 means the video plays in real time, below 1 means it
    ///     plays too fast. 0 when the footage has no length.
    /// </summary>
    internal double PlaybackToFootageRatio => Rate.SpanSeconds <= 0d ? 0d : PlaybackMs / 1000d / Rate.SpanSeconds;

    /// <summary>
    ///     True when the video plays in real time, give or take a share of its length.
    /// </summary>
    /// <param name="tolerance">
    ///     The allowed difference as a share of the footage length, for example 0.1 for 10 %.
    /// </param>
    /// <returns>True when the playing time is within the tolerance of the footage length.</returns>
    internal bool PlaysInRealTime(double tolerance)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"PlaybackReport.PlaysInRealTime(tolerance={tolerance})");
        }

        double ratio = PlaybackToFootageRatio;
        {
            bool playsInRealTime = ratio > 0d && Math.Abs(ratio - 1d) <= tolerance;
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"PlaybackReport.PlaysInRealTime: returns {playsInRealTime} (line 45)");
            }

            return playsInRealTime;
        }
    }

    /// <summary>
    ///     True when at least the given share of the configured frame rate was really captured.
    /// </summary>
    /// <param name="minimumShare">The smallest accepted share of the configured rate, for example 0.75.</param>
    /// <returns>True when the captured rate is high enough.</returns>
    internal bool CapturedAtLeast(double minimumShare)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"PlaybackReport.CapturedAtLeast(minimumShare={minimumShare})");
        }

        {
            bool capturedAtLeast = Rate.ShareOfTarget >= minimumShare;
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"PlaybackReport.CapturedAtLeast: returns {capturedAtLeast} (line 56)");
            }

            return capturedAtLeast;
        }
    }
}
