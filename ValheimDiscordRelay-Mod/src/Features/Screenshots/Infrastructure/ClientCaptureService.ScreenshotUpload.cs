// ClientCaptureService.ScreenshotUpload.cs - Client Capture Service

using System;
using System.Globalization;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    // ---------------------------------------------------------------------------------------------------------
    // Encoding and upload
    // ---------------------------------------------------------------------------------------------------------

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
}
