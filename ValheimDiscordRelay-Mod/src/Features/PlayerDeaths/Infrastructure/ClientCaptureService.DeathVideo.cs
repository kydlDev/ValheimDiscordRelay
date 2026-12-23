// ClientCaptureService.DeathVideo.cs - Turns the staged frames from a death into a WebP upload, with a text-only
// fallback

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Turns the staged frames from a death into a WebP upload, with a text-only fallback.
/// </summary>
internal sealed partial class ClientCaptureService
{
    private const int LongestDeathVideoSeconds = 4;

    private IEnumerator FinishDeathRecording()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishDeathRecording", LogSeconds,
                $"ClientCaptureService.FinishDeathRecording: death at {_deathTime}, post duration " +
                $"{ClientConfig.DeathVideoPostDuration.Value} s");
        }

        float postEnd = _deathTime + Mathf.Clamp(ClientConfig.DeathVideoPostDuration.Value, 2, 4);

        while (Time.unscaledTime < postEnd)
        {
            yield return null;
        }

        _deathRecording = false;
        _deathProcessing = true;

        string player;
        string deathMessage;
        float start;
        var selected = new List<FrameEntry>();

        lock (_sync)
        {
            player = _deathPlayer;
            deathMessage = _deathMessage;

            start = _deathTime - Mathf.Clamp(ClientConfig.DeathVideoPreDuration.Value,
                ShortestDeathVideoSeconds, LongestDeathVideoSeconds);
            float end = postEnd;

            // Copy, never remove: the rolling buffer keeps running and a boss clip may need the very same frames
            // (FrameEntry bytes are immutable after capture, so sharing the references costs no memory). The normal
            // rolling prune drops them once they are old enough.
            for (int i = 0; i < _frames.Count; i++)
            {
                FrameEntry frame = _frames[i];
                if (frame.Time >= start && frame.Time <= end)
                {
                    selected.Add(frame);
                }
            }

            selected.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        DebugLog("Death capture complete. Selected " + selected.Count + " frames.");

        // Read here, on the main thread, like everything else the worker needs.
        int targetFps = Mathf.Clamp(ClientConfig.DeathVideoFps.Value, 20, 30);
        int[] durations = PlanFrameDurations("Death", selected, targetFps, postEnd - start);

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                List<StagedFrame> stagedFrames = StageDeathFrames(selected, durations);
                DebugLog("Death frame staging complete. Staged " + stagedFrames.Count + " of " + selected.Count +
                         " frames.");
                ProcessDeathVideo(player, deathMessage, stagedFrames);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ClientCaptureService.DeathVideo.68: caught {ex.GetType().FullName}: {ex.Message}");
                }

                // Safety net: an exception on this thread-pool thread would otherwise leave _deathProcessing on for
                // good, which blocks every later death video and makes the quit logic wait for nothing.
                RelayDiagnostics.Error("Death video processing failed unexpectedly.", ex);
                SendDeathMessageOnlyOnce(player, deathMessage);
                _deathProcessing = false;
            }
        });
    }

    private List<StagedFrame> StageDeathFrames(List<FrameEntry> frames, IReadOnlyList<int> durationsMs,
        string directoryPrefix = "")
    {
        if (durationsMs == null || durationsMs.Count != frames.Count)
        {
            throw new ArgumentException(
                $"Every frame needs a duration: {frames.Count} frames, " +
                $"{(durationsMs == null ? 0 : durationsMs.Count)} durations.",
                nameof(durationsMs));
        }

        var staged = new List<StagedFrame>(frames.Count);
        string stagingDirectory = Path.Combine(
            _encodingRootDirectory,
            "DeathEncoding",
            directoryPrefix + KyClock.UtcNow.ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture));

        try
        {
            Directory.CreateDirectory(stagingDirectory);
            StageFramesInto(stagingDirectory, frames, durationsMs, staged);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.DeathVideo.135: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not create death-frame staging directory.", ex);
            DebugLog("ERROR: Could not create death-frame staging directory: " + ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StageDeathFrames:139", LogSeconds,
                $"ClientCaptureService.StageDeathFrames: returns {staged.Count} of {frames.Count} frames (line 139)");
        }

        return staged;
    }

    /// <summary>Writes the frames one by one into the directory; stops early when the game is quitting.</summary>
    private void StageFramesInto(string stagingDirectory, List<FrameEntry> frames, IReadOnlyList<int> durationsMs,
        List<StagedFrame> staged)
    {
        bool stopped = false;
        for (int i = 0; !stopped && i < frames.Count; i++)
        {
            if (QuitRequested)
            {
                DebugLog("Frame staging stopped: the game is quitting.");
                stopped = true;
            }
            else
            {
                StageFrame(stagingDirectory, frames[i], durationsMs[i], i, staged);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StageFramesInto", LogSeconds,
                $"ClientCaptureService.StageFramesInto: staged={staged.Count}, frames={frames.Count}, " +
                $"stopped={stopped}");
        }
    }

    private void StageFrame(string stagingDirectory, FrameEntry frame, int durationMs, int index,
        List<StagedFrame> staged)
    {
        string destination = Path.Combine(
            stagingDirectory,
            "frame-" + index.ToString("D5", CultureInfo.InvariantCulture) + ".jpg");

        try
        {
            byte[] data = frame.Data;
            if (data == null || data.Length == 0)
            {
                RelayDiagnostics.Error("Buffered death frame was empty; skipping.");
                DebugLog("ERROR: Buffered death frame was empty; skipping.");
                GiveDurationToPreviousFrame(staged, durationMs);
            }
            else
            {
                File.WriteAllBytes(destination, data);
                staged.Add(new StagedFrame(destination, durationMs));
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.DeathVideo.126: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not stage death frame '" + destination + "'.", ex);
            DebugLog("ERROR: Could not stage death frame '" + destination + "': " + ex);
            GiveDurationToPreviousFrame(staged, durationMs);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StageFrame", LogSeconds,
                $"ClientCaptureService.StageFrame: index={index}, staged={staged.Count}, destination={destination}");
        }
    }

    /// <summary>
    ///     Sends the text-only death message unless it was already delivered, or the game is quitting (in which case
    ///     the quit handler sends it, with the quit note, so it is never posted twice).
    /// </summary>
    private void SendDeathMessageOnlyOnce(string player, string deathMessage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendDeathMessageOnlyOnce", LogSeconds,
                $"ClientCaptureService.SendDeathMessageOnlyOnce(player={player}, deathMessage={deathMessage})");
        }

        if (QuitRequested)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.SendDeathMessageOnlyOnce:298", LogSeconds,
                    $"ClientCaptureService.SendDeathMessageOnlyOnce: returns (line 298) - inputs (player={player}, " +
                    $"deathMessage={deathMessage})");
            }

            return;
        }

        if (Interlocked.CompareExchange(ref _deathDelivery, 1, 0) != 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.SendDeathMessageOnlyOnce:301", LogSeconds,
                    $"ClientCaptureService.SendDeathMessageOnlyOnce: returns (line 301) - inputs (player={player}, " +
                    $"deathMessage={deathMessage})");
            }

            return;
        }

        SendDeathMessageOnly(player, deathMessage);
    }

    private void SendDeathMessageOnly(string player, string deathMessage)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendDeathMessageOnly", LogSeconds,
                $"ClientCaptureService.SendDeathMessageOnly(player={player}, deathMessage={deathMessage})");
        }

        try
        {
            string url = ClientConfig.DeathVideoWebhookUrl.Value.Trim();
            if (url.Length == 0)
            {
                RelayDiagnostics.Debug("[Death] No death webhook is set; the death message is not sent.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.SendDeathMessageOnly:315", LogSeconds,
                            $"ClientCaptureService.SendDeathMessageOnly: returns (line 315) - inputs " +
                            $"(player={player}, deathMessage={deathMessage})");
                    }

                    return;
                }
            }

            string content = deathMessage;
            SendWebhookJson(
                new Uri(url),
                ClientTextUtils.SanitizeUsername(player),
                content);
            RelayDiagnostics.Info("[Death] Death message sent to the death webhook.");
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.DeathVideo.330: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not send death message.", ex);
        }
    }
}
