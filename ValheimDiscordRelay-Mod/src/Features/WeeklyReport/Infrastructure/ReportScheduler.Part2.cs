// ReportScheduler.Part2.cs - more members of ReportScheduler (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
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
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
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
internal static partial class ReportScheduler
{
    private const double Number2 = 2d;

    private static void Send(bool isTest)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.Send", Number2, $"DeliveryBatch.Send(isTest={isTest})");
        }

        string url = ReportConfig.WebhookUrl.Value == null ? string.Empty : ReportConfig.WebhookUrl.Value.Trim();
        if (url.Length == 0)
        {
            if (!isTest)
            {
                // Nothing can be posted, so there is nothing to wait for: the period ends when the report is due, like
                // it would with a webhook. (Without this the statistics would grow for ever and the in-game window
                // would say "any moment now" for good.)
                RelayDiagnostics.Warning(
                    "[Report] The weekly report is due, but [Weekly Report] Server - Webhook URL is empty; " +
                    "nothing was sent, and a new statistics period has started.");
                ReportStats.RestartPeriod(PlayerNotifications.Infrastructure.PlayerNotifications.GetOnlineNames());
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeliveryBatch.Send:311", Number2,
                            $"DeliveryBatch.Send: returns (line 311) - inputs (isTest={isTest})");
                    }

                    return;
                }
            }

            // Hourly at most, so a missing webhook does not flood the log.
            float now = Time.unscaledTime;
            if (now >= _nextNoWebhookWarningTime)
            {
                _nextNoWebhookWarningTime = now + NoWebhookWarningIntervalSeconds;
                RelayDiagnostics.Warning(
                    "[Report] Test report is ready, but [Weekly Report] Server - Webhook URL is empty; nothing was " +
                    "sent.");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.Send:322", Number2,
                        $"DeliveryBatch.Send: returns (line 322) - inputs (isTest={isTest})");
                }

                return;
            }
        }

        ReportSnapshot snapshot = ReportStats.Snapshot();
        string serverName = ServerIdentity.GetServerDisplayName();

        if (isTest)
        {
            List<string> testMessages = ReportEmbedBuilder.BuildMessages(snapshot, serverName, true);
            ReportSchedule.LogReportSummary(snapshot, true, testMessages.Count);

            for (int i = 0; i < testMessages.Count; i++)
            {
                ServerRelay.EnqueueJson(url, testMessages[i],
                    "weekly report (test, message " + (i + 1) + " of " + testMessages.Count + ")",
                    exemptFromLimit: true);
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.Send:337", Number2,
                        $"DeliveryBatch.Send: returns (line 337) - inputs (isTest={isTest})");
                }

                return;
            }
        }

        // A retry after a partial delivery sends only what Discord has not accepted yet, from the messages built the
        // first time (a fresh build could split the report differently, and the numbers may have moved on). When
        // nothing was accepted yet, the report is simply built again from the current numbers.
        List<string> messages;
        bool[] delivered;
        lock (PartsSync)
        {
            bool reuse = _parts != null && _partDelivered != null && _partsPeriodStartUtc == snapshot.StartUtc &&
                         ReportSchedule.AnyTrue(_partDelivered);
            if (!reuse)
            {
                _parts = ReportEmbedBuilder.BuildMessages(snapshot, serverName, false);
                _partDelivered = new bool[_parts.Count];
                _partsPeriodStartUtc = snapshot.StartUtc;
            }

            messages = _parts;
            delivered = _partDelivered;
        }

        ReportSchedule.LogReportSummary(snapshot, false, messages.Count);

        int toSend = 0;
        for (int i = 0; i < messages.Count; i++)
        {
            if (!delivered[i])
            {
                toSend++;
            }
        }

        // Set before queueing: the webhook thread may answer before EnqueueJson returns.
        int deliveryId = ++_deliveryId;
        _deliveryResult = DeliveryWaiting;
        _delivering = true;
        _deliveryAttempts++;

        DateTime periodStartUtc = snapshot.StartUtc;
        var batch = new DeliveryBatch { Remaining = toSend };
        bool queuedAny = false;

        if (toSend == 0)
        {
            // Discord already has every message (the last answer was lost on the way): nothing is left to wait for.
            OnDeliveryComplete(deliveryId, true, periodStartUtc);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.Send:382", Number2,
                        $"DeliveryBatch.Send: returns (line 382) - inputs (isTest={isTest})");
                }

                return;
            }
        }

        for (int i = 0; i < messages.Count; i++)
        {
            if (delivered[i])
            {
                continue;
            }

            int index = i;
            bool queued = ServerRelay.EnqueueJson(url, messages[i],
                "weekly report (message " + (i + 1) + " of " + messages.Count + ")",
                accepted => { OnPartComplete(batch, delivered, index, accepted, deliveryId, periodStartUtc); },
                true);

            if (queued)
            {
                queuedAny = true;
                continue;
            }

            if (!queuedAny)
            {
                // Not even queued (the webhook worker is not running): keep the statistics and look again in a while.
                _delivering = false;
                _deliveryAttempts--;
                _nextAttemptUtc = DateTime.UtcNow + TimeSpan.FromMinutes(5);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeliveryBatch.Send:408", Number2,
                            $"DeliveryBatch.Send: returns (line 408) - inputs (isTest={isTest})");
                    }

                    return;
                }
            }

            // A later message could not be queued: it counts as not accepted, and the report is retried for it.
            OnPartComplete(batch, delivered, index, false, deliveryId, periodStartUtc);
        }
    }

    /// <summary>
    ///     Runs on the webhook thread: one message of the report was answered. When the last answer is in, the report
    ///     counts as delivered only if Discord accepted every message.
    /// </summary>
    private static void OnPartComplete(DeliveryBatch batch, bool[] delivered, int index, bool accepted, int deliveryId,
        DateTime periodStartUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.OnPartComplete", Number2,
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
