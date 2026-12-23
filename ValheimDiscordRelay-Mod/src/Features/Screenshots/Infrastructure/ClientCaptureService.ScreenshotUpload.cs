// ClientCaptureService.ScreenshotUpload.cs - Client Capture Service

using System;
using System.Globalization;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    // ---------------------------------------------------------------------------------------------------------
    // Encoding and upload
    // ---------------------------------------------------------------------------------------------------------

    private byte[] EncodeScreenshotPng(byte[] rgb24, int width, int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeScreenshotPng", LogSeconds,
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
                ModLog.Every("ClientCaptureService.EncodeScreenshotPng:30", LogSeconds,
                    $"ClientCaptureService.EncodeScreenshotPng: returns {encodeScreenshotPng}");
            }

            return encodeScreenshotPng;
        }
    }

    private static void QueueScreenshotUpload(string webhook, string playerName, byte[] image, string extension,
        string contentType, string filenameSuffix)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.QueueScreenshotUpload", LogSeconds,
                $"ClientCaptureService.QueueScreenshotUpload(webhook set={webhook.Length > 0}, " +
                $"playerName={playerName}, image={image}, extension={extension}, contentType={contentType}, " +
                $"filenameSuffix={filenameSuffix})");
        }

        string filename = "valheim-screenshot-" +
                          KyClock.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + filenameSuffix + "." +
                          extension;

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (!UploadWithRetry(
                        () => SendWebhookFile(WebhookUri(webhook), playerName, filename, contentType, image), out _))
                {
                    RelayDiagnostics.Error("Screenshot upload failed; the reason is in the warning above.");
                }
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
            ModLog.Every("ClientCaptureService.EnsureScreenshotEncodeTexture", LogSeconds,
                $"ClientCaptureService.EnsureScreenshotEncodeTexture(width={width}, height={height})");
        }

        if (_screenshotEncodeTexture != null && _screenshotEncodeWidth == width && _screenshotEncodeHeight == height)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.EnsureScreenshotEncodeTexture:55", LogSeconds,
                    $"ClientCaptureService.EnsureScreenshotEncodeTexture: returns - inputs (width={width}, " +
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
