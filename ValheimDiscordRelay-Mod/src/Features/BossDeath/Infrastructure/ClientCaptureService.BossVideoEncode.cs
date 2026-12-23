// ClientCaptureService.BossVideoEncode.cs - Client Capture Service

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    private void ProcessBossVideo(BossVideoJob job)
    {
        List<StagedFrame> frames = job.Frames;

        if (frames == null || frames.Count == 0)
        {
            RelayDiagnostics.Warning("No frames were captured for the '" + job.BossName +
                                     "' death video; nothing was uploaded.");
            ReleaseBossAnnouncement(job.AnnounceKey, job.RemoteOwner);
            _bossProcessing = false;
        }
        else
        {
            frames.Sort(StagedFrame.CompareByFilePath);
            EncodeAndUploadBoss(job, frames);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ProcessBossVideo", LogSeconds,
                $"ClientCaptureService.ProcessBossVideo: bossName={job.BossName}, " +
                $"frames={(frames == null ? 0 : frames.Count)}");
        }
    }

    private void EncodeAndUploadBoss(BossVideoJob job, List<StagedFrame> frames)
    {
        string outputDirectory = Path.GetDirectoryName(frames[0].FilePath);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = _encodingRootDirectory;
        }

        string stamp = KyClock.UtcNow.ToString("HHmmss", CultureInfo.InvariantCulture);
        string output = Path.Combine(outputDirectory, "boss-death-" + stamp + ".webp");

        try
        {
            if (QuitRequested)
            {
                DebugLog("Boss video skipped: the game is quitting.");
            }
            else
            {
                UploadBossVideo(job, frames, output);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.BossVideoEncode.132: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Boss death WebP processing failed.", ex);
        }
        finally
        {
            FinishBossJob(job, frames, output);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeAndUploadBoss", LogSeconds,
                $"ClientCaptureService.EncodeAndUploadBoss: bossName={job.BossName}, output={output}");
        }
    }

    /// <summary>Encodes and uploads with falling quality, then says how it ended.</summary>
    private void UploadBossVideo(BossVideoJob job, List<StagedFrame> frames, string output)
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
            outcome = QuitRequested
                ? DeathAttempt.Stop
                : TryBossAttempt(job, frames, output, i + 1, qualities[i], methods[i]);
        }

        if (outcome == DeathAttempt.Cancelled)
        {
            DebugLog("The boss owner used its own video; this game's boss video was not uploaded.");
        }
        else if (outcome != DeathAttempt.Uploaded && QuitRequested)
        {
            DebugLog("The boss video was abandoned: the game is quitting.");
        }
        else if (outcome != DeathAttempt.Uploaded)
        {
            RelayDiagnostics.Warning("The '" + job.BossName + "' death video could not be encoded or uploaded.");
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadBossVideo", LogSeconds,
                $"ClientCaptureService.UploadBossVideo: outcome={outcome}, bossName={job.BossName}");
        }
    }

    /// <summary>True for a boss owner's video that the owner has taken back because this game was too slow.</summary>
    private static bool OwnerTookVideoBack(BossVideoJob job)
    {
        bool cancelled = job.RemoteOwner != 0 && BossKillTracker.IsRemoteCancelled(job.AnnounceKey);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.OwnerTookVideoBack", LogSeconds,
                $"ClientCaptureService.OwnerTookVideoBack: returns {cancelled} (line 124) - inputs " +
                $"(announceKey={job.AnnounceKey}, remoteOwner={job.RemoteOwner})");
        }

        return cancelled;
    }

    private DeathAttempt TryBossAttempt(BossVideoJob job, List<StagedFrame> frames, string output, int attempt,
        int quality, int method)
    {
        DeathAttempt result = DeathAttempt.TryNext;

        if (OwnerTookVideoBack(job))
        {
            result = DeathAttempt.Cancelled;
        }
        else
        {
            DebugLog(
                "Boss WebP attempt " + attempt + "/4: quality=" + quality + ", method=" + method + ".");
            SafeDelete(output);

            if (!WebPTool.EncodeAnimation(frames, output, quality, method))
            {
                DebugLog("Boss WebP attempt " + attempt + " failed during encoding.");
            }
            else if (!File.Exists(output))
            {
                DebugLog("Boss WebP attempt " + attempt + " reported success but output file was missing.");
            }
            else
            {
                result = JudgeBossFile(job, output, attempt);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.TryBossAttempt", LogSeconds,
                $"ClientCaptureService.TryBossAttempt: returns {result} (line 150) - attempt={attempt}, " +
                $"quality={quality}, method={method}");
        }

        return result;
    }

    private DeathAttempt JudgeBossFile(BossVideoJob job, string output, int attempt)
    {
        DeathAttempt result = DeathAttempt.TryNext;
        long size = new FileInfo(output).Length;
        DebugLog("Boss WebP attempt " + attempt + " produced " + size + " bytes.");

        if (size > MaxDeathWebpBytes)
        {
            DebugLog("Boss WebP attempt " + attempt + " exceeded 20 MiB and was rejected.");
        }
        else if (OwnerTookVideoBack(job))
        {
            result = DeathAttempt.Cancelled;
        }
        else
        {
            // The video is encoded and about to upload: let the boss announcement go out now, so both land in Discord
            // together. (Safe to call again on a retry; the tracker ignores repeats.)
            BossKillTracker.ReleaseDeath(job.AnnounceKey, job.RemoteOwner);
            result = UploadBossFile(job, output, attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.JudgeBossFile", LogSeconds,
                $"ClientCaptureService.JudgeBossFile: returns {result} (line 178) - attempt={attempt}, size={size}");
        }

        return result;
    }

    private DeathAttempt UploadBossFile(BossVideoJob job, string output, int attempt)
    {
        DeathAttempt result = DeathAttempt.Stop;
        bool tooLarge;
        byte[] fileBytes = File.ReadAllBytes(output);
        string fileName = Path.GetFileName(output);

        if (UploadWithRetry(
                () => SendWebhookFile(WebhookUri(job.Webhook), job.Username, fileName, "image/webp", fileBytes,
                    null, job.Avatar),
                out tooLarge))
        {
            result = DeathAttempt.Uploaded;
            DebugLog("Boss death WebP uploaded successfully.");
        }
        else if (tooLarge)
        {
            result = DeathAttempt.TryNext;
            DebugLog("Boss WebP attempt " + attempt + " was too large for Discord; trying a smaller encode.");
        }
        else
        {
            DebugLog("Boss death WebP upload failed; not re-encoding (the file was not the problem).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadBossFile", LogSeconds,
                $"ClientCaptureService.UploadBossFile: returns {result} (line 210) - attempt={attempt}, " +
                $"bytes={fileBytes.Length}");
        }

        return result;
    }

    /// <summary>Releases the announcement, deletes the temporary files and lets the next boss video start.</summary>
    private void FinishBossJob(BossVideoJob job, List<StagedFrame> frames, string output)
    {
        // If encoding failed before any upload was attempted, the announcement still must not stay held.
        ReleaseBossAnnouncement(job.AnnounceKey, job.RemoteOwner);

        if (job.RemoteOwner != 0)
        {
            BossKillTracker.ClearRemoteCancelled(job.AnnounceKey);
        }

        SafeDelete(output);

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
                    $"ClientCaptureService.BossVideoEncode.161: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not remove temporary boss encoding directory.", ex);
        }

        _bossProcessing = false;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishBossJob", LogSeconds,
                $"ClientCaptureService.FinishBossJob: bossName={job.BossName}, frames={frames.Count}");
        }
    }

    /// <summary>
    ///     Lets the boss announcement go out (boss owner: locally; last attacker: by telling the owner), unless the
    ///     owner has already taken its own video instead, in which case it releases the announcement itself.
    /// </summary>
    private static void ReleaseBossAnnouncement(string announceKey, long remoteOwner)
    {
        bool takenBack = remoteOwner != 0 && BossKillTracker.IsRemoteCancelled(announceKey);

        if (!takenBack)
        {
            BossKillTracker.ReleaseDeath(announceKey, remoteOwner);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ReleaseBossAnnouncement", LogSeconds,
                $"ClientCaptureService.ReleaseBossAnnouncement(announceKey={announceKey}, " +
                $"remoteOwner={remoteOwner}): takenBack={takenBack}");
        }
    }
}
