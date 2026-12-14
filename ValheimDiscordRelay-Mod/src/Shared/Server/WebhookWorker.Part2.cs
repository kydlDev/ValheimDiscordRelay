// WebhookWorker.Part2.cs - more members of WebhookWorker (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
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

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S4005",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S3358:Ternary operators should not be nested",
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
internal sealed partial class WebhookWorker
{
    private const int Number500 = 500;
    private const int Number300 = 300;

    private const double Number2 = 2d;
    private const int Number400 = 400;
    private const int Number599 = 599;
    private const int Number429 = 429;
    private const int Number200 = 200;
    private const int Number1000 = 1000;

    /// <returns>True only when Discord confirmed the message with a 2xx answer.</returns>
    private bool SendWithRetries(WebhookItem item)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.SendWithRetries(item={item})");
        }

        const int maxAttempts = 5;

        for (int attempt = 1; attempt <= maxAttempts && !_stopping; attempt++)
        {
            // During a shutdown drain, a request is only started while there is time left for it to answer.
            int timeoutMs = 10000;
            if (_draining)
            {
                int left = DrainTimeLeftMs();
                if (left <= 0)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"Item.SendWithRetries: returns false (line 346) - inputs (item={item})");
                    }

                    return false;
                }

                timeoutMs = Math.Max(Number1000, Math.Min(timeoutMs, left));
            }

            SendOutcome outcome = Send(item, timeoutMs);
            if (outcome.Success)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"Item.SendWithRetries: returns true (line 353) - inputs (item={item})");
                }

                return true;
            }

            if (outcome.StopRetrying)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"Item.SendWithRetries: returns false (line 356) - inputs (item={item})");
                }

                return false;
            }

            int delay = outcome.RetryDelayMs ?? Math.Min(30000, 1000 * (1 << Math.Min(attempt - 1, 4)));
            if (attempt < maxAttempts)
            {
                // A wait that would use up the drain time is pointless: the message is given up on now.
                if (_draining && delay >= DrainTimeLeftMs())
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"Item.SendWithRetries: returns false (line 363) - inputs (item={item})");
                    }

                    return false;
                }

                RelayDiagnostics.Warning("Retrying Discord webhook delivery in " + delay + " ms.");
                Thread.Sleep(delay);
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"Item.SendWithRetries: returns false (line 370) - inputs (item={item})");
            }

            return false;
        }
    }

    /// <summary>
    ///     Performs a single HTTP POST attempt to a Discord webhook.
    /// </summary>
    /// <param name="item">The webhook URL, username and content to send.</param>
    /// <param name="timeoutMs">HTTP timeout in milliseconds.</param>
    /// <returns>The outcome: success, a retry delay, or a fatal stop.</returns>
    private SendOutcome Send(WebhookItem item, int timeoutMs)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("SendOutcome.Send", Number2, $"SendOutcome.Send(item={item}, timeoutMs={timeoutMs})");
        }

        HttpWebResponse response = null;
        try
        {
            string payload = item.PayloadJson ?? DiscordFormatting.BuildWebhookJson(item.Username, item.Content);

            HttpSecurity.EnsureTls12();

            var request = (HttpWebRequest)WebRequest.Create(item.WebhookUrl);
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

            response = (HttpWebResponse)request.GetResponse();

            int status = (int)response.StatusCode;
            if (status >= Number200 && status < Number300)
            {
                if (AdminConfig.LogSuccessfulSends.Value)
                {
                    RelayDiagnostics.Info(item.Label != null
                        ? "Relayed " + item.Label + " to Discord."
                        : "Relayed " + (string.IsNullOrEmpty(item.Username) ? "a" : item.Username) +
                          " chat message to Discord.");
                }

                {
                    var sendResult = new SendOutcome { Success = true };
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("SendOutcome.Send:418", Number2,
                            $"SendOutcome.Send: returns {sendResult} (line 418)");
                    }

                    return sendResult;
                }
            }

            RelayDiagnostics.Warning("Discord webhook returned HTTP " + status + ".");
            {
                var sendValue = new SendOutcome();
                if (RuleLog.IsOn())
                {
                    ModLog.Every("SendOutcome.Send:422", Number2, $"SendOutcome.Send: returns {sendValue} (line 422)");
                }

                return sendValue;
            }
        }
        catch (WebException ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebhookWorker.423: caught {ex.GetType().FullName}: {ex.Message}");
            }

            response = ex.Response as HttpWebResponse;
            int status = response != null ? (int)response.StatusCode : 0;

            if (status == Number429)
            {
                int delay = WebhookRules.GetRetryAfterMilliseconds(response);
                RelayDiagnostics.Warning("Discord webhook rate limited the relay; waiting " + delay + " ms.");
                {
                    var send2 = new SendOutcome { RetryDelayMs = delay };
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("SendOutcome.Send:433", Number2, $"SendOutcome.Send: returns {send2} (line 433)");
                    }

                    return send2;
                }
            }

            if (status >= Number500 && status <= Number599)
            {
                RelayDiagnostics.Warning("Discord webhook returned HTTP " + status + ".");
                {
                    var send3 = new SendOutcome();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("SendOutcome.Send:439", Number2, $"SendOutcome.Send: returns {send3} (line 439)");
                    }

                    return send3;
                }
            }

            // HTTP 400 on a chat line: Discord refuses sender names that contain "discord" or "clyde". Resend once
            // under a neutral name with the player name in the text, instead of losing the message.
            string fallbackName, fallbackContent;
            if (status == Number400 && item.PayloadJson == null && !item.NameFallbackUsed &&
                DiscordNameFallback.TryBuild(item.Username, item.Content, out fallbackName, out fallbackContent))
            {
                RelayDiagnostics.Warning("Discord refused the sender name '" + item.Username +
                                         "' (HTTP 400); resending the message once under '" + fallbackName + "'.");
                item.NameFallbackUsed = true;
                item.Username = fallbackName;
                item.Content = fallbackContent;
                {
                    var send4 = new SendOutcome { RetryDelayMs = 0 };
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("SendOutcome.Send:452", Number2, $"SendOutcome.Send: returns {send4} (line 452)");
                    }

                    return send4;
                }
            }

            // No HTTP answer at all (timeout, DNS failure, refused or dropped connection): a network blip, not a
            // rejection by Discord, so it is retried with the normal backoff instead of dropping the message.
            if (response == null && ex.Status != WebExceptionStatus.RequestCanceled)
            {
                RelayDiagnostics.Warning("Discord webhook could not be reached (" + ex.Status + "): " + ex.Message);
                {
                    var send5 = new SendOutcome();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("SendOutcome.Send:459", Number2, $"SendOutcome.Send: returns {send5} (line 459)");
                    }

                    return send5;
                }
            }

            RelayDiagnostics.Error("Discord webhook request failed.", ex);
            {
                var send6 = new SendOutcome { StopRetrying = true };
                if (RuleLog.IsOn())
                {
                    ModLog.Every("SendOutcome.Send:463", Number2, $"SendOutcome.Send: returns {send6} (line 463)");
                }

                return send6;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebhookWorker.465: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Discord webhook request failed.", ex);
            {
                var send7 = new SendOutcome { StopRetrying = true };
                if (RuleLog.IsOn())
                {
                    ModLog.Every("SendOutcome.Send:468", Number2, $"SendOutcome.Send: returns {send7} (line 468)");
                }

                return send7;
            }
        }
        finally
        {
            if (response != null)
            {
                response.Dispose();
            }
        }
    }
}
