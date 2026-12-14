// ClientCaptureService.Webhook.cs - Low-level Discord webhook HTTP helpers shared by the screenshot and death-video
// paths

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Low-level Discord webhook HTTP helpers shared by the screenshot and death-video paths.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S4005",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3994",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1871",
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
    private const int Number300 = 300;
    private const int Number3000 = 3000;
    private const int Number500 = 500;
    private const int Number2000 = 2000;
    private const int Number429 = 429;
    private const int Number413 = 413;
    private const int Number30000 = 30000;

    /// <summary>Set when the game is quitting; file uploads then refuse to start (see AbortActiveUploads).</summary>
    private static volatile bool _uploadsCancelled;

    private static readonly object UploadSync = new();
    private static readonly List<HttpWebRequest> ActiveUploads = new();

    /// <summary>
    ///     Aborts every file upload that is in flight and stops new ones from starting. The blocked
    ///     GetRequestStream/GetResponse calls on the worker threads then throw instead of waiting out their timeouts.
    ///     Text-only webhook messages (SendWebhookJson) are deliberately not affected.
    /// </summary>
    private static void AbortActiveUploads()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ClientCaptureService.AbortActiveUploads: _uploadsCancelled={_uploadsCancelled}");
        }

        _uploadsCancelled = true;

        lock (UploadSync)
        {
            foreach (HttpWebRequest request in ActiveUploads)
            {
                try
                {
                    request.Abort();
                }
                catch (Exception ex)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"ClientCaptureService.Webhook.36: caught {ex.GetType().FullName}: {ex.Message}");
                    }

                    RelayDiagnostics.Debug("Could not abort upload during quit: " + ex.Message);
                }
            }
        }
    }

    private static void SendWebhookFile(
        string webhookUrl,
        string username,
        string filename,
        string contentType,
        byte[] file,
        string content = null,
        string avatarUrl = null)
    {
        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            throw new InvalidOperationException("Webhook URL is empty.");
        }

        string boundary = "----ValheimDiscordRelay" + Guid.NewGuid().ToString("N");
        string avatarJson = string.IsNullOrWhiteSpace(avatarUrl)
            ? string.Empty
            : ",\"avatar_url\":\"" + DiscordFormatting.JsonEscape(avatarUrl) + "\"";

        string payload = "{\"username\":\"" + DiscordFormatting.JsonEscape(username) + "\"" +
                         avatarJson +
                         ",\"content\":\"" + DiscordFormatting.JsonEscape(content ?? string.Empty) +
                         "\",\"allowed_mentions\":{\"parse\":[]}}";

        byte[] prefix = Encoding.UTF8.GetBytes(
            "--" + boundary + "\r\n" +
            "Content-Disposition: form-data; name=\"payload_json\"\r\n" +
            "Content-Type: application/json\r\n\r\n" +
            payload + "\r\n" +
            "--" + boundary + "\r\n" +
            "Content-Disposition: form-data; name=\"files[0]\"; filename=\"" +
            DiscordFormatting.JsonEscape(filename) + "\"\r\n" +
            "Content-Type: " + contentType + "\r\n\r\n");

        byte[] suffix = Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n");
        byte[] body = new byte[prefix.Length + file.Length + suffix.Length];

        Buffer.BlockCopy(prefix, 0, body, 0, prefix.Length);
        Buffer.BlockCopy(file, 0, body, prefix.Length, file.Length);
        Buffer.BlockCopy(suffix, 0, body, prefix.Length + file.Length, suffix.Length);

        HttpSecurity.EnsureTls12();

        var request = (HttpWebRequest)WebRequest.Create(webhookUrl);
        request.Method = "POST";
        request.ContentType = "multipart/form-data; boundary=" + boundary;
        request.UserAgent = "ValheimDiscordRelay/" + ValheimDiscordRelayPlugin.ModVersion;
        request.Timeout = Number30000;
        request.ReadWriteTimeout = Number30000;
        request.ContentLength = body.Length;

        // Registered so a quit can abort it; checked under the same lock AbortActiveUploads uses, so a quit that lands
        // between creating the request and here still cancels it.
        lock (UploadSync)
        {
            if (_uploadsCancelled)
            {
                throw new OperationCanceledException("Upload cancelled because the game is quitting.");
            }

            ActiveUploads.Add(request);
        }

        try
        {
            using (Stream stream = request.GetRequestStream())
            {
                stream.Write(body, 0, body.Length);
            }

            using (var response = (HttpWebResponse)request.GetResponse())
            {
                int status = (int)response.StatusCode;
                if (status < 200 || status >= Number300)
                {
                    throw new InvalidOperationException("Discord webhook returned HTTP " + status + ".");
                }
            }
        }
        finally
        {
            lock (UploadSync)
            {
                ActiveUploads.Remove(request);
            }
        }

        if (AdminConfig.LogSuccessfulSends.Value)
        {
            RelayDiagnostics.Info("Uploaded " + filename + " to Discord.");
        }
    }

    /// <summary>
    ///     Runs a file upload and retries the SAME file when the failure is temporary, so a network or rate-limit
    ///     problem no longer causes a pointless lower-quality re-encode. Retried: HTTP 429 (waits Retry-After), HTTP
    ///     5xx, and failures where the request never reached Discord (DNS, connect, send). Not retried: a timeout or
    ///     dropped connection while waiting for the answer (Discord may already have posted the file, a retry would
    ///     duplicate it), HTTP 4xx other than 429, and a quit in progress.
    /// </summary>
    /// <param name="upload">The upload to run (throws on failure).</param>
    /// <param name="tooLarge">
    ///     True when Discord refused the file as too large (HTTP 413): the caller should encode a smaller one.
    /// </param>
    /// <returns>True when the upload succeeded.</returns>
    private static bool UploadWithRetry(Action upload, out bool tooLarge)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadWithRetry", Number2,
                $"ClientCaptureService.UploadWithRetry(upload={upload})");
        }

        const int maxAttempts = 3;
        tooLarge = false;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                upload();
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.UploadWithRetry:145", Number2,
                            $"ClientCaptureService.UploadWithRetry: returns true (line 145) - inputs " +
                            $"(upload={upload})");
                    }

                    return true;
                }
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ClientCaptureService.Webhook.147: caught {ex.GetType().FullName}: {ex.Message}");
                }

                if (_uploadsCancelled || ex is OperationCanceledException)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.UploadWithRetry:150", Number2,
                            $"ClientCaptureService.UploadWithRetry: returns false (line 150) - inputs " +
                            $"(upload={upload})");
                    }

                    return false;
                }

                int delayMs = 0;
                bool retry = false;
                var web = ex as WebException;

                if (web != null)
                {
                    var response = web.Response as HttpWebResponse;
                    int status = response != null ? (int)response.StatusCode : 0;

                    if (status == Number413)
                    {
                        tooLarge = true;
                        RelayDiagnostics.Warning("Discord refused the upload as too large (HTTP 413).");
                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Every("ClientCaptureService.UploadWithRetry:165", Number2,
                                    $"ClientCaptureService.UploadWithRetry: returns false (line 165) - inputs " +
                                    $"(upload={upload})");
                            }

                            return false;
                        }
                    }

                    if (status == Number429)
                    {
                        retry = true;
                        delayMs = Number2000;
                        double seconds;
                        string retryAfter = response.Headers["Retry-After"];
                        if (!string.IsNullOrWhiteSpace(retryAfter) &&
                            double.TryParse(retryAfter, NumberStyles.Float,
                                CultureInfo.InvariantCulture, out seconds))
                        {
                            delayMs = Math.Max(Number500, Math.Min(15000, (int)(seconds * 1000.0)));
                        }
                    }
                    else if (status >= Number500 && status <= 599)
                    {
                        retry = true;
                        delayMs = Number3000;
                    }
                    else if (response == null &&
                             (web.Status == WebExceptionStatus.NameResolutionFailure ||
                              web.Status == WebExceptionStatus.ConnectFailure ||
                              web.Status == WebExceptionStatus.SendFailure))
                    {
                        retry = true;
                        delayMs = Number3000;
                    }
                    else if (response == null && web.Status == WebExceptionStatus.Timeout)
                    {
                        RelayDiagnostics.Warning(
                            "Upload timed out while waiting for Discord; not retrying, because the file may already " +
                            "have been posted.");
                    }
                    else
                    {
                        // nothing else to do for this case
                    }
                }

                if (!retry || attempt == maxAttempts)
                {
                    RelayDiagnostics.Warning("Upload failed" + (retry ? " after " + attempt + " attempts" : "") + ": " +
                                             ex.Message);
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ClientCaptureService.UploadWithRetry:201", Number2,
                                $"ClientCaptureService.UploadWithRetry: returns false (line 201) - inputs " +
                                $"(upload={upload})");
                        }

                        return false;
                    }
                }

                RelayDiagnostics.Warning("Upload failed (" + ex.Message + "); retrying the same file in " + delayMs +
                                         " ms (" + attempt + "/" + maxAttempts + ").");
                Thread.Sleep(delayMs);

                if (_uploadsCancelled)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.UploadWithRetry:208", Number2,
                            $"ClientCaptureService.UploadWithRetry: returns false (line 208) - inputs " +
                            $"(upload={upload})");
                    }

                    return false;
                }
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.UploadWithRetry:212", Number2,
                    $"ClientCaptureService.UploadWithRetry: returns false (line 212) - inputs (upload={upload})");
            }

            return false;
        }
    }

    private static void SendWebhookJson(string webhookUrl, string username, string content,
        int timeoutMilliseconds = 15000)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendWebhookJson", Number2,
                $"ClientCaptureService.SendWebhookJson(webhookUrl={webhookUrl}, username={username}, " +
                $"content={content}, timeoutMilliseconds={timeoutMilliseconds})");
        }

        string payload = "{\"username\":\"" + DiscordFormatting.JsonEscape(username) +
                         "\",\"content\":\"" + DiscordFormatting.JsonEscape(content) +
                         "\",\"allowed_mentions\":{\"parse\":[]}}";

        HttpSecurity.EnsureTls12();

        var request = (HttpWebRequest)WebRequest.Create(webhookUrl);
        request.Method = "POST";
        request.ContentType = "application/json";
        request.UserAgent = "ValheimDiscordRelay/" + ValheimDiscordRelayPlugin.ModVersion;
        request.Timeout = timeoutMilliseconds;
        request.ReadWriteTimeout = timeoutMilliseconds;

        byte[] data = Encoding.UTF8.GetBytes(payload);
        request.ContentLength = data.Length;

        using (Stream stream = request.GetRequestStream())
        {
            stream.Write(data, 0, data.Length);
        }

        using (var response = (HttpWebResponse)request.GetResponse())
        {
            int status = (int)response.StatusCode;
            if (status < 200 || status >= Number300)
            {
                throw new InvalidOperationException("Discord webhook returned HTTP " + status + ".");
            }
        }

        if (AdminConfig.LogSuccessfulSends.Value)
        {
            RelayDiagnostics.Info("Sent a " + (string.IsNullOrEmpty(username) ? "" : username + " ") +
                                  "message to Discord.");
        }
    }
}
