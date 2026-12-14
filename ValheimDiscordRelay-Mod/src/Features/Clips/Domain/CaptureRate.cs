// CaptureRate.cs - How fast the footage of one clip was really captured, compared with the frame rate the ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.Clips.Domain;

/// <summary>
///     How fast the footage of one clip was really captured, compared with the frame rate the player asked for.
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
internal readonly struct CaptureRate
{
    internal CaptureRate(int frameCount, double spanSeconds, int targetFps)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("CaptureRate.CaptureRate", 2d,
                $"CaptureRate.CaptureRate(frameCount={frameCount}, spanSeconds={spanSeconds}, targetFps={targetFps})");
        }

        FrameCount = Math.Max(0, frameCount);
        SpanSeconds = Math.Max(0d, spanSeconds);
        TargetFps = targetFps;
    }

    /// <summary>How many frames the clip holds.</summary>
    internal int FrameCount { get; }

    /// <summary>Time between the first and the last frame, in seconds (0 for fewer than two frames).</summary>
    internal double SpanSeconds { get; }

    /// <summary>The frame rate the player configured.</summary>
    internal int TargetFps { get; }

    /// <summary>Frames per second the capture really delivered (0 when it cannot be measured).</summary>
    internal double EffectiveFps => FrameCount > 1 && SpanSeconds > 0d ? (FrameCount - 1) / SpanSeconds : 0d;

    /// <summary>The effective rate as a share of the target (1 = the target was met).</summary>
    internal double ShareOfTarget => TargetFps > 0 ? EffectiveFps / TargetFps : 0d;

    public override string ToString()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("CaptureRate.ToString", 2d,
                $"CaptureRate.ToString: {FrameCount} frame(s) over {SpanSeconds} s");
        }

        return string.Format(
            CultureInfo.InvariantCulture,
            "{0} frames over {1:0.00} s = {2:0.0} fps (target {3} fps)",
            FrameCount,
            SpanSeconds,
            EffectiveFps,
            TargetFps);
    }
}
