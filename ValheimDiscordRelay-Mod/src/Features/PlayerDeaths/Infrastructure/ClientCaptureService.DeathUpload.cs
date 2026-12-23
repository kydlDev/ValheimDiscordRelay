// ClientCaptureService.DeathUpload.cs - the encode-and-upload steps of a death video (class split: no class over
// 500 lines)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     The encode-and-upload steps of a death video, with a text-only fallback.
/// </summary>
internal sealed partial class ClientCaptureService
{
    private const int MaxPlayerInFileName = 40;

    private const long MaxDeathWebpBytes = 20L * 1024L * 1024L;

    private void ProcessDeathVideo(string player, string deathMessage, List<StagedFrame> frames)
    {
        DebugLog("Beginning WebP processing. Player='" + player + "', Message='" + deathMessage +
                 "', Frames=" + (frames == null ? 0 : frames.Count) + ".");

        if (frames == null || frames.Count == 0)
        {
            SendDeathMessageOnlyOnce(player, deathMessage);
            _deathProcessing = false;
        }
        else
        {
            frames.Sort(StagedFrame.CompareByFilePath);
            EncodeAndUpload(player, deathMessage, frames);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ProcessDeathVideo:152", LogSeconds,
                $"ClientCaptureService.ProcessDeathVideo: done (line 152) - inputs (player={player}, " +
                $"frames={(frames == null ? 0 : frames.Count)})");
        }
    }

    private void EncodeAndUpload(string player, string deathMessage, List<StagedFrame> frames)
    {
        string outputDirectory = Path.GetDirectoryName(frames[0].FilePath);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = _encodingRootDirectory;
        }

        // The file on disk gets a fixed name. The player's name can hold characters a path cannot (a "/" would even
        // move the file out of the staging folder), and the path is handed to the encoder on its command line. The name
        // Discord shows for the attachment is built from the player's name separately, with the unusable characters
        // replaced.
        string stamp = KyClock.UtcNow.ToString("HHmmss", CultureInfo.InvariantCulture);
        var job = new DeathUpload();
        job.Player = player;
        job.DeathText = deathMessage;
        job.Frames = frames;
        job.AttachmentName = ClientTextUtils.SafeFileNamePart(player, "player", MaxPlayerInFileName) + "-death-" +
                             stamp + ".webp";

        try
        {
            job.Output = Path.Combine(outputDirectory, "death-" + stamp + ".webp");

            if (QuitRequested)
            {
                DebugLog("Death video skipped: the game is quitting.");
            }
            else
            {
                UploadDeathVideo(job);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.DeathVideo.259: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Death WebP processing failed.", ex);
            SafeDelete(job.Output);
            SendDeathMessageOnlyOnce(player, deathMessage);
        }
        finally
        {
            CleanUpStaging(frames);
            _deathProcessing = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeAndUpload", LogSeconds,
                $"ClientCaptureService.EncodeAndUpload: output={job.Output}, frames={frames.Count}");
        }
    }

    /// <summary>Encodes and uploads with falling quality; a text-only message is the fallback.</summary>
    private void UploadDeathVideo(DeathUpload job)
    {
        if (!WebPTool.IsAvailable())
        {
            throw new InvalidOperationException("Embedded WebP encoder is not available. " + WebPTool.GetStatus());
        }

        int[] qualities = new[] { 80, 65, 50, 35 };
        int[] methods = new[] { 6, 5, 4, 3 };
        DeathAttempt outcome = DeathAttempt.TryNext;

        for (int i = 0; outcome == DeathAttempt.TryNext && i < qualities.Length; i++)
        {
            if (QuitRequested)
            {
                outcome = DeathAttempt.Stop;
            }
            else
            {
                outcome = TryDeathAttempt(job, i + 1, qualities[i], methods[i]);
            }
        }

        SafeDelete(job.Output);

        if (outcome != DeathAttempt.Uploaded)
        {
            SendFallbackDeathMessage(job);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadDeathVideo", LogSeconds,
                $"ClientCaptureService.UploadDeathVideo: outcome={outcome}, player={job.Player}");
        }
    }

    private void SendFallbackDeathMessage(DeathUpload job)
    {
        if (QuitRequested)
        {
            // The quit handler sends the death message (with the note that the player quit).
            DebugLog("Death video abandoned: the game is quitting.");
        }
        else
        {
            DebugLog("All WebP attempts failed; sending text-only death message.");
            SendDeathMessageOnlyOnce(job.Player, job.DeathText);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendFallbackDeathMessage", LogSeconds,
                $"ClientCaptureService.SendFallbackDeathMessage: player={job.Player}, quit={QuitRequested}");
        }
    }

    private DeathAttempt TryDeathAttempt(DeathUpload job, int attempt, int quality, int method)
    {
        DeathAttempt result = DeathAttempt.TryNext;
        DebugLog("WebP attempt " + attempt + "/4: quality=" + quality + ", method=" + method + ".");
        SafeDelete(job.Output);

        if (!WebPTool.EncodeAnimation(job.Frames, job.Output, quality, method))
        {
            DebugLog("WebP attempt " + attempt + " failed during encoding.");
        }
        else if (!File.Exists(job.Output))
        {
            DebugLog("WebP attempt " + attempt + " reported success but output file was missing.");
        }
        else
        {
            result = JudgeEncodedFile(job, attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.TryDeathAttempt", LogSeconds,
                $"ClientCaptureService.TryDeathAttempt: returns {result} (line 215) - attempt={attempt}, " +
                $"quality={quality}, method={method}");
        }

        return result;
    }

    private DeathAttempt JudgeEncodedFile(DeathUpload job, int attempt)
    {
        DeathAttempt result = DeathAttempt.TryNext;
        long size = new FileInfo(job.Output).Length;
        DebugLog("WebP attempt " + attempt + " produced " + size + " bytes.");

        if (size > MaxDeathWebpBytes)
        {
            DebugLog("WebP attempt " + attempt + " exceeded 20 MiB and was rejected.");
        }
        else
        {
            result = UploadEncodedFile(job, attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.JudgeEncodedFile", LogSeconds,
                $"ClientCaptureService.JudgeEncodedFile: returns {result} (line 240) - attempt={attempt}, size={size}");
        }

        return result;
    }

    private DeathAttempt UploadEncodedFile(DeathUpload job, int attempt)
    {
        bool tooLarge;
        byte[] fileBytes = File.ReadAllBytes(job.Output);
        string deathHook = ClientConfig.DeathVideoWebhookUrl.Value.Trim();
        string deathUser = ClientTextUtils.SanitizeUsername(job.Player);
        DeathAttempt result = DeathAttempt.Stop;

        if (UploadWithRetry(
                () => SendWebhookFile(WebhookUri(deathHook), deathUser, job.AttachmentName, "image/webp", fileBytes,
                    job.DeathText),
                out tooLarge))
        {
            result = DeathAttempt.Uploaded;
            Interlocked.Exchange(ref _deathDelivery, 1);
            DebugLog("Death WebP uploaded successfully.");
        }
        else if (tooLarge)
        {
            result = DeathAttempt.TryNext;
            DebugLog("Death WebP attempt " + attempt + " was too large for Discord; trying a smaller encode.");
        }
        else
        {
            DebugLog("Death WebP upload failed; not re-encoding (the file was not the problem).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadEncodedFile", LogSeconds,
                $"ClientCaptureService.UploadEncodedFile: returns {result} (line 262) - attempt={attempt}, " +
                $"bytes={fileBytes.Length}");
        }

        return result;
    }

    /// <summary>Deletes the staged frames and, when it is the death-encoding staging folder, that folder.</summary>
    private void CleanUpStaging(List<StagedFrame> frames)
    {
        foreach (StagedFrame frame in frames)
        {
            SafeDelete(frame.FilePath);
        }

        try
        {
            string stagingDirectory = Path.GetDirectoryName(frames[0].FilePath);
            if (IsOwnStagingDirectory(stagingDirectory))
            {
                Directory.Delete(stagingDirectory, true);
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CleanUpStaging", LogSeconds,
                $"ClientCaptureService.CleanUpStaging: frames={frames.Count}");
        }
    }

    private bool IsOwnStagingDirectory(string stagingDirectory)
    {
        bool exists = !string.IsNullOrWhiteSpace(stagingDirectory) && Directory.Exists(stagingDirectory);
        bool own = exists && !string.IsNullOrWhiteSpace(_encodingRootDirectory) &&
                   stagingDirectory.IndexOf(Path.Combine(_encodingRootDirectory, "DeathEncoding"),
                       StringComparison.OrdinalIgnoreCase) == 0;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsOwnStagingDirectory", LogSeconds,
                $"ClientCaptureService.IsOwnStagingDirectory: returns {own} (line 280) - inputs " +
                $"(stagingDirectory={stagingDirectory})");
        }

        return own;
    }

    /// <summary>What a death-video upload job needs; one object so the steps stay short.</summary>
    private sealed class DeathUpload
    {
        internal string Player { get; set; }

        internal string DeathText { get; set; }

        internal List<StagedFrame> Frames { get; set; }

        internal string Output { get; set; }

        internal string AttachmentName { get; set; }
    }

    /// <summary>How one encode-and-upload attempt ended.</summary>
    private enum DeathAttempt
    {
        /// <summary>The upload went through.</summary>
        Uploaded,

        /// <summary>Try a smaller encode.</summary>
        TryNext,

        /// <summary>Stop: another encode would not help.</summary>
        Stop,

        /// <summary>Stop: the boss owner took its own video, so this one is not needed.</summary>
        Cancelled
    }
}
