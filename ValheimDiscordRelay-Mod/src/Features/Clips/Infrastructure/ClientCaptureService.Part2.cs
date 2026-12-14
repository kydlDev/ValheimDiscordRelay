// ClientCaptureService.Part2.cs - more members of ClientCaptureService (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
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
[SuppressMessage("Major Code Smell", "S3994",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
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
internal sealed partial class ClientCaptureService
{
    private void ProcessClipVideo(string webhookUrl, string content, List<StagedFrame> frames)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ProcessClipVideo", Number2,
                $"ClientCaptureService.ProcessClipVideo(webhookUrl={webhookUrl}, content={content}, frames={frames})");
        }

        string output = null;
        bool uploaded = false;

        try
        {
            if (frames == null || frames.Count == 0)
            {
                RelayDiagnostics.Warning("No frames could be staged for the clip; nothing was uploaded.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.ProcessClipVideo:261", Number2,
                            $"ClientCaptureService.ProcessClipVideo: returns (line 261) - inputs " +
                            $"(webhookUrl={webhookUrl}, content={content}, frames={frames})");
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

            output = Path.Combine(outputDirectory, "clip-" + DateTime.UtcNow.ToString("HHmmss") + ".webp");

            if (QuitRequested)
            {
                ClipLog("Clip skipped: the game is quitting.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.ProcessClipVideo:275", Number2,
                            $"ClientCaptureService.ProcessClipVideo: returns (line 275) - inputs " +
                            $"(webhookUrl={webhookUrl}, content={content}, frames={frames})");
                    }

                    return;
                }
            }

            if (!WebPTool.IsAvailable())
            {
                throw new InvalidOperationException("Embedded WebP encoder is not available. " + WebPTool.GetStatus());
            }

            int[] qualities = new[] { 80, 65, 50, 35 };
            int[] methods = new[] { 6, 5, 4, 3 };

            for (int i = 0; i < qualities.Length && !uploaded; i++)
            {
                if (QuitRequested)
                {
                    break;
                }

                ClipLog("WebP attempt " + (i + 1) + "/4: quality=" + qualities[i] + ", method=" + methods[i] + ".");
                SafeDelete(output);

                if (!WebPTool.EncodeAnimation(frames, output, qualities[i], methods[i]))
                {
                    ClipLog("WebP attempt " + (i + 1) + " failed during encoding.");
                    continue;
                }

                if (!File.Exists(output))
                {
                    ClipLog("WebP attempt " + (i + 1) + " reported success but output file was missing.");
                    continue;
                }

                long size = new FileInfo(output).Length;
                ClipLog("WebP attempt " + (i + 1) + " produced " + size + " bytes.");

                if (size > ClipMaxUploadBytes)
                {
                    ClipLog("WebP attempt " + (i + 1) + " exceeded 20 MiB and was rejected.");
                    continue;
                }

                bool tooLarge;
                byte[] fileBytes = File.ReadAllBytes(output);
                string clipFileName = Path.GetFileName(output);

                if (UploadWithRetry(() => SendClipFile(webhookUrl, clipFileName, fileBytes, content), out tooLarge))
                {
                    uploaded = true;
                    ClipLog("Clip uploaded successfully.");
                }
                else if (tooLarge)
                {
                    ClipLog("WebP attempt " + (i + 1) + " was too large for Discord; trying a smaller encode.");
                }
                else
                {
                    ClipLog("Clip upload failed; not re-encoding (the file was not the problem).");
                    break;
                }
            }

            if (!uploaded && QuitRequested)
            {
                ClipLog("The clip was abandoned: the game is quitting.");
            }
            else if (!uploaded)
            {
                RelayDiagnostics.Warning("The clip could not be encoded or uploaded.");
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
                RuleLog.Verbose($"ClientCaptureService.Clip.336: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Clip processing failed.", ex);
        }
        finally
        {
            SafeDelete(output);

            if (frames != null)
            {
                foreach (StagedFrame frame in frames)
                {
                    SafeDelete(frame.FilePath);
                }

                DeleteClipStagingDirectory(frames);
            }

            if (!QuitRequested)
            {
                SetClipNotice(uploaded
                    ? "Clip sent to Discord."
                    : "Clip could not be sent. See the Valheim Discord Relay log.");
            }

            _clipProcessing = false;
        }
    }

    /// <summary>
    ///     Uploads the clip as "ValheimRelay Clips". If Discord answers HTTP 400 (for example because it does not
    ///     accept that sender name), the same upload is repeated once under
    ///     <see cref="ClipConfig.FallbackSenderName" />, and that name is then used for every later clip.
    /// </summary>
    internal static void SendClipFile(string webhookUrl, string filename, byte[] file, string content)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendClipFile", Number2,
                $"ClientCaptureService.SendClipFile(webhookUrl={webhookUrl}, filename={filename}, file={file}, " +
                $"content={content})");
        }

        string sender = _clipSenderNameRejected ? ClipConfig.FallbackSenderName : ClipConfig.SenderName;

        try
        {
            SendWebhookFile(webhookUrl, sender, filename, "image/webp", file, content);
        }
        catch (WebException ex) when (!_clipSenderNameRejected && IsBadRequest(ex))
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.Clip.374: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning(
                "Discord answered HTTP 400 for the clip sender name '" + ClipConfig.SenderName +
                "'; retrying once as '" + ClipConfig.FallbackSenderName + "'.");

            SendWebhookFile(webhookUrl, ClipConfig.FallbackSenderName, filename, "image/webp", file, content);
            _clipSenderNameRejected = true;
        }
    }

    private static bool IsBadRequest(WebException ex)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsBadRequest", Number2, $"ClientCaptureService.IsBadRequest(ex={ex})");
        }

        var response = ex.Response as HttpWebResponse;
        {
            bool isBadRequest = response != null && response.StatusCode == HttpStatusCode.BadRequest;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.IsBadRequest:390", Number2,
                    $"ClientCaptureService.IsBadRequest: returns {isBadRequest} (line 390)");
            }

            return isBadRequest;
        }
    }

    private void DeleteClipStagingDirectory(List<StagedFrame> frames)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DeleteClipStagingDirectory", Number2,
                $"ClientCaptureService.DeleteClipStagingDirectory(frames={frames})");
        }

        try
        {
            if (frames.Count == 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DeleteClipStagingDirectory:399", Number2,
                        $"ClientCaptureService.DeleteClipStagingDirectory: returns (line 399) - inputs " +
                        $"(frames={frames})");
                }

                return;
            }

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
                RuleLog.Verbose($"ClientCaptureService.Clip.410: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not remove temporary clip encoding directory.", ex);
        }
    }

    private void SetClipNotice(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SetClipNotice", Number2,
                $"ClientCaptureService.SetClipNotice(text={text})");
        }

        Interlocked.Exchange(ref _pendingClipNotice, text);
    }

    private void ShowPendingClipNotice()
    {
        if (Volatile.Read(ref _pendingClipNotice) == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ShowPendingClipNotice:433", Number2,
                    $"ClientCaptureService.ShowPendingClipNotice: returns (line 433) - when Volatile.Read(ref " +
                    $"_pendingClipNotice) == null: _pendingClipNotice={_pendingClipNotice}");
            }

            return;
        }

        string notice = Interlocked.Exchange(ref _pendingClipNotice, null);
        if (string.IsNullOrEmpty(notice))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ShowPendingClipNotice:437", Number2,
                    $"ClientCaptureService.ShowPendingClipNotice: returns (line 437) - when " +
                    $"string.IsNullOrEmpty(notice): notice={notice}");
            }

            return;
        }

        try
        {
            if (MessageHud.instance != null)
            {
                MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, notice);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.Clip.444: caught {ex.GetType().FullName}: {ex.Message}");
            }

            ClipLog("Could not show the in-game notice: " + ex.Message);
        }
    }

    private void DisposeClip()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DisposeClip", Number2,
                $"ClientCaptureService.DisposeClip: _clipRecording={_clipRecording}, " +
                $"_clipProcessing={_clipProcessing}");
        }

        _clipRecording = false;
        _clipProcessing = false;
        Interlocked.Exchange(ref _pendingClipNotice, null);
    }
}
