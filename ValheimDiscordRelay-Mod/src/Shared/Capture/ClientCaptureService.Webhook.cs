// ClientCaptureService.Webhook.cs - Low-level Discord webhook HTTP helpers shared by the screenshot and death-video
// paths

using System;
using System.Collections.Generic;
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
internal sealed partial class ClientCaptureService
{
    private const int LongestDelayMs = 15000;

    private const int StatusOk = 200;
    private const int LastServerError = 599;

    private const int StatusRedirect = 300;
    private const int ServerErrorDelayMs = 3000;
    private const int FirstServerError = 500;
    private const int DefaultRetryDelayMs = 2000;
    private const int TooManyRequests = 429;
    private const int PayloadTooLarge = 413;
    private const int RequestTimeoutMs = 30000;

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

    /// <summary>The webhook address as a Uri; a blank address is an error, as it always was.</summary>
    private static Uri WebhookUri(string webhook)
    {
        if (string.IsNullOrWhiteSpace(webhook))
        {
            throw new InvalidOperationException("Webhook URL is empty.");
        }

        var uri = new Uri(webhook);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.WebhookUri", LogSeconds,
                $"ClientCaptureService.WebhookUri: returns {uri.Host} (line 80)");
        }

        return uri;
    }

    private static void SendWebhookFile(
        Uri webhookUrl,
        string username,
        string filename,
        string contentType,
        byte[] file,
        string content = null,
        string avatar = null)
    {
        string boundary = "----ValheimDiscordRelay" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        byte[] body = BuildFileBody(boundary, username, filename, contentType, file, content, avatar);

        HttpSecurity.EnsureTls12();

        var request = (HttpWebRequest)WebRequest.Create(webhookUrl);
        request.Method = "POST";
        request.ContentType = "multipart/form-data; boundary=" + boundary;
        request.UserAgent = "ValheimDiscordRelay/" + ValheimDiscordRelayPlugin.ModVersion;
        request.Timeout = RequestTimeoutMs;
        request.ReadWriteTimeout = RequestTimeoutMs;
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
            PostBody(request, body);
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendWebhookFile", LogSeconds,
                $"ClientCaptureService.SendWebhookFile: sent filename={filename}, bytes={body.Length}");
        }
    }

    /// <summary>The multipart body of a file upload: the JSON payload part, then the file part.</summary>
    private static byte[] BuildFileBody(string boundary, string username, string filename, string contentType,
        byte[] file, string content, string avatar)
    {
        string avatarJson = string.IsNullOrWhiteSpace(avatar)
            ? string.Empty
            : ",\"avatar_url\":\"" + DiscordFormatting.JsonEscape(avatar) + "\"";

        string payload = "{\"username\":\"" + DiscordFormatting.JsonEscape(username) + "\"" +
                         avatarJson +
                         ",\"content\":\"" + DiscordFormatting.JsonEscape(content ?? string.Empty) +
                         "\",\"allowed_mentions\":{\"parse\":[]}}";

        byte[] prefix = Encoding.UTF8.GetBytes(
            "--" + boundary + "\r\nContent-Disposition: form-data; name=\"payload_json\"\r\nContent-Type: " +
            "application/json\r\n\r\n" +
            payload + "\r\n--" + boundary + "\r\nContent-Disposition: form-data; name=\"files[0]\"; filename=\"" +
            DiscordFormatting.JsonEscape(filename) + "\"\r\nContent-Type: " + contentType + "\r\n\r\n");

        byte[] suffix = Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n");
        byte[] body = new byte[prefix.Length + file.Length + suffix.Length];

        Buffer.BlockCopy(prefix, 0, body, 0, prefix.Length);
        Buffer.BlockCopy(file, 0, body, prefix.Length, file.Length);
        Buffer.BlockCopy(suffix, 0, body, prefix.Length + file.Length, suffix.Length);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.BuildFileBody", LogSeconds,
                $"ClientCaptureService.BuildFileBody: returns {body.Length} bytes (line 120) - filename={filename}");
        }

        return body;
    }

    /// <summary>Writes the body and reads the answer; a status outside 2xx throws.</summary>
    private static void PostBody(HttpWebRequest request, byte[] body)
    {
        using (Stream stream = request.GetRequestStream())
        {
            stream.Write(body, 0, body.Length);
        }

        using (var response = (HttpWebResponse)request.GetResponse())
        {
            int status = (int)response.StatusCode;
            if (status < StatusOk || status >= StatusRedirect)
            {
                throw new InvalidOperationException("Discord webhook returned HTTP " + status + ".");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.PostBody", LogSeconds,
                $"ClientCaptureService.PostBody: bytes={body.Length}");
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
        const int maxAttempts = 3;
        UploadOutcome outcome = UploadOutcome.Retry;
        for (int attempt = 1; outcome == UploadOutcome.Retry && attempt <= maxAttempts; attempt++)
        {
            outcome = AttemptUpload(upload, attempt, maxAttempts);
        }

        tooLarge = outcome == UploadOutcome.TooLarge;
        bool ok = outcome == UploadOutcome.Done;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UploadWithRetry:180", LogSeconds,
                $"ClientCaptureService.UploadWithRetry: returns {ok} (line 180) - outcome={outcome}, " +
                $"tooLarge={tooLarge}");
        }

        return ok;
    }

    private static UploadOutcome AttemptUpload(Action upload, int attempt, int maxAttempts)
    {
        UploadOutcome outcome;
        try
        {
            upload();
            outcome = UploadOutcome.Done;
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.Webhook.147: caught {ex.GetType().FullName}: {ex.Message}");
            }

            outcome = JudgeFailure(ex, attempt, maxAttempts);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.AttemptUpload", LogSeconds,
                $"ClientCaptureService.AttemptUpload: returns {outcome} (line 207) - attempt={attempt}");
        }

        return outcome;
    }

    /// <summary>Decides what a failed attempt means: give up, report "too large", or retry.</summary>
    private static UploadOutcome JudgeFailure(Exception ex, int attempt, int maxAttempts)
    {
        UploadOutcome outcome = UploadOutcome.Failed;
        if (!_uploadsCancelled && !(ex is OperationCanceledException))
        {
            bool tooLarge;
            int delayMs = RetryDelayMs(ex, out tooLarge);
            if (tooLarge)
            {
                RelayDiagnostics.Warning("Discord refused the upload as too large (HTTP 413).");
                outcome = UploadOutcome.TooLarge;
            }
            else if (delayMs == 0 || attempt == maxAttempts)
            {
                RelayDiagnostics.Warning("Upload failed" + (delayMs > 0 ? " after " + attempt + " attempts" : "") +
                                         ": " + ex.Message);
            }
            else
            {
                RelayDiagnostics.Warning("Upload failed (" + ex.Message + "); retrying the same file in " + delayMs +
                                         " ms (" + attempt + "/" + maxAttempts + ").");
                Thread.Sleep(delayMs);
                outcome = _uploadsCancelled ? UploadOutcome.Failed : UploadOutcome.Retry;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.JudgeFailure", LogSeconds,
                $"ClientCaptureService.JudgeFailure: returns {outcome} (line 244) - attempt={attempt}");
        }

        return outcome;
    }

    /// <summary>How long to wait before the next try; 0 when the failure is not worth retrying.</summary>
    private static int RetryDelayMs(Exception ex, out bool tooLarge)
    {
        var web = ex as WebException;
        HttpWebResponse response = web == null ? null : web.Response as HttpWebResponse;
        int status = response != null ? (int)response.StatusCode : 0;
        tooLarge = web != null && status == PayloadTooLarge;
        int delayMs = web != null && !tooLarge ? DelayFor(web, response, status) : 0;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RetryDelayMs", LogSeconds,
                $"ClientCaptureService.RetryDelayMs: returns {delayMs} (line 262) - status={status}, " +
                $"tooLarge={tooLarge}");
        }

        return delayMs;
    }

    private static int DelayFor(WebException web, HttpWebResponse response, int status)
    {
        int delayMs = 0;
        if (status == TooManyRequests)
        {
            delayMs = RetryAfterMs(response);
        }
        else if (status >= FirstServerError && status <= LastServerError)
        {
            delayMs = ServerErrorDelayMs;
        }
        else if (response == null && IsRequestNotSent(web.Status))
        {
            delayMs = ServerErrorDelayMs;
        }
        else if (response == null && web.Status == WebExceptionStatus.Timeout)
        {
            RelayDiagnostics.Warning(
                "Upload timed out while waiting for Discord; not retrying, because the file may already have been " +
                "posted.");
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DelayFor", LogSeconds,
                $"ClientCaptureService.DelayFor: returns {delayMs} (line 296) - status={status}");
        }

        return delayMs;
    }

    /// <summary>True for the failures where the request never reached Discord (DNS, connect, send).</summary>
    private static bool IsRequestNotSent(WebExceptionStatus status)
    {
        bool notSent = status == WebExceptionStatus.NameResolutionFailure ||
                       status == WebExceptionStatus.ConnectFailure ||
                       status == WebExceptionStatus.SendFailure;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsRequestNotSent", LogSeconds,
                $"ClientCaptureService.IsRequestNotSent: returns {notSent} (line 310) - status={status}");
        }

        return notSent;
    }

    /// <summary>The Retry-After wait of a rate-limit answer (0.5 to 15 seconds; 2 without a header).</summary>
    private static int RetryAfterMs(HttpWebResponse response)
    {
        int delayMs = DefaultRetryDelayMs;
        double seconds;
        string retryAfter = response.Headers["Retry-After"];
        if (!string.IsNullOrWhiteSpace(retryAfter) &&
            double.TryParse(retryAfter, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
        {
            delayMs = Math.Max(FirstServerError, Math.Min(LongestDelayMs, (int)(seconds * MillisecondsPerSecond)));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RetryAfterMs", LogSeconds,
                $"ClientCaptureService.RetryAfterMs: returns {delayMs} (line 330) - header={retryAfter}");
        }

        return delayMs;
    }

    private static void SendWebhookJson(Uri webhookUrl, string username, string content,
        int timeoutMilliseconds = 15000)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SendWebhookJson", LogSeconds,
                $"ClientCaptureService.SendWebhookJson(host={webhookUrl.Host}, username={username}, " +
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
        PostBody(request, data);

        if (AdminConfig.LogSuccessfulSends.Value)
        {
            RelayDiagnostics.Info("Sent a " + (string.IsNullOrEmpty(username) ? "" : username + " ") +
                                  "message to Discord.");
        }
    }

    /// <summary>How one upload attempt ended.</summary>
    private enum UploadOutcome
    {
        /// <summary>The upload went through.</summary>
        Done,

        /// <summary>It failed and will not be tried again.</summary>
        Failed,

        /// <summary>Discord refused the file as too large (HTTP 413).</summary>
        TooLarge,

        /// <summary>It failed with a temporary problem; try again.</summary>
        Retry
    }
}
