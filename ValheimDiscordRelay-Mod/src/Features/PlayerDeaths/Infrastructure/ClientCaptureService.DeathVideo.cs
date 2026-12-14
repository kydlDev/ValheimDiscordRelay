// ClientCaptureService.DeathVideo.cs - Turns the staged frames from a death into a WebP upload, with a text-only
// fallback

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Turns the staged frames from a death into a WebP upload, with a text-only fallback.
/// </summary>
[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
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
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService
{
    private IEnumerator FinishDeathRecording()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishDeathRecording", Number2,
                $"ClientCaptureService.FinishDeathRecording: death at {_deathTime}, post " +
                $"duration {ClientConfig.DeathVideoPostDuration.Value} s");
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

            start = _deathTime - Mathf.Clamp(ClientConfig.DeathVideoPreDuration.Value, Number22, 4);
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
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StageDeathFrames", Number2,
                $"ClientCaptureService.StageDeathFrames(frames={frames}, durationsMs={durationsMs}, " +
                $"directoryPrefix={directoryPrefix})");
        }

        if (durationsMs == null || durationsMs.Count != frames.Count)
        {
            throw new ArgumentException(
                $"Every frame needs a duration: {frames.Count} " +
                $"frames, {(durationsMs == null ? 0 : durationsMs.Count)} durations.",
                nameof(durationsMs));
        }

        var staged = new List<StagedFrame>(frames.Count);
        string stagingDirectory = Path.Combine(
            _encodingRootDirectory,
            "DeathEncoding",
            directoryPrefix + DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff"));

        try
        {
            Directory.CreateDirectory(stagingDirectory);

            for (int i = 0; i < frames.Count; i++)
            {
                if (QuitRequested)
                {
                    DebugLog("Frame staging stopped: the game is quitting.");
                    break;
                }

                string destination = Path.Combine(
                    stagingDirectory,
                    "frame-" + i.ToString("D5") + ".jpg");

                try
                {
                    byte[] data = frames[i].Data;
                    if (data == null || data.Length == 0)
                    {
                        RelayDiagnostics.Error("Buffered death frame was empty; skipping.");
                        DebugLog("ERROR: Buffered death frame was empty; skipping.");
                        GiveDurationToPreviousFrame(staged, durationsMs[i]);
                        continue;
                    }

                    File.WriteAllBytes(destination, data);
                    staged.Add(new StagedFrame(destination, durationsMs[i]));
                }
                catch (Exception ex)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"ClientCaptureService.DeathVideo.126: caught {ex.GetType().FullName}: {ex.Message}");
                    }

                    RelayDiagnostics.Error("Could not stage death frame '" + destination + "'.", ex);
                    DebugLog("ERROR: Could not stage death frame '" + destination + "': " + ex);
                    GiveDurationToPreviousFrame(staged, durationsMs[i]);
                }
            }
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

        {
            List<StagedFrame> stageDeathFrames = staged;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.StageDeathFrames:139", Number2,
                    $"ClientCaptureService.StageDeathFrames: returns {stageDeathFrames} (line 139)");
            }

            return stageDeathFrames;
        }
    }

    private void ProcessDeathVideo(string player, string deathMessage, List<StagedFrame> frames)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ProcessDeathVideo", Number2,
                $"ClientCaptureService.ProcessDeathVideo(player={player}, deathMessage={deathMessage}, " +
                $"frames={frames})");
        }

        DebugLog("Beginning WebP processing. Player='" + player + "', Message='" + deathMessage +
                 "', Frames=" + (frames == null ? 0 : frames.Count) + ".");

        if (frames == null || frames.Count == 0)
        {
            SendDeathMessageOnlyOnce(player, deathMessage);
            _deathProcessing = false;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.ProcessDeathVideo:152", Number2,
                        $"ClientCaptureService.ProcessDeathVideo: returns (line 152) - inputs (player={player}, " +
                        $"deathMessage={deathMessage}, frames={frames})");
                }

                return;
            }
        }

        frames.Sort(StagedFrame.CompareByFilePath);

        string outputDirectory = frames.Count > 0 ? Path.GetDirectoryName(frames[0].FilePath) : null;
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = _encodingRootDirectory;
        }

        // The file on disk gets a fixed name. The player's name can hold characters a path cannot (a "/" would even
        // move the file out of the staging folder), and the path is handed to the encoder on its command line. The name
        // Discord shows for the attachment is built from the player's name separately, with the unusable characters
        // replaced.
        string stamp = DateTime.UtcNow.ToString("HHmmss");
        string attachmentName = ClientTextUtils.SafeFileNamePart(player, "player", 40) + "-death-" + stamp + ".webp";
        string output = null;

        try
        {
            output = Path.Combine(outputDirectory, "death-" + stamp + ".webp");

            if (QuitRequested)
            {
                DebugLog("Death video skipped: the game is quitting.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.ProcessDeathVideo:175", Number2,
                            $"ClientCaptureService.ProcessDeathVideo: returns (line 175) - inputs (player={player}, " +
                            $"deathMessage={deathMessage}, frames={frames})");
                    }

                    return;
                }
            }

            if (!WebPTool.IsAvailable())
            {
                throw new InvalidOperationException("Embedded WebP encoder is not available. " + WebPTool.GetStatus());
            }

            string deathText = deathMessage;
            bool uploaded = false;

            int[] qualities = new[] { 80, 65, 50, 35 };
            int[] methods = new[] { 6, 5, 4, 3 };

            for (int i = 0; i < qualities.Length && !uploaded; i++)
            {
                if (QuitRequested)
                {
                    break;
                }

                DebugLog("WebP attempt " + (i + 1) + "/4: quality=" + qualities[i] + ", method=" + methods[i] + ".");
                SafeDelete(output);

                if (!WebPTool.EncodeAnimation(frames, output, qualities[i], methods[i]))
                {
                    DebugLog("WebP attempt " + (i + 1) + " failed during encoding.");
                    continue;
                }

                if (!File.Exists(output))
                {
                    DebugLog("WebP attempt " + (i + 1) + " reported success but output file was missing.");
                    continue;
                }

                long size = new FileInfo(output).Length;
                DebugLog("WebP attempt " + (i + 1) + " produced " + size + " bytes.");

                if (size > 20L * 1024L * 1024L)
                {
                    DebugLog("WebP attempt " + (i + 1) + " exceeded 20 MiB and was rejected.");
                    continue;
                }

                bool tooLarge;
                byte[] fileBytes = File.ReadAllBytes(output);
                string deathHook = ClientConfig.DeathVideoWebhookUrl.Value.Trim();
                string deathUser = ClientTextUtils.SanitizeUsername(player);

                if (UploadWithRetry(
                        () => SendWebhookFile(deathHook, deathUser, attachmentName, "image/webp", fileBytes, deathText),
                        out tooLarge))
                {
                    uploaded = true;
                    Interlocked.Exchange(ref _deathDelivery, 1);
                    DebugLog("Death WebP uploaded successfully.");
                }
                else if (tooLarge)
                {
                    DebugLog("Death WebP attempt " + (i + 1) + " was too large for Discord; trying a smaller encode.");
                }
                else
                {
                    DebugLog("Death WebP upload failed; not re-encoding (the file was not the problem).");
                    break;
                }
            }

            SafeDelete(output);

            if (!uploaded)
            {
                if (QuitRequested)
                {
                    // The quit handler sends the death message (with the note that the player quit).
                    DebugLog("Death video abandoned: the game is quitting.");
                }
                else
                {
                    DebugLog("All WebP attempts failed; sending text-only death message.");
                    SendDeathMessageOnlyOnce(player, deathMessage);
                }
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.DeathVideo.259: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Death WebP processing failed.", ex);
            SafeDelete(output);
            SendDeathMessageOnlyOnce(player, deathMessage);
        }
        finally
        {
            foreach (StagedFrame frame in frames)
            {
                SafeDelete(frame.FilePath);
            }

            try
            {
                if (frames.Count > 0)
                {
                    string stagingDirectory = Path.GetDirectoryName(frames[0].FilePath);
                    if (!string.IsNullOrWhiteSpace(stagingDirectory) &&
                        Directory.Exists(stagingDirectory) &&
                        !string.IsNullOrWhiteSpace(_encodingRootDirectory) &&
                        stagingDirectory.IndexOf(Path.Combine(_encodingRootDirectory, "DeathEncoding"),
                            StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        Directory.Delete(stagingDirectory, true);
                    }
                }
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ClientCaptureService.DeathVideo.285: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Could not remove temporary death encoding directory.", ex);
            }

            _deathProcessing = false;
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
            ModLog.Every("ClientCaptureService.SendDeathMessageOnlyOnce", Number2,
                $"ClientCaptureService.SendDeathMessageOnlyOnce(player={player}, deathMessage={deathMessage})");
        }

        if (QuitRequested)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.SendDeathMessageOnlyOnce:298", Number2,
                    $"ClientCaptureService.SendDeathMessageOnlyOnce: returns (line 298) - inputs (player={player}, " +
                    $"deathMessage={deathMessage})");
            }

            return;
        }

        if (Interlocked.CompareExchange(ref _deathDelivery, 1, 0) != 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.SendDeathMessageOnlyOnce:301", Number2,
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
            ModLog.Every("ClientCaptureService.SendDeathMessageOnly", Number2,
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
                        ModLog.Every("ClientCaptureService.SendDeathMessageOnly:315", Number2,
                            $"ClientCaptureService.SendDeathMessageOnly: returns (line 315) - inputs " +
                            $"(player={player}, deathMessage={deathMessage})");
                    }

                    return;
                }
            }

            string content = deathMessage;
            SendWebhookJson(
                url,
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
