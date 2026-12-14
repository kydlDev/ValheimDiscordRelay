// ClientCaptureService.ScreenshotUpload.cs - Client Capture Service

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6563:Use UTC when recording DateTime instants",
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
internal sealed partial class ClientCaptureService
{
    // ---------------------------------------------------------------------------------------------------------
    // Encoding and upload
    // ---------------------------------------------------------------------------------------------------------

    private byte[] EncodeScreenshotPng(byte[] rgb24, int width, int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeScreenshotPng", Number2,
                $"ClientCaptureService.EncodeScreenshotPng(rgb24={rgb24}, width={width}, height={height})");
        }

        EnsureScreenshotEncodeTexture(width, height);
        _screenshotEncodeTexture.LoadRawTextureData(rgb24);
        _screenshotEncodeTexture.Apply(false, false);

        byte[] image = _screenshotEncodeTexture.EncodeToPNG();
        if (image == null || image.Length == 0)
        {
            throw new InvalidOperationException("PNG encoding returned no data.");
        }

        {
            byte[] encodeScreenshotPng = image;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.EncodeScreenshotPng:30", Number2,
                    $"ClientCaptureService.EncodeScreenshotPng: returns {encodeScreenshotPng} (line 30)");
            }

            return encodeScreenshotPng;
        }
    }

    private static void QueueScreenshotUpload(string webhookUrl, string playerName, byte[] image, string extension,
        string contentType, string filenameSuffix)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.QueueScreenshotUpload", Number2,
                $"ClientCaptureService.QueueScreenshotUpload(webhookUrl={webhookUrl}, playerName={playerName}, " +
                $"image={image}, extension={extension}, contentType={contentType}, " +
                $"filenameSuffix={filenameSuffix})");
        }

        string filename = "valheim-screenshot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + filenameSuffix + "." +
                          extension;

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                SendWebhookFile(webhookUrl, playerName, filename, contentType, image);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ClientCaptureService.ScreenshotUpload.44: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Screenshot upload failed.", ex);
            }
        });
    }

    private void EnsureScreenshotEncodeTexture(int width, int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EnsureScreenshotEncodeTexture", Number2,
                $"ClientCaptureService.EnsureScreenshotEncodeTexture(width={width}, height={height})");
        }

        if (_screenshotEncodeTexture != null && _screenshotEncodeWidth == width && _screenshotEncodeHeight == height)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.EnsureScreenshotEncodeTexture:55", Number2,
                    $"ClientCaptureService.EnsureScreenshotEncodeTexture: returns (line 55) - inputs (width={width}, " +
                    $"height={height})");
            }

            return;
        }

        if (_screenshotEncodeTexture != null)
        {
            Object.Destroy(_screenshotEncodeTexture);
        }

        _screenshotEncodeTexture = new Texture2D(width, height, TextureFormat.RGB24, false);
        _screenshotEncodeWidth = width;
        _screenshotEncodeHeight = height;
    }
}
