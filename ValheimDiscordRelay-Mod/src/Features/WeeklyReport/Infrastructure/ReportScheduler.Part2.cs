// ReportScheduler.Part2.cs - more members of ReportScheduler (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportScheduler
{
    private const double LogSeconds = 2d;
    private const double MinutesUntilNextTry = 5d;

    private static void Send(bool isTest)
    {
        string url = ReportConfig.WebhookUrl.Value == null ? string.Empty : ReportConfig.WebhookUrl.Value.Trim();
        if (url.Length == 0)
        {
            SendWithoutWebhook(isTest);
        }
        else if (isTest)
        {
            SendTest(url);
        }
        else
        {
            SendReport(url);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.Send", LogSeconds,
                $"DeliveryBatch.Send: test={isTest}, webhook set={url.Length > 0}");
        }
    }

    private static void SendWithoutWebhook(bool isTest)
    {
        float now = Time.unscaledTime;
        bool warn = isTest && now >= _nextNoWebhookWarningTime;
        if (warn)
        {
            // Hourly at most, so a missing webhook does not flood the log.
            _nextNoWebhookWarningTime = now + NoWebhookWarningIntervalSeconds;
            RelayDiagnostics.Warning(
                "[Report] Test report is ready, but [Weekly Report] Server - Webhook URL is empty; nothing was sent.");
        }

        if (!isTest)
        {
            // Nothing can be posted, so there is nothing to wait for: the period ends when the report is due, like it
            // would with a webhook. (Without this the statistics would grow for ever and the in-game window would say
            // "any moment now" for good.)
            RelayDiagnostics.Warning(
                "[Report] The weekly report is due, but [Weekly Report] Server - Webhook URL is empty; nothing was " +
                "sent, and a new statistics period has started.");
            ReportStats.RestartPeriod(PlayerNotifications.Infrastructure.PlayerNotifications.GetOnlineNames());
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.SendWithoutWebhook", LogSeconds,
                $"DeliveryBatch.SendWithoutWebhook: test={isTest}, warned={warn}");
        }
    }

    private static void SendTest(string webhook)
    {
        ReportSnapshot snapshot = ReportStats.Snapshot();
        List<string> messages = ReportEmbedBuilder.BuildMessages(snapshot, ServerIdentity.GetServerDisplayName(), true);
        ReportSchedule.LogReportSummary(snapshot, true, messages.Count);
        for (int i = 0; i < messages.Count; i++)
        {
            ServerRelay.EnqueueJson(webhook, messages[i],
                "weekly report (test, message " + (i + 1) + " of " + messages.Count + ")",
                exemptFromLimit: true);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.SendTest", LogSeconds,
                $"DeliveryBatch.SendTest: {messages.Count} message(s) queued");
        }
    }

    private static void SendReport(string webhook)
    {
        ReportSnapshot snapshot = ReportStats.Snapshot();
        List<string> messages;
        bool[] delivered;
        PrepareParts(snapshot, out messages, out delivered);
        ReportSchedule.LogReportSummary(snapshot, false, messages.Count);
        int toSend = Array.FindAll(delivered, accepted => !accepted).Length;

        // Set before queueing: the webhook thread may answer before EnqueueJson returns.
        int deliveryId = ++_deliveryId;
        _deliveryResult = DeliveryWaiting;
        _delivering = true;
        _deliveryAttempts++;
        if (toSend == 0)
        {
            // Discord already has every message (the last answer was lost on the way): nothing is left to wait for.
            OnDeliveryComplete(deliveryId, true, snapshot.StartUtc);
        }
        else
        {
            QueueParts(webhook, messages, delivered, new DeliveryBatch { Remaining = toSend }, deliveryId,
                snapshot.StartUtc);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.SendReport", LogSeconds,
                $"DeliveryBatch.SendReport: {toSend} of {messages.Count} message(s) to send");
        }
    }

    /// <summary>
    ///     A retry after a partial delivery sends only what Discord has not accepted yet, from the messages built the
    ///     first time (a fresh build could split the report differently, and the numbers may have moved on). When
    ///     nothing was accepted yet, the report is simply built again from the current numbers.
    /// </summary>
    private static void PrepareParts(ReportSnapshot snapshot, out List<string> messages, out bool[] delivered)
    {
        string serverName = ServerIdentity.GetServerDisplayName();
        bool reuse;
        lock (PartsSync)
        {
            bool samePeriod = _parts != null && _partDelivered != null && _partsPeriodStartUtc == snapshot.StartUtc;
            reuse = samePeriod && ReportSchedule.AnyTrue(_partDelivered);
            if (!reuse)
            {
                _parts = ReportEmbedBuilder.BuildMessages(snapshot, serverName, false);
                _partDelivered = new bool[_parts.Count];
                _partsPeriodStartUtc = snapshot.StartUtc;
            }

            messages = _parts;
            delivered = _partDelivered;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.PrepareParts", LogSeconds,
                $"DeliveryBatch.PrepareParts: {messages.Count} message(s), reused={reuse}");
        }
    }

    private static void QueueParts(string webhook, List<string> messages, bool[] delivered, DeliveryBatch batch,
        int deliveryId, DateTimeOffset periodStartUtc)
    {
        bool queuedAny = false;
        bool stopped = false;
        for (int i = 0; i < messages.Count && !stopped; i++)
        {
            int index = i;
            bool done = delivered[i]; // read once: the webhook thread sets it as soon as Discord has answered
            bool queued = done || ServerRelay.EnqueueJson(webhook, messages[i],
                "weekly report (message " + (i + 1) + " of " + messages.Count + ")",
                accepted => { OnPartComplete(batch, delivered, index, accepted, deliveryId, periodStartUtc); },
                true);
            stopped = !queued && !queuedAny;
            queuedAny |= queued && !done;
            if (!queued && !stopped)
            {
                // A later message could not be queued: it counts as not accepted, and the report is retried for it.
                OnPartComplete(batch, delivered, index, false, deliveryId, periodStartUtc);
            }
        }

        if (stopped)
        {
            // Not even queued (the webhook worker is not running): keep the statistics and look again in a while.
            _delivering = false;
            _deliveryAttempts--;
            _nextAttemptUtc = KyClock.UtcNow + TimeSpan.FromMinutes(MinutesUntilNextTry);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.QueueParts", LogSeconds,
                $"DeliveryBatch.QueueParts: queued any={queuedAny}, stopped={stopped}");
        }
    }

    /// <summary>
    ///     Runs on the webhook thread: one message of the report was answered. When the last answer is in, the report
    ///     counts as delivered only if Discord accepted every message.
    /// </summary>
    private static void OnPartComplete(DeliveryBatch batch, bool[] delivered, int index, bool accepted, int deliveryId,
        DateTimeOffset periodStartUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.OnPartComplete", LogSeconds,
                $"DeliveryBatch.OnPartComplete(batch={batch}, delivered={delivered}, index={index}, " +
                $"accepted={accepted}, deliveryId={deliveryId}, periodStartUtc={periodStartUtc})");
        }

        bool finished;
        bool allAccepted;

        lock (PartsSync)
        {
            if (accepted && index < delivered.Length)
            {
                delivered[index] = true;
            }

            if (!accepted)
            {
                batch.AllAccepted = false;
            }

            batch.Remaining--;
            finished = batch.Remaining <= 0;
            allAccepted = batch.AllAccepted;
        }

        if (finished)
        {
            OnDeliveryComplete(deliveryId, allAccepted, periodStartUtc);
        }
    }
}
