using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using ValheimDiscordRelay.Core;
using KydlCore.Common;
namespace ValheimDiscordRelay.Server;
/// <summary>Completion, queue-limit and Retry-After rules of the webhook worker (split out of WebhookWorker, release gate G04).</summary>
internal static class WebhookRules
{
    internal static void Complete(WebhookItem item, bool success)
    {
        if (RuleLog.IsOn()) ModLog.Every("Item.Complete", 2d, $"Item.Complete(item={item}, success={success})");
        Action<bool> callback = item.OnComplete;
        if (callback == null)
            { if (RuleLog.IsOn()) ModLog.Every("Item.Complete:116", 2d, $"Item.Complete: returns (line 116) - inputs (item={item}, success={success})"); return; }

        item.OnComplete = null;

        try { callback(success); }
        catch (Exception ex) { if (RuleLog.IsOn()) RuleLog.Verbose($"WebhookRules.121: caught {ex.GetType().FullName}: {ex.Message}"); RelayDiagnostics.Warning("A delivery callback failed: " + ex.Message); }
    }

    internal static bool IsLimited(WebhookItem item)
    {
        if (RuleLog.IsOn()) ModLog.Verbose($"Item.IsLimited(item={item})");
        { var returnedAt185 = !item.ExemptFromLimit; if (RuleLog.IsOn()) ModLog.Verbose($"Item.IsLimited: returns {returnedAt185} (line 185)"); return returnedAt185; }
    }

    internal static void CompleteAll(List<WebhookItem> items)
    {
        if (RuleLog.IsOn()) ModLog.Every("Item.CompleteAll", 2d, $"Item.CompleteAll(items={items})");
        if (items == null)
            { if (RuleLog.IsOn()) ModLog.Every("Item.CompleteAll:192", 2d, $"Item.CompleteAll: returns (line 192) - inputs (items={items})"); return; }

        foreach (WebhookItem item in items)
            Complete(item, false);
    }

    internal static int GetRetryAfterMilliseconds(HttpWebResponse response)
    {
        if (RuleLog.IsOn()) ModLog.Every("SendOutcome.GetRetryAfterMilliseconds", 2d, $"SendOutcome.GetRetryAfterMilliseconds(response={response})");
        if (response == null)
            { if (RuleLog.IsOn()) ModLog.Every("SendOutcome.GetRetryAfterMilliseconds:481", 2d, $"SendOutcome.GetRetryAfterMilliseconds: returns 2000 (line 481) - inputs (response={response})"); return 2000; }

        string retryAfter = response.Headers["Retry-After"];
        double seconds;

        if (!string.IsNullOrWhiteSpace(retryAfter) &&
            double.TryParse(retryAfter, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out seconds))
        {
            { var returnedAt490 = Math.Max(500, Math.Min(30000, (int)(seconds * 1000.0))); if (RuleLog.IsOn()) ModLog.Every("SendOutcome.GetRetryAfterMilliseconds:490", 2d, $"SendOutcome.GetRetryAfterMilliseconds: returns {returnedAt490} (line 490)"); return returnedAt490; }
        }

        { if (RuleLog.IsOn()) ModLog.Every("SendOutcome.GetRetryAfterMilliseconds:493", 2d, $"SendOutcome.GetRetryAfterMilliseconds: returns 2000 (line 493) - inputs (response={response})"); return 2000; }
    }
}
