// ReportScheduler.cs - Decides when the weekly report is due, builds it and hands it to the webhook queue. ...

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

/// <summary>
///     Decides when the weekly report is due, builds it and hands it to the webhook queue. Runs on the main thread,
///     from the plugin Update(), and only does anything on the server. The report covers the period since the previous
///     one (ReportStats.PeriodStartUtc). It is posted the first time the clock passes the configured weekday and time
///     after that start; if the server was off at that moment, it is posted as soon as the server is running again. The
///     statistics start over only after Discord has confirmed the report (a 2xx answer): if it is refused or cannot be
///     delivered the week's numbers are kept and the report is tried again later (after DeliveryRetryDelay, up to
///     MaxDeliveryAttempts times in all; then the period is closed with an error in the log, so a webhook that never
///     works cannot make the statistics grow for ever). Without a webhook URL there is nothing to wait for: the period
///     simply ends when the report is due. Activity that happens between the report being built and Discord confirming
///     it (normally a few seconds) is not counted in either period. The moment Discord accepts the report, the webhook
///     thread records that fact in the statistics file (ReportStats.MarkReportDelivered); the reset itself happens a
///     moment later on the main thread. If the server stops in between, the next start sees the mark and begins a new
///     period instead of posting the same report again. (A server that dies after Discord has posted the message but
///     before its answer was read cannot know it was delivered, and would send it again; that cannot be avoided without
///     a way to ask Discord.)
/// </summary>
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
    private const float CheckIntervalSeconds = 30f;
    private const float NoWebhookWarningIntervalSeconds = 3600f;

    private const int MaxDeliveryAttempts = 4;

    private const int DeliveryWaiting = 0;
    private const int DeliveryDelivered = 1;
    private const int DeliveryFailed = 2;

    private static float _nextCheckTime;
    private static float _nextNoWebhookWarningTime;
    private static bool _wasDisabled;
    private static volatile bool _testRequested;
    private static readonly TimeSpan DeliveryRetryDelay = TimeSpan.FromMinutes(15);

    // A report that has been handed to the webhook queue and is waiting for Discord's answer. The answer arrives on the
    // webhook thread (OnDeliveryComplete), which only sets _deliveryResult; Tick acts on it on the main thread.
    private static bool _delivering;
    private static volatile int _deliveryId;
    private static volatile int _deliveryResult;
    private static int _deliveryAttempts;
    private static DateTime _nextAttemptUtc = DateTime.MinValue;

    // The report is several Discord messages (one per tab, see ReportEmbedBuilder). They are kept between attempts, so
    // a retry after a partial failure only sends the messages Discord has not accepted yet, and nothing is posted
    // twice.
    private static readonly object PartsSync = new();
    private static List<string> _parts;
    private static bool[] _partDelivered;
    private static DateTime _partsPeriodStartUtc = DateTime.MinValue;

    // ---------------------------------------------------------------- lifecycle

    /// <summary>
    ///     Called once from the plugin Awake(), after ModSettings.Bind().
    /// </summary>
    internal static void Initialize()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"DeliveryBatch.Initialize: _testRequested={_testRequested}");
        }

        ReportStats.Initialize();

        ReportConfig.SendTestReport.SettingChanged += OnTestSettingChanged;

        // "Send Test Report = true" left in the file also fires once at startup.
        if (ReportConfig.SendTestReport.Value)
        {
            _testRequested = true;
        }
    }

    /// <summary>
    ///     Called once from the plugin OnDestroy().
    /// </summary>
    internal static void Shutdown()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"DeliveryBatch.Shutdown: test setting present={ReportConfig.SendTestReport != null}");
        }

        if (ReportConfig.SendTestReport != null)
        {
            ReportConfig.SendTestReport.SettingChanged -= OnTestSettingChanged;
        }

        ReportStats.SaveIfDirty();
    }

    /// <summary>
    ///     Called when the server is shutting down cleanly: make sure the week's numbers reach the disk.
    /// </summary>
    internal static void OnServerShutdown()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.OnServerShutdown", Number2,
                $"DeliveryBatch.OnServerShutdown: reports on={ReportConfig.On}");
        }

        ReportStats.SaveIfDirty();
    }

    /// <summary>
    ///     The setting can change on another thread (live config reload), so only a flag is set here; the work is done
    ///     in Tick.
    /// </summary>
    private static void OnTestSettingChanged(object sender, EventArgs args)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"DeliveryBatch.OnTestSettingChanged(sender={sender}, args={args})");
        }

        if (ReportConfig.SendTestReport.Value)
        {
            _testRequested = true;
        }
    }

    // ---------------------------------------------------------------- per-frame

    internal static void Tick()
    {
        try
        {
            ZNet znet = ZNet.instance;

            // Send Test Report is synced, so a client can briefly see it turn true. Only the server acts on it: drop
            // the request here so it cannot fire later if this player ever hosts a world.
            if (znet != null && !znet.IsServer())
            {
                _testRequested = false;
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeliveryBatch.Tick:133", Number2,
                            $"DeliveryBatch.Tick: returns (line 133) - when znet != null && !znet.IsServer(): " +
                            $"znet={znet}");
                    }

                    return;
                }
            }

            if (znet == null || !ServerRelay.IsActive)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.Tick:137", Number2,
                        $"DeliveryBatch.Tick: returns (line 137) - when znet == null || !ServerRelay.IsActive: " +
                        $"znet={znet}, ServerRelay.IsActive={ServerRelay.IsActive}");
                }

                return;
            }

            if (_testRequested)
            {
                _testRequested = false;
                ReportSchedule.ClearTestSetting();
                Send(true);
            }

            float now = Time.unscaledTime;
            if (now < _nextCheckTime)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.Tick:148", Number2,
                        $"DeliveryBatch.Tick: returns (line 148) - when now < _nextCheckTime: now={now}, " +
                        $"_nextCheckTime={_nextCheckTime}");
                }

                return;
            }

            _nextCheckTime = now + CheckIntervalSeconds;

            ReportStats.SaveIfDirty();

            if (!ReportConfig.On)
            {
                // Nothing is collected while off, so when it is switched on again the period must start fresh.
                _wasDisabled = true;
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeliveryBatch.Tick:158", Number2,
                            $"DeliveryBatch.Tick: returns (line 158) - when !ReportConfig.On: " +
                            $"ReportConfig.On={ReportConfig.On}");
                    }

                    return;
                }
            }

            if (_wasDisabled)
            {
                _wasDisabled = false;
                ForgetDelivery();
                ReportStats.RestartPeriod(PlayerNotifications.Infrastructure.PlayerNotifications.GetOnlineNames());
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeliveryBatch.Tick:166", Number2,
                            $"DeliveryBatch.Tick: returns (line 166) - when _wasDisabled: _wasDisabled={_wasDisabled}");
                    }

                    return;
                }
            }

            if (_delivering)
            {
                HandleDeliveryResult();
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeliveryBatch.Tick:172", Number2,
                            $"DeliveryBatch.Tick: returns (line 172) - when _delivering: _delivering={_delivering}");
                    }

                    return;
                }
            }

            DateTime nowUtc = DateTime.UtcNow;
            if (nowUtc >= ReportSchedule.NextDueUtc(ReportStats.PeriodStartUtc) && nowUtc >= _nextAttemptUtc)
            {
                Send(false);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportScheduler.178: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Weekly report update failed.", ex);
        }
    }

    // ---------------------------------------------------------------- delivery bookkeeping

    /// <summary>
    ///     Runs on the webhook thread: only records the answer for the report that is waiting (an answer for a report
    ///     that has since been forgotten is ignored).
    /// </summary>
    private static void OnDeliveryComplete(int deliveryId, bool delivered, DateTime periodStartUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.OnDeliveryComplete", Number2,
                $"DeliveryBatch.OnDeliveryComplete(deliveryId={deliveryId}, delivered={delivered}, " +
                $"periodStartUtc={periodStartUtc})");
        }

        // First of all, before the main thread has a chance to act on the answer: write down that Discord has this
        // week's report, so a server that stops right now does not post it a second time after the restart. (Done
        // whatever the delivery id: Discord does have the report; it is ignored if that period is already over.)
        if (delivered)
        {
            try
            {
                ReportStats.MarkReportDelivered(periodStartUtc);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportScheduler.225: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Warning(
                    "[Report] Could not record that the weekly report was delivered: " + ex.Message);
            }
        }

        if (deliveryId == _deliveryId)
        {
            _deliveryResult = delivered ? DeliveryDelivered : DeliveryFailed;
        }
    }

    private static void ForgetParts()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.ForgetParts", Number2,
                $"DeliveryBatch.ForgetParts: _parts={_parts}, _partDelivered={_partDelivered}");
        }

        lock (PartsSync)
        {
            _parts = null;
            _partDelivered = null;
            _partsPeriodStartUtc = DateTime.MinValue;
        }
    }

    private static void ForgetDelivery()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.ForgetDelivery", Number2,
                $"DeliveryBatch.ForgetDelivery: _deliveryId={_deliveryId}, _deliveryResult={_deliveryResult}");
        }

        ForgetParts();
        _deliveryId++;
        _deliveryResult = DeliveryWaiting;
        _delivering = false;
        _deliveryAttempts = 0;
        _nextAttemptUtc = DateTime.MinValue;
    }

    /// <summary>
    ///     Main thread: the report that was handed to the webhook queue has been answered.
    /// </summary>
    private static void HandleDeliveryResult()
    {
        int result = _deliveryResult;
        if (result == DeliveryWaiting)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeliveryBatch.HandleDeliveryResult:262", Number2,
                    $"DeliveryBatch.HandleDeliveryResult: returns (line 262) - when result == DeliveryWaiting: " +
                    $"result={result}, DeliveryWaiting={DeliveryWaiting}");
            }

            return;
        }

        _delivering = false;
        _deliveryResult = DeliveryWaiting;

        if (result == DeliveryDelivered)
        {
            ForgetParts();
            _deliveryAttempts = 0;
            _nextAttemptUtc = DateTime.MinValue;
            RelayDiagnostics.Info("[Report] Weekly report delivered to Discord; starting a new statistics period.");
            ReportStats.RestartPeriod(PlayerNotifications.Infrastructure.PlayerNotifications.GetOnlineNames());
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.HandleDeliveryResult:274", Number2,
                        $"DeliveryBatch.HandleDeliveryResult: returns (line 274) - when result == DeliveryDelivered: " +
                        $"result={result}, DeliveryDelivered={DeliveryDelivered}");
                }

                return;
            }
        }

        if (_deliveryAttempts >= MaxDeliveryAttempts)
        {
            ForgetParts();
            RelayDiagnostics.Error("[Report] The weekly report could not be delivered after " + _deliveryAttempts +
                                   " attempts; this period's statistics are discarded and a new period has started. " +
                                   "Check [Weekly Report] Server - Webhook URL.");
            _deliveryAttempts = 0;
            _nextAttemptUtc = DateTime.MinValue;
            ReportStats.RestartPeriod(PlayerNotifications.Infrastructure.PlayerNotifications.GetOnlineNames());
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.HandleDeliveryResult:286", Number2,
                        $"DeliveryBatch.HandleDeliveryResult: returns (line 286) - when _deliveryAttempts >= " +
                        $"MaxDeliveryAttempts: _deliveryAttempts={_deliveryAttempts}, " +
                        $"MaxDeliveryAttempts={MaxDeliveryAttempts}");
                }

                return;
            }
        }

        _nextAttemptUtc = DateTime.UtcNow + DeliveryRetryDelay;
        RelayDiagnostics.Warning("[Report] The weekly report was not delivered (attempt " + _deliveryAttempts + " of " +
                                 MaxDeliveryAttempts + "). The statistics are kept; trying again in " +
                                 (int)DeliveryRetryDelay.TotalMinutes + " minutes.");
    }

    // ---------------------------------------------------------------- sending

    /// <summary>
    ///     The answers of the messages of one delivery attempt; the report is delivered when all of them are in and all
    ///     were accepted.
    /// </summary>
    private sealed class DeliveryBatch
    {
        internal bool AllAccepted = true;
        internal int Remaining;
    }
}
