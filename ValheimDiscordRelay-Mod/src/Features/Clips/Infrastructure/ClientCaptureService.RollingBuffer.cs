// ClientCaptureService.RollingBuffer.cs - The in-memory rolling pre/post-death frame buffer

using System;
using System.Collections;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     The in-memory rolling pre/post-death frame buffer.
/// </summary>
internal sealed partial class ClientCaptureService
{
    /// <summary>
    ///     How much footage the buffer keeps behind "now" while nothing is being recorded: 4 seconds, the largest
    ///     allowed Pre Duration of the death, boss and clip videos, plus a 0.1 s margin. Nothing older is ever kept, so
    ///     no video can reach further back than this. (While a death, boss or clip video waits for its post part,
    ///     pruning is paused and the buffer grows by that part; the next frame after it prunes back to this size.)
    /// </summary>
    private const float RollingBufferSeconds = 4.1f;

    private readonly List<FrameEntry> _frames = new();

    private IEnumerator CaptureRollingFrame()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEntry.CaptureRollingFrame", LogSeconds,
                $"FrameEntry.CaptureRollingFrame: _clipRecording={_clipRecording}");
        }

        // Tick has already counted this capture as in flight; it is released exactly once, when it delivers or fails.
        Action release = CreateSlotRelease(_rollingScheduler);
        yield return new WaitForEndOfFrame();

        int width;
        int height;
        ClientConfig.TryGetDeathResolution(out width, out height);

        float capturedAt = Time.unscaledTime;

        // Capture never stops (see Tick); only pruning is paused, and only while a clip is still waiting for its
        // post-death frames. Once a clip has copied its window, processing/upload no longer touches the buffer. The
        // boss video and the manual clips are cut from this same buffer (see ClientCaptureService.BossVideo.cs and
        // ClientCaptureService.Clip.cs).
        bool pruneAfterCapture = !_deathRecording && !_bossRecording && !_clipRecording;

        _capturePipeline.CaptureAsync(
            width,
            height,
            (rgb24, w, h) => OnRollingFrameCaptured(rgb24, w, h, capturedAt, pruneAfterCapture, release),
            release);
    }

    /// <summary>
    ///     Has a captured frame encoded to JPEG in the background and appended to the rolling buffer.
    /// </summary>
    /// <param name="rgb24">Raw RGB24 pixel bytes for the captured frame.</param>
    /// <param name="width">Frame width in pixels.</param>
    /// <param name="height">Frame height in pixels.</param>
    /// <param name="capturedAt">Unscaled time at which the frame was captured.</param>
    /// <param name="pruneAfterCapture">Whether to prune old frames after appending this one.</param>
    /// <param name="release">
    ///     Frees the capture slot this frame used; called whether or not the frame could be stored.
    /// </param>
    private void OnRollingFrameCaptured(byte[] rgb24, int width, int height, float capturedAt, bool pruneAfterCapture,
        Action release)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEntry.OnRollingFrameCaptured", LogSeconds,
                $"FrameEntry.OnRollingFrameCaptured(rgb24={rgb24}, width={width}, height={height}, " +
                $"capturedAt={capturedAt}, pruneAfterCapture={pruneAfterCapture}, release={release})");
        }

        float pruneCutoff = capturedAt - RollingBufferSeconds;

        FrameEncoder.QueueJpeg(rgb24, width, height,
            jpg => StoreRollingFrame(jpg, capturedAt, pruneAfterCapture, pruneCutoff), release);
    }

    /// <summary>
    ///     Worker thread. Frames can finish out of order, which is why everything that reads the buffer sorts by time.
    /// </summary>
    private void StoreRollingFrame(byte[] jpg, float capturedAt, bool pruneAfterCapture, float pruneCutoff)
    {
        lock (_sync)
        {
            _frames.Add(new FrameEntry
            {
                Data = jpg,
                Time = capturedAt
            });

            if (pruneAfterCapture)
            {
                PruneRollingFramesLocked(pruneCutoff);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StoreRollingFrame", LogSeconds,
                $"ClientCaptureService.StoreRollingFrame: bytes={jpg.Length}, capturedAt={capturedAt}");
        }
    }

    private void PruneRollingFramesLocked(float cutoff)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEntry.PruneRollingFramesLocked", LogSeconds,
                $"FrameEntry.PruneRollingFramesLocked(cutoff={cutoff})");
        }

        for (int i = _frames.Count - 1; i >= 0; i--)
        {
            if (_frames[i].Time < cutoff)
            {
                _frames.RemoveAt(i);
            }
        }
    }

    /// <summary>
    ///     One buffered frame, held in memory rather than written to disk continuously.
    /// </summary>
    private sealed class FrameEntry
    {
        internal byte[] Data;
        internal float Time;
    }
}
