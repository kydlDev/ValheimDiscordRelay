// ReportWindow.Part3.cs - more members of ReportWindow (class split: no class over 500 lines)

using System;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    private static string StatusText(int status)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.StatusText", LogSeconds, $"ReportWindow.StatusText(status={status})");
        }

        if (status == ReportProtocol.SnapshotStatusReportDisabled)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StatusText:251", LogSeconds,
                    $"ReportWindow.StatusText: returns \"The weekly report is turned off on this server.\" (line " +
                    $"251) - inputs (status={status})");
            }

            return Loc.T("vdr_report_off");
        }

        if (status == ReportProtocol.SnapshotStatusWindowDisabled)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StatusText:254", LogSeconds,
                    $"ReportWindow.StatusText: returns \"The server admin has turned off the in-game weekly " +
                    $"report.\" (line 254) - inputs (status={status})");
            }

            return Loc.T("vdr_report_admin_off");
        }

        {
            const string statusText = BadReplyText;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StatusText:256", LogSeconds,
                    $"ReportWindow.StatusText: returns {statusText} (line 256)");
            }

            return statusText;
        }
    }

    private static void Notify(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Notify", LogSeconds, $"ReportWindow.Notify(text={text})");
        }

        try
        {
            if (MessageHud.instance != null)
            {
                MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, text);
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Lifecycle.264: caught {caught.GetType().FullName}: {caught.Message}");
            }
            // A notice that cannot be shown is not worth a log line.
        }
    }

    private void ReportFailure(Exception ex)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ReportFailure", LogSeconds, $"ReportWindow.ReportFailure(ex={ex})");
        }

        // Throttled: an error in the per-frame update repeats every frame.
        float now = Time.unscaledTime;
        if (now < _nextFailureLog)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.ReportFailure:279", LogSeconds,
                    $"ReportWindow.ReportFailure: returns (line 279) - inputs (ex={ex})");
            }

            return;
        }

        _nextFailureLog = now + ButtonHeight;
        RelayDiagnostics.Error("[Report] The in-game weekly report window failed.", ex);
    }

    /// <summary>
    ///     Runs a click handler; a failure is logged (throttled) instead of surfacing as a raw Unity exception.
    /// </summary>
    private void Guard(Action action)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Guard", LogSeconds, $"ReportWindow.Guard(action={action})");
        }

        try
        {
            action();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Lifecycle.293: caught {ex.GetType().FullName}: {ex.Message}");
            }

            ReportFailure(ex);
        }
    }

    private void OnTabClicked(int tab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.OnTabClicked", LogSeconds, $"ReportWindow.OnTabClicked(tab={tab})");
        }

        if (_tab == tab)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.OnTabClicked:307", LogSeconds,
                    $"ReportWindow.OnTabClicked: returns (line 307) - inputs (tab={tab})");
            }

            return;
        }

        _tab = tab;
        _listDirty = true;
    }

    private void OnSortClicked(int column)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.OnSortClicked", LogSeconds, $"ReportWindow.OnSortClicked(column={column})");
        }

        if (column == _sortColumn)
        {
            _sortDesc = !_sortDesc;
        }
        else
        {
            _sortColumn = column;
            _sortDesc = column != ColName;
        }

        RebuildRows();
        UpdateHeaderLabels();
    }

    private void OnRefreshClicked()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ReportWindow.OnRefreshClicked: _awaiting={_awaiting}, _lastRequestTime={_lastRequestTime}");
        }

        if (!_awaiting && Time.unscaledTime - _lastRequestTime >= RefreshCooldownSeconds)
        {
            RequestNow();
        }
    }

    private void OnCloseClicked()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnCloseClicked: window present={_window != null}");
        }

        SetOpen(false);
    }
}
