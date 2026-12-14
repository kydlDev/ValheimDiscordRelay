// ClientCaptureService.BossVideoEncode.cs - Client Capture Service

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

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
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService
{
    private void ProcessBossVideo(BossVideoJob job)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ProcessBossVideo", Number2,
                $"ClientCaptureService.ProcessBossVideo(job={job})");
        }

        string bossName = job.BossName, webhookUrl = job.WebhookUrl, username = job.Username, avatarUrl = job.AvatarUrl;
        string announceKey = job.AnnounceKey;
        long remoteOwner = job.RemoteOwner;
        List<StagedFrame> frames = job.Frames;

        if (frames == null || frames.Count == 0)
        {
            RelayDiagnostics.Warning("No frames were captured for the '" + bossName +
                                     "' death video; nothing was uploaded.");
            ReleaseBossAnnouncement(announceKey, remoteOwner);
            _bossProcessing = false;
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.ProcessBossVideo:29", Number2,
                        $"ClientCaptureService.ProcessBossVideo: returns (line 29) - inputs (job={job})");
                }

                return;
            }
        }

        frames.Sort(StagedFrame.CompareByFilePath);

        string outputDirectory = Path.GetDirectoryName(frames[0].FilePath);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = _encodingRootDirectory;
        }

        string output = Path.Combine(outputDirectory, "boss-death-" + DateTime.UtcNow.ToString("HHmmss") + ".webp");

        // Recorded for a boss owner: it may take its own video back (cancel) if this game was too slow to answer.
        bool cancelled = false;

        try
        {
            if (QuitRequested)
            {
                DebugLog("Boss video skipped: the game is quitting.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.ProcessBossVideo:48", Number2,
                            $"ClientCaptureService.ProcessBossVideo: returns (line 48) - inputs (job={job})");
                    }

                    return;
                }
            }

            if (!WebPTool.IsAvailable())
            {
                throw new InvalidOperationException("Embedded WebP encoder is not available. " + WebPTool.GetStatus());
            }

            bool uploaded = false;
            int[] qualities = new[] { 80, 65, 50, 35 };
            int[] methods = new[] { 6, 5, 4, 3 };

            for (int i = 0; i < qualities.Length && !uploaded; i++)
            {
                if (QuitRequested)
                {
                    break;
                }

                if (remoteOwner != 0 && BossKillTracker.IsRemoteCancelled(announceKey))
                {
                    cancelled = true;
                    break;
                }

                DebugLog(
                    "Boss WebP attempt " + (i + 1) + "/4: quality=" + qualities[i] + ", method=" + methods[i] + ".");
                SafeDelete(output);

                if (!WebPTool.EncodeAnimation(frames, output, qualities[i], methods[i]))
                {
                    DebugLog("Boss WebP attempt " + (i + 1) + " failed during encoding.");
                    continue;
                }

                if (!File.Exists(output))
                {
                    DebugLog("Boss WebP attempt " + (i + 1) + " reported success but output file was missing.");
                    continue;
                }

                long size = new FileInfo(output).Length;
                DebugLog("Boss WebP attempt " + (i + 1) + " produced " + size + " bytes.");

                if (size > 20L * 1024L * 1024L)
                {
                    DebugLog("Boss WebP attempt " + (i + 1) + " exceeded 20 MiB and was rejected.");
                    continue;
                }

                if (remoteOwner != 0 && BossKillTracker.IsRemoteCancelled(announceKey))
                {
                    cancelled = true;
                    break;
                }

                // The video is encoded and about to upload: let the boss announcement go out now, so both land in
                // Discord together. (Safe to call again on a retry; the tracker ignores repeats.)
                BossKillTracker.ReleaseDeath(announceKey, remoteOwner);

                bool tooLarge;
                byte[] fileBytes = File.ReadAllBytes(output);
                string fileName = Path.GetFileName(output);

                if (UploadWithRetry(
                        () => SendWebhookFile(webhookUrl, username, fileName, "image/webp", fileBytes, null, avatarUrl),
                        out tooLarge))
                {
                    uploaded = true;
                    DebugLog("Boss death WebP uploaded successfully.");
                }
                else if (tooLarge)
                {
                    DebugLog("Boss WebP attempt " + (i + 1) + " was too large for Discord; trying a smaller encode.");
                }
                else
                {
                    DebugLog("Boss death WebP upload failed; not re-encoding (the file was not the problem).");
                    break;
                }
            }

            if (cancelled)
            {
                DebugLog("The boss owner used its own video; this game's boss video was not uploaded.");
            }
            else if (!uploaded && QuitRequested)
            {
                DebugLog("The boss video was abandoned: the game is quitting.");
            }
            else if (!uploaded)
            {
                RelayDiagnostics.Warning("The '" + bossName + "' death video could not be encoded or uploaded.");
            }
            else
            {
                // nothing else to do for this case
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
            // If encoding failed before any upload was attempted, the announcement still must not stay held.
            ReleaseBossAnnouncement(announceKey, remoteOwner);

            if (remoteOwner != 0)
            {
                BossKillTracker.ClearRemoteCancelled(announceKey);
            }

            SafeDelete(output);

            foreach (StagedFrame frame in frames)
            {
                SafeDelete(frame.FilePath);
            }

            try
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
        }
    }

    /// <summary>
    ///     Lets the boss announcement go out (boss owner: locally; last attacker: by telling the owner), unless the
    ///     owner has already taken its own video instead, in which case it releases the announcement itself.
    /// </summary>
    private static void ReleaseBossAnnouncement(string announceKey, long remoteOwner)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ReleaseBossAnnouncement", Number2,
                $"ClientCaptureService.ReleaseBossAnnouncement(announceKey={announceKey}, remoteOwner={remoteOwner})");
        }

        if (remoteOwner != 0 && BossKillTracker.IsRemoteCancelled(announceKey))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ReleaseBossAnnouncement:177", Number2,
                    $"ClientCaptureService.ReleaseBossAnnouncement: returns (line 177) - inputs " +
                    $"(announceKey={announceKey}, remoteOwner={remoteOwner})");
            }

            return;
        }

        BossKillTracker.ReleaseDeath(announceKey, remoteOwner);
    }
}
