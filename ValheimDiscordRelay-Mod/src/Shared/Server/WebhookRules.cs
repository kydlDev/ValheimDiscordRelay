// WebhookRules.cs - Completion, queue-limit and Retry-After rules of the webhook worker (split out of ...

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Server;

/// <summary>
///     Completion, queue-limit and Retry-After rules of the webhook worker (split out of WebhookWorker, release gate
///     G04).
/// </summary>
internal static class WebhookRules
{
    private const int DefaultDelayMs = 2000;
    private const double LogSeconds = 2d;

    internal static void Complete(WebhookItem item, bool success)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.Complete", LogSeconds, $"Item.Complete(item={item}, success={success})");
        }

        Action<bool> callback = item.OnComplete;
        if (callback == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Item.Complete:116", LogSeconds,
                    $"Item.Complete: returns (line 116) - inputs (item={item}, success={success})");
            }

            return;
        }

        item.OnComplete = null;

        try
        {
            callback(success);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebhookRules.121: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("A delivery callback failed: " + ex.Message);
        }
    }

    internal static bool IsLimited(WebhookItem item)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.IsLimited(item={item})");
        }

        {
            bool isLimited = !item.ExemptFromLimit;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"Item.IsLimited: returns {isLimited} (line 185)");
            }

            return isLimited;
        }
    }

    internal static void CompleteAll(List<WebhookItem> items)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.CompleteAll", LogSeconds, $"Item.CompleteAll(items={items})");
        }

        if (items == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Item.CompleteAll:192", LogSeconds,
                    $"Item.CompleteAll: returns (line 192) - inputs (items={items})");
            }

            return;
        }

        foreach (WebhookItem item in items)
        {
            Complete(item, false);
        }
    }

    internal static int GetRetryAfterMilliseconds(HttpWebResponse response)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("SendOutcome.GetRetryAfterMilliseconds", LogSeconds,
                $"SendOutcome.GetRetryAfterMilliseconds(response={response})");
        }

        if (response == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("SendOutcome.GetRetryAfterMilliseconds:481", LogSeconds,
                    $"SendOutcome.GetRetryAfterMilliseconds: returns 2000 (line 481) - inputs (response={response})");
            }

            return DefaultDelayMs;
        }

        string retryAfter = response.Headers["Retry-After"];
        double seconds;

        if (!string.IsNullOrWhiteSpace(retryAfter) &&
            double.TryParse(retryAfter, NumberStyles.Float,
                CultureInfo.InvariantCulture, out seconds))
        {
            {
                int getRetryAfterMilliseconds = Math.Max(500, Math.Min(30000, (int)(seconds * 1000.0)));
                if (RuleLog.IsOn())
                {
                    ModLog.Every("SendOutcome.GetRetryAfterMilliseconds:490", LogSeconds,
                        $"SendOutcome.GetRetryAfterMilliseconds: returns {getRetryAfterMilliseconds} (line 490)");
                }

                return getRetryAfterMilliseconds;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("SendOutcome.GetRetryAfterMilliseconds:493", LogSeconds,
                    $"SendOutcome.GetRetryAfterMilliseconds: returns 2000 (line 493) - inputs (response={response})");
            }

            return DefaultDelayMs;
        }
    }
}
