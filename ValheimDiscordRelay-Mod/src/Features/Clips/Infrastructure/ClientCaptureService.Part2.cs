// ClientCaptureService.Part2.cs - more members of ClientCaptureService (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    private void ProcessClipVideo(string webhook, string content, List<StagedFrame> frames)
    {
        string output = null;
        bool uploaded = false;

        try
        {
            if (frames == null || frames.Count == 0)
            {
                RelayDiagnostics.Warning("No frames could be staged for the clip; nothing was uploaded.");
            }
            else
            {
                frames.Sort(StagedFrame.CompareByFilePath);
                output = ClipOutputPath(frames);

                if (QuitRequested)
                {
                    ClipLog("Clip skipped: the game is quitting.");
                }
                else
                {
                    uploaded = EncodeAndUploadClip(webhook, content, frames, output);
                }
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
            FinishClip(output, frames, uploaded);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ProcessClipVideo", LogSeconds,
                $"ClientCaptureService.ProcessClipVideo: uploaded={uploaded}, output={output}, content={content}");
        }
    }

    private string ClipOutputPath(List<StagedFrame> frames)
    {
        string outputDirectory = Path.GetDirectoryName(frames[0].FilePath);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = _encodingRootDirectory;
        }

        string stamp = KyClock.UtcNow.ToString("HHmmss", CultureInfo.InvariantCulture);
        string path = Path.Combine(outputDirectory, "clip-" + stamp + ".webp");

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ClipOutputPath", LogSeconds,
                $"ClientCaptureService.ClipOutputPath: returns {path} (line 66)");
        }

        return path;
    }

    /// <summary>Deletes the temporary files, tells the player how it went and lets the next clip start.</summary>
    private void FinishClip(string output, List<StagedFrame> frames, bool uploaded)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishClip", LogSeconds,
                $"ClientCaptureService.FinishClip: uploaded={uploaded}, output={output}");
        }
    }

    /// <summary>Encodes and uploads with falling quality. Returns true when the clip was uploaded.</summary>
    private bool EncodeAndUploadClip(string webhook, string content, List<StagedFrame> frames, string output)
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
                : TryClipAttempt(webhook, content, frames, output, i + 1, qualities[i], methods[i]);
        }

        bool uploaded = outcome == DeathAttempt.Uploaded;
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeAndUploadClip", LogSeconds,
                $"ClientCaptureService.EncodeAndUploadClip: returns {uploaded} (line 124) - outcome={outcome}");
        }

        return uploaded;
    }

    private DeathAttempt TryClipAttempt(string webhook, string content, List<StagedFrame> frames, string output,
        int attempt, int quality, int method)
    {
        DeathAttempt result = DeathAttempt.TryNext;
        ClipLog("WebP attempt " + attempt + "/4: quality=" + quality + ", method=" + method + ".");
        SafeDelete(output);

        if (!WebPTool.EncodeAnimation(frames, output, quality, method))
        {
            ClipLog("WebP attempt " + attempt + " failed during encoding.");
        }
        else if (!File.Exists(output))
        {
            ClipLog("WebP attempt " + attempt + " reported success but output file was missing.");
        }
        else
        {
            result = UploadClipFile(webhook, content, output, attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.TryClipAttempt", LogSeconds,
                $"ClientCaptureService.TryClipAttempt: returns {result} (line 150) - attempt={attempt}, " +
                $"quality={quality}, method={method}");
        }

        return result;
    }

    private DeathAttempt UploadClipFile(string webhook, string content, string output, int attempt)
    {
        DeathAttempt result = DeathAttempt.TryNext;
        long size = new FileInfo(output).Length;
        ClipLog("WebP attempt " + attempt + " produced " + size + " bytes.");

        if (size > ClipMaxUploadBytes)
        {
            ClipLog("WebP attempt " + attempt + " exceeded 20 MiB and was rejected.");
        }
        else
        {
            result = SendEncodedClip(webhook, content, output, attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadClipFile", LogSeconds,
                $"ClientCaptureService.UploadClipFile: returns {result} (line 175) - attempt={attempt}, size={size}");
        }

        return result;
    }

    private DeathAttempt SendEncodedClip(string webhook, string content, string output, int attempt)
    {
        DeathAttempt result = DeathAttempt.Stop;
        bool tooLarge;
        byte[] fileBytes = File.ReadAllBytes(output);
        string clipFileName = Path.GetFileName(output);

        if (UploadWithRetry(() => SendClipFile(webhook, clipFileName, fileBytes, content), out tooLarge))
        {
            result = DeathAttempt.Uploaded;
            ClipLog("Clip uploaded successfully.");
        }
        else if (tooLarge)
        {
            result = DeathAttempt.TryNext;
            ClipLog("WebP attempt " + attempt + " was too large for Discord; trying a smaller encode.");
        }
        else
        {
            ClipLog("Clip upload failed; not re-encoding (the file was not the problem).");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendEncodedClip", LogSeconds,
                $"ClientCaptureService.SendEncodedClip: returns {result} (line 200) - attempt={attempt}, " +
                $"bytes={fileBytes.Length}");
        }

        return result;
    }

    /// <summary>
    ///     Uploads the clip as "ValheimRelay Clips". If Discord answers HTTP 400 (for example because it does not
    ///     accept that sender name), the same upload is repeated once under
    ///     <see cref="ClipConfig.FallbackSenderName" />, and that name is then used for every later clip.
    /// </summary>
    internal static void SendClipFile(string webhook, string filename, byte[] file, string content)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendClipFile", LogSeconds,
                $"ClientCaptureService.SendClipFile(webhook set={webhook != null}, filename={filename}, file={file}, " +
                $"content={content})");
        }

        string sender = _clipSenderNameRejected ? ClipConfig.FallbackSenderName : ClipConfig.SenderName;

        try
        {
            SendWebhookFile(WebhookUri(webhook), sender, filename, "image/webp", file, content);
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

            SendWebhookFile(WebhookUri(webhook), ClipConfig.FallbackSenderName, filename, "image/webp", file, content);
            _clipSenderNameRejected = true;
        }
    }

    private static bool IsBadRequest(WebException ex)
    {
        var response = ex.Response as HttpWebResponse;
        bool isBadRequest = response != null && response.StatusCode == HttpStatusCode.BadRequest;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsBadRequest:390", LogSeconds,
                $"ClientCaptureService.IsBadRequest: returns {isBadRequest} (line 390) - inputs (ex={ex})");
        }

        return isBadRequest;
    }

    private void DeleteClipStagingDirectory(List<StagedFrame> frames)
    {
        try
        {
            if (frames.Count > 0)
            {
                string stagingDirectory = Path.GetDirectoryName(frames[0].FilePath);
                if (IsOwnStagingDirectory(stagingDirectory))
                {
                    Directory.Delete(stagingDirectory, true);
                }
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DeleteClipStagingDirectory", LogSeconds,
                $"ClientCaptureService.DeleteClipStagingDirectory(frames={frames.Count})");
        }
    }

    private void SetClipNotice(string entry)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SetClipNotice", LogSeconds,
                $"ClientCaptureService.SetClipNotice(entry={entry})");
        }

        Interlocked.Exchange(ref _pendingClipNotice, entry);
    }

    private void ShowPendingClipNotice()
    {
        string notice = null;

        if (Volatile.Read(ref _pendingClipNotice) != null)
        {
            notice = Interlocked.Exchange(ref _pendingClipNotice, null);
        }

        if (!string.IsNullOrEmpty(notice))
        {
            ShowClipNotice(notice);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ShowPendingClipNotice:433", LogSeconds,
                $"ClientCaptureService.ShowPendingClipNotice: notice={notice}");
        }
    }

    private void ShowClipNotice(string notice)
    {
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ShowClipNotice", LogSeconds,
                $"ClientCaptureService.ShowClipNotice: notice={notice}");
        }
    }

    private void DisposeClip()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DisposeClip", LogSeconds,
                $"ClientCaptureService.DisposeClip: _clipRecording={_clipRecording}, " +
                $"_clipProcessing={_clipProcessing}");
        }

        _clipRecording = false;
        _clipProcessing = false;
        Interlocked.Exchange(ref _pendingClipNotice, null);
    }
}
