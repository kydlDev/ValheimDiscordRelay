// WebhookWorker.Part2.cs - more members of WebhookWorker (class split: no class over 500 lines)

using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Chat.Domain;

namespace ValheimDiscordRelay.Shared.Server;

internal sealed partial class WebhookWorker
{
    private const int FirstServerError = 500;
    private const int StatusRedirect = 300;

    private const double LogSeconds = 2d;
    private const int BadRequest = 400;
    private const int LastServerError = 599;
    private const int TooManyRequests = 429;
    private const int StatusOk = 200;
    private const int ShortestTimeoutMs = 1000;

    /// <returns>True only when Discord confirmed the message with a 2xx answer.</returns>
    private bool SendWithRetries(WebhookItem item)
    {
        const int maxAttempts = 5;
        bool sent = false;
        bool gaveUp = false;

        for (int attempt = 1; attempt <= maxAttempts && !_stopping && !sent && !gaveUp; attempt++)
        {
            RetryStep step = TryAttempt(item, attempt, maxAttempts);
            sent = step == RetryStep.Sent;
            gaveUp = step == RetryStep.GiveUp;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.SendWithRetries: returns {sent} (line 370) - inputs (item={item})");
        }

        return sent;
    }

    private RetryStep TryAttempt(WebhookItem item, int attempt, int maxAttempts)
    {
        RetryStep step;
        int timeoutMs = AttemptTimeoutMs();

        if (timeoutMs <= 0)
        {
            step = RetryStep.GiveUp;
        }
        else
        {
            SendOutcome outcome = Send(item, timeoutMs);

            if (outcome.Success)
            {
                step = RetryStep.Sent;
            }
            else if (outcome.StopRetrying)
            {
                step = RetryStep.GiveUp;
            }
            else
            {
                step = WaitBeforeRetry(outcome, attempt, maxAttempts);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.TryAttempt: returns {step} (line 356) - attempt={attempt}, timeoutMs={timeoutMs}");
        }

        return step;
    }

    /// <summary>
    ///     The time one request may take. During a shutdown drain a request is only started while there is time left
    ///     for it to answer; 0 means there is none.
    /// </summary>
    private int AttemptTimeoutMs()
    {
        int timeoutMs = 10000;

        if (_draining)
        {
            int left = DrainTimeLeftMs();
            timeoutMs = left <= 0 ? 0 : Math.Max(ShortestTimeoutMs, Math.Min(timeoutMs, left));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.AttemptTimeoutMs: returns {timeoutMs} (line 346)");
        }

        return timeoutMs;
    }

    private RetryStep WaitBeforeRetry(SendOutcome outcome, int attempt, int maxAttempts)
    {
        RetryStep step = RetryStep.TryAgain;
        int delay = outcome.RetryDelayMs ?? Math.Min(30000, 1000 * (1 << Math.Min(attempt - 1, 4)));

        if (attempt < maxAttempts)
        {
            // A wait that would use up the drain time is pointless: the message is given up on now.
            if (_draining && delay >= DrainTimeLeftMs())
            {
                step = RetryStep.GiveUp;
            }
            else
            {
                RelayDiagnostics.Warning("Retrying Discord webhook delivery in " + delay + " ms.");
                Thread.Sleep(delay);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.WaitBeforeRetry: returns {step} (line 363) - delay={delay}, attempt={attempt}");
        }

        return step;
    }

    /// <summary>
    ///     Performs a single HTTP POST attempt to a Discord webhook.
    /// </summary>
    /// <param name="item">The webhook URL, username and content to send.</param>
    /// <param name="timeoutMs">HTTP timeout in milliseconds.</param>
    /// <returns>The outcome: success, a retry delay, or a fatal stop.</returns>
    private SendOutcome Send(WebhookItem item, int timeoutMs)
    {
        SendOutcome outcome;
        HttpWebResponse response = null;

        try
        {
            response = Post(item, timeoutMs);
            outcome = JudgeStatus(item, (int)response.StatusCode);
        }
        catch (WebException ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebhookWorker.423: caught {ex.GetType().FullName}: {ex.Message}");
            }

            response = ex.Response as HttpWebResponse;
            outcome = JudgeFailure(item, ex, response);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebhookWorker.465: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Discord webhook request failed.", ex);
            outcome = new SendOutcome { StopRetrying = true };
        }
        finally
        {
            if (response != null)
            {
                response.Dispose();
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("SendOutcome.Send", LogSeconds,
                $"SendOutcome.Send: returns {outcome} (line 468) - item={item}, timeoutMs={timeoutMs}");
        }

        return outcome;
    }

    /// <summary>Posts the item to its webhook and returns the answer; a non-2xx answer throws a WebException.</summary>
    private static HttpWebResponse Post(WebhookItem item, int timeoutMs)
    {
        string payload = item.PayloadJson ?? DiscordFormatting.BuildWebhookJson(item.Username, item.Content);

        HttpSecurity.EnsureTls12();

        var request = (HttpWebRequest)WebRequest.Create(new Uri(item.WebhookUrl));
        request.Method = "POST";
        request.ContentType = "application/json";
        request.UserAgent = "ValheimDiscordRelay/" + ValheimDiscordRelayPlugin.ModVersion;
        request.Timeout = timeoutMs;
        request.ReadWriteTimeout = timeoutMs;

        byte[] data = Encoding.UTF8.GetBytes(payload);
        request.ContentLength = data.Length;

        using (Stream stream = request.GetRequestStream())
        {
            stream.Write(data, 0, data.Length);
        }

        var response = (HttpWebResponse)request.GetResponse();

        if (RuleLog.IsOn())
        {
            ModLog.Every("WebhookWorker.Post", LogSeconds,
                $"WebhookWorker.Post: returns {response} (line 410) - bytes={data.Length}, timeoutMs={timeoutMs}");
        }

        return response;
    }

    /// <summary>The outcome of an answer Discord gave without an error: success on 2xx, else a plain retry.</summary>
    private static SendOutcome JudgeStatus(WebhookItem item, int status)
    {
        SendOutcome outcome;

        if (status >= StatusOk && status < StatusRedirect)
        {
            if (AdminConfig.LogSuccessfulSends.Value)
            {
                string who = string.IsNullOrEmpty(item.Username) ? "a" : item.Username;
                RelayDiagnostics.Info(item.Label != null
                    ? "Relayed " + item.Label + " to Discord."
                    : "Relayed " + who + " chat message to Discord.");
            }

            outcome = new SendOutcome { Success = true };
        }
        else
        {
            RelayDiagnostics.Warning("Discord webhook returned HTTP " + status + ".");
            outcome = new SendOutcome();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("WebhookWorker.JudgeStatus", LogSeconds,
                $"WebhookWorker.JudgeStatus: returns {outcome} (line 418) - status={status}");
        }

        return outcome;
    }

    /// <summary>What to do after Discord answered with an error or did not answer at all.</summary>
    private static SendOutcome JudgeFailure(WebhookItem item, WebException ex, HttpWebResponse response)
    {
        int status = response != null ? (int)response.StatusCode : 0;
        SendOutcome outcome;

        if (status == TooManyRequests)
        {
            int delay = WebhookRules.GetRetryAfterMilliseconds(response);
            RelayDiagnostics.Warning("Discord webhook rate limited the relay; waiting " + delay + " ms.");
            outcome = new SendOutcome { RetryDelayMs = delay };
        }
        else if (status >= FirstServerError && status <= LastServerError)
        {
            RelayDiagnostics.Warning("Discord webhook returned HTTP " + status + ".");
            outcome = new SendOutcome();
        }
        else
        {
            outcome = FallbackOrFail(item, ex, response, status);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("WebhookWorker.JudgeFailure", LogSeconds,
                $"WebhookWorker.JudgeFailure: returns {outcome} (line 433) - status={status}");
        }

        return outcome;
    }

    private static SendOutcome FallbackOrFail(WebhookItem item, WebException ex, HttpWebResponse response, int status)
    {
        SendOutcome outcome;

        // HTTP 400 on a chat line: Discord refuses sender names that contain "discord" or "clyde". Resend once under a
        // neutral name with the player name in the text, instead of losing the message.
        string fallbackName = null;
        string fallbackContent = null;
        bool fallback = status == BadRequest && item.PayloadJson == null && !item.NameFallbackUsed;
        fallback = fallback &&
                   DiscordNameFallback.TryBuild(item.Username, item.Content, out fallbackName, out fallbackContent);

        if (fallback)
        {
            RelayDiagnostics.Warning("Discord refused the sender name '" + item.Username +
                                     "' (HTTP 400); resending the message once under '" + fallbackName + "'.");
            item.NameFallbackUsed = true;
            item.Username = fallbackName;
            item.Content = fallbackContent;
            outcome = new SendOutcome { RetryDelayMs = 0 };
        }
        else if (response == null && ex.Status != WebExceptionStatus.RequestCanceled)
        {
            // No HTTP answer at all (timeout, DNS failure, refused or dropped connection): a network blip, not a
            // rejection by Discord, so it is retried with the normal backoff instead of dropping the message.
            RelayDiagnostics.Warning("Discord webhook could not be reached (" + ex.Status + "): " + ex.Message);
            outcome = new SendOutcome();
        }
        else
        {
            RelayDiagnostics.Error("Discord webhook request failed.", ex);
            outcome = new SendOutcome { StopRetrying = true };
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("WebhookWorker.FallbackOrFail", LogSeconds,
                $"WebhookWorker.FallbackOrFail: returns {outcome} (line 452) - status={status}, fallback={fallback}");
        }

        return outcome;
    }

    /// <summary>What a delivery attempt decided about the next one.</summary>
    private enum RetryStep
    {
        Sent,
        GiveUp,
        TryAgain
    }
}
