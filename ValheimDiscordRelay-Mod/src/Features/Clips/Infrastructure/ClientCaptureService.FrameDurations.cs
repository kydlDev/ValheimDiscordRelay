// ClientCaptureService.FrameDurations.cs - Frame timing of a recorded clip: how long each frame is shown, and how fast
// the ...

using System.Collections.Generic;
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
internal sealed partial class ClientCaptureService
{
    private const int FewestFrames = 2;
    private const int ShortestDeathVideoSeconds = 2;

    /// <summary>
    ///     Largest difference, in seconds, between the footage a clip was meant to hold and what the buffer delivered.
    /// </summary>
    private const double FootageLengthToleranceSeconds = 1.0;

    private const double MillisecondsPerSecond = 1000d;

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
            ModLog.Every("ClientCaptureService.PlanFrameDurations", LogSeconds,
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
        if (count < FewestFrames)
        {
            RelayDiagnostics.Debug(
                $"[{label}] Too few frames to measure the capture rate; each frame keeps its default duration.");
            {
                int[] planFrameDurations = durations;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.PlanFrameDurations:47", LogSeconds,
                        $"ClientCaptureService.PlanFrameDurations: returns {planFrameDurations} (line 47)");
                }

                return planFrameDurations;
            }
        }

        CaptureRate rate = FrameTiming.MeasureRate(captureTimes, targetFps);
        long playbackMs = SumMilliseconds(durations);
        LastPlaybackReport = new PlaybackReport(rate, playbackMs);

        double playbackSeconds = playbackMs / MillisecondsPerSecond;
        RelayDiagnostics.Info(Invariant(
            $"[{label}] Captured {rate}; plays {playbackSeconds:0.00} s, span {rate.SpanSeconds:0.00} s."));

        RelayDiagnostics.Check($"{label} capture rate", rate.EffectiveFps, targetFps,
            targetFps * FrameTiming.CaptureRateTolerance, "fps");
        RelayDiagnostics.Check($"{label} footage length", rate.SpanSeconds, windowSeconds,
            FootageLengthToleranceSeconds, "s");

        {
            int[] planFrameDurationsResult = durations;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.PlanFrameDurations:60", LogSeconds,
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
            ModLog.Every("ClientCaptureService.GiveDurationToPreviousFrame", LogSeconds,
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
                    ModLog.Every("ClientCaptureService.GiveDurationToPreviousFrame:74", LogSeconds,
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
            ModLog.Every("ClientCaptureService.SumMilliseconds", LogSeconds,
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
                ModLog.Every("ClientCaptureService.SumMilliseconds:88", LogSeconds,
                    $"ClientCaptureService.SumMilliseconds: returns {sumMilliseconds} (line 88)");
            }

            return sumMilliseconds;
        }
    }
}
