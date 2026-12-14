// ClientCaptureService.FrameDurations.cs - Frame timing of a recorded clip: how long each frame is shown, and how fast
// the ...

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using static System.FormattableString;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Frame timing of a recorded clip: how long each frame is shown, and how fast the footage was really captured. The
///     numbers come from the pure <see cref="FrameTiming" />; this part reads the frames' capture times and writes the
///     log.
/// </summary>
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService
{
    private const int Number22 = 2;

    /// <summary>
    ///     Largest difference, in seconds, between the footage a clip was meant to hold and what the buffer delivered.
    /// </summary>
    private const double FootageLengthToleranceSeconds = 1.0;

    /// <summary>
    ///     The playback report of the video that was planned last, or null before the first one. Read by the in-game
    ///     test hooks; set and read on the main thread.
    /// </summary>
    internal static PlaybackReport? LastPlaybackReport { get; private set; }

    /// <summary>
    ///     Works out how long each selected frame is shown and reports how fast the footage was captured. The capture
    ///     rate is usually below the configured frame rate (it depends on the PC and on what the game is doing), so a
    ///     clip must not assume that every frame is 1/fps apart.
    /// </summary>
    /// <param name="label">Which video this is (Death, Boss or Clip), for the log lines.</param>
    /// <param name="selected">The frames of the clip, oldest first.</param>
    /// <param name="targetFps">The configured frame rate.</param>
    /// <param name="windowSeconds">The length of footage the clip was meant to hold (pre + post duration).</param>
    /// <returns>One duration in milliseconds per frame, in the order of <paramref name="selected" />.</returns>
    private static int[] PlanFrameDurations(string label, IReadOnlyList<FrameEntry> selected, int targetFps,
        float windowSeconds)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.PlanFrameDurations", Number2,
                $"ClientCaptureService.PlanFrameDurations(label={label}, selected={selected}, targetFps={targetFps}, " +
                $"windowSeconds={windowSeconds})");
        }

        int count = selected.Count;
        RelayDiagnostics.Debug(Invariant(
            $"[{label}] Planning durations: frames={count}, targetFps={targetFps}, footage={windowSeconds:0.00} s."));

        float[] captureTimes = new float[count];
        for (int i = 0; i < count; i++)
        {
            captureTimes[i] = selected[i].Time;
        }

        int[] durations = FrameTiming.ComputeDurationsMs(captureTimes, targetFps);
        if (count < Number22)
        {
            RelayDiagnostics.Debug(
                $"[{label}] Too few frames to measure the capture rate; each frame keeps its default duration.");
            {
                int[] planFrameDurations = durations;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.PlanFrameDurations:47", Number2,
                        $"ClientCaptureService.PlanFrameDurations: returns {planFrameDurations} (line 47)");
                }

                return planFrameDurations;
            }
        }

        CaptureRate rate = FrameTiming.MeasureRate(captureTimes, targetFps);
        long playbackMs = SumMilliseconds(durations);
        LastPlaybackReport = new PlaybackReport(rate, playbackMs);

        RelayDiagnostics.Info(Invariant(
            $"[{label}] Captured {rate}; plays {playbackMs / 1000d:0.00} s, span {rate.SpanSeconds:0.00} s."));

        RelayDiagnostics.Check($"{label} capture rate", rate.EffectiveFps, targetFps,
            targetFps * FrameTiming.CaptureRateTolerance, "fps");
        RelayDiagnostics.Check($"{label} footage length", rate.SpanSeconds, windowSeconds,
            FootageLengthToleranceSeconds, "s");

        {
            int[] planFrameDurationsResult = durations;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.PlanFrameDurations:60", Number2,
                    $"ClientCaptureService.PlanFrameDurations: returns {planFrameDurationsResult} (line 60)");
            }

            return planFrameDurationsResult;
        }
    }

    /// <summary>
    ///     A frame that could not be written to disk is skipped; the frame before it is shown for its time instead, so
    ///     the clip keeps its real length.
    /// </summary>
    private static void GiveDurationToPreviousFrame(List<StagedFrame> staged, int durationMs)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.GiveDurationToPreviousFrame", Number2,
                $"ClientCaptureService.GiveDurationToPreviousFrame(staged={staged}, durationMs={durationMs})");
        }

        int last = staged.Count - 1;
        if (last < 0)
        {
            RelayDiagnostics.Debug(
                $"A skipped first frame ({durationMs} ms) has no frame before it; its time is lost.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.GiveDurationToPreviousFrame:74", Number2,
                        $"ClientCaptureService.GiveDurationToPreviousFrame: returns (line 74) - inputs " +
                        $"(staged={staged}, durationMs={durationMs})");
                }

                return;
            }
        }

        staged[last] = staged[last].WithAddedDuration(durationMs);
        RelayDiagnostics.Debug(
            $"A frame could not be staged; the frame before it now lasts {staged[last].DurationMs} ms.");
    }

    private static long SumMilliseconds(IReadOnlyList<int> durations)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SumMilliseconds", Number2,
                $"ClientCaptureService.SumMilliseconds(durations={durations})");
        }

        long total = 0;
        for (int i = 0; i < durations.Count; i++)
        {
            total += durations[i];
        }

        {
            long sumMilliseconds = total;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.SumMilliseconds:88", Number2,
                    $"ClientCaptureService.SumMilliseconds: returns {sumMilliseconds} (line 88)");
            }

            return sumMilliseconds;
        }
    }
}
