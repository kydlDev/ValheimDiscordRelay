// ReportSchedule.cs - Due times and report logging helpers of the weekly report (split out of ...

using System;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     Due times and report logging helpers of the weekly report (split out of ReportScheduler, release gate G04).
/// </summary>
internal static class ReportSchedule
{
    /// <summary>
    ///     The first moment after <paramref name="periodStartUtc" /> that is the configured weekday at the configured
    ///     time (server local time), as UTC.
    /// </summary>
    internal static DateTime NextDueUtc(DateTime periodStartUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.NextDueUtc", 2d, $"DeliveryBatch.NextDueUtc(periodStartUtc={periodStartUtc})");
        }

        TimeSpan timeOfDay = ReportConfig.GetReportTime();
        DayOfWeek day = ReportConfig.ReportDay.Value;
        DateTime startLocal = periodStartUtc.ToLocalTime();

        for (int offset = 0; offset <= 14; offset++)
        {
            DateTime date = startLocal.Date.AddDays(offset);
            if (date.DayOfWeek != day)
            {
                continue;
            }

            DateTime candidate = date + timeOfDay;
            if (candidate > startLocal)
            {
                DateTime toUniversalTime = candidate.ToUniversalTime();
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.NextDueUtc:204", 2d,
                        $"DeliveryBatch.NextDueUtc: returns {toUniversalTime} (line 204)");
                }

                return toUniversalTime;
            }
        }

        {
            DateTime addDays = periodStartUtc.AddDays(7);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeliveryBatch.NextDueUtc:207", 2d,
                    $"DeliveryBatch.NextDueUtc: returns {addDays} (line 207)");
            }

            return addDays;
        }
    }

    internal static bool AnyTrue(bool[] values)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.AnyTrue", 2d, $"DeliveryBatch.AnyTrue(values={values})");
        }

        foreach (bool value in values)
        {
            if (value)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeliveryBatch.AnyTrue:422", 2d,
                        $"DeliveryBatch.AnyTrue: returns true (line 422) - inputs (values={values})");
                }

                return true;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeliveryBatch.AnyTrue:425", 2d,
                    $"DeliveryBatch.AnyTrue: returns false (line 425) - inputs (values={values})");
            }

            return false;
        }
    }

    internal static void LogReportSummary(ReportSnapshot snapshot, bool isTest, int messageCount)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.LogReportSummary", 2d,
                $"DeliveryBatch.LogReportSummary(snapshot={snapshot}, isTest={isTest}, messageCount={messageCount})");
        }

        RelayDiagnostics.Info("[Report] " + (isTest ? "Test report" : "Weekly report") + ": " +
                              snapshot.JoinedCount + " player(s) joined, " +
                              snapshot.TotalMobKills + " mob kill(s), " +
                              snapshot.TotalDeaths + " death(s), " +
                              snapshot.BossKills.Count + " boss kill(s), " +
                              messageCount + " Discord message(s), period " +
                              snapshot.StartUtc.ToString("u", CultureInfo.InvariantCulture) + " to " +
                              snapshot.EndUtc.ToString("u", CultureInfo.InvariantCulture) + ".");
    }

    internal static void ClearTestSetting()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeliveryBatch.ClearTestSetting", 2d,
                $"DeliveryBatch.ClearTestSetting: test setting present={ReportConfig.SendTestReport != null}");
        }

        try
        {
            if (ReportConfig.SendTestReport.Value)
            {
                ReportConfig.SendTestReport.Value = false;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportSchedule.475: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("[Report] Could not reset 'Send Test Report': " + ex.Message);
        }
    }
}
