using System;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    // ---------------------------------------------------------------- opening, closing, refreshing

    private static bool HotkeyPressed()
    {
        ConfigEntry<KeyboardShortcut> entry = ReportConfig.WindowKey;
        if (entry == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:23", 2d,
                    $"ReportWindow.HotkeyPressed: returns false (line 23) - when entry == null: entry={entry}");
            }

            return false;
        }

        KeyboardShortcut shortcut = entry.Value;
        KeyCode mainKey = shortcut.MainKey;
        if (mainKey == KeyCode.None)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:28", 2d,
                    $"ReportWindow.HotkeyPressed: returns false (line 28) - when mainKey == KeyCode.None: " +
                    $"mainKey={mainKey}, KeyCode.None={KeyCode.None}");
            }

            return false;
        }

        // The shortcut is complete on the frame its last key goes down; the order of the keys does not matter.
        bool allHeld = Input.GetKey(mainKey);
        bool anyWentDown = Input.GetKeyDown(mainKey);

        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            if (!Input.GetKey(modifier))
            {
                allHeld = false;
            }

            if (Input.GetKeyDown(modifier))
            {
                anyWentDown = true;
            }
        }

        if (!allHeld || !anyWentDown)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:44", 2d,
                    $"ReportWindow.HotkeyPressed: returns false (line 44) - when !allHeld || !anyWentDown: " +
                    $"allHeld={allHeld}, anyWentDown={anyWentDown}");
            }

            return false;
        }

        // Keys typed into the chat or the console are not hotkeys.
        if (Chat.instance != null && Chat.instance.HasFocus())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:48", 2d,
                    $"ReportWindow.HotkeyPressed: returns false (line 48) - when Chat.instance != null && " +
                    $"Chat.instance.HasFocus(): Chat.instance={Chat.instance}");
            }

            return false;
        }

        if (Console.IsVisible() || TextInput.IsVisible())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:51", 2d,
                    $"ReportWindow.HotkeyPressed: returns false (line 51) - returns {false}");
            }

            return false;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:53", 2d,
                    $"ReportWindow.HotkeyPressed: returns true (line 53) - returns {true}");
            }

            return true;
        }
    }

    /// <summary>
    ///     The window needs a player in the world and no other full-screen game UI on top.
    /// </summary>
    private static bool CanStayOpen()
    {
        if (Player.m_localPlayer == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:63", 2d,
                    $"ReportWindow.CanStayOpen: returns false (line 63) - when Player.m_localPlayer == null: " +
                    $"Player.m_localPlayer={Player.m_localPlayer}");
            }

            return false;
        }

        if (Menu.IsVisible() || InventoryGui.IsVisible() || StoreGui.IsVisible() || Minimap.IsOpen())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:66", 2d,
                    $"ReportWindow.CanStayOpen: returns false (line 66) - returns {false}");
            }

            return false;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:68", 2d,
                    $"ReportWindow.CanStayOpen: returns true (line 68) - returns {true}");
            }

            return true;
        }
    }

    private void TryOpen()
    {
        if (ZNet.instance == null || !CanStayOpen())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.TryOpen:75", 2d,
                    $"ReportWindow.TryOpen: returns (line 75) - when ZNet.instance == null || !CanStayOpen(): " +
                    $"ZNet.instance={ZNet.instance}");
            }

            return;
        }

        if (!ReportConfig.On)
        {
            Notify(Loc.T("vdr_report_off"));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.TryOpen:80", 2d,
                        $"ReportWindow.TryOpen: returns (line 80) - when !ReportConfig.On: " +
                        $"ReportConfig.On={ReportConfig.On}");
                }

                return;
            }
        }

        if (!ReportConfig.WindowOn)
        {
            Notify(Loc.T("vdr_report_ingame_off"));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.TryOpen:86", 2d,
                        $"ReportWindow.TryOpen: returns (line 86) - when !ReportConfig.WindowOn: " +
                        $"ReportConfig.WindowOn={ReportConfig.WindowOn}");
                }

                return;
            }
        }

        SetOpen(true);
    }

    private void SetOpen(bool open)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SetOpen", 2d, $"ReportWindow.SetOpen(open={open})");
        }

        if (open == _open)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SetOpen:96", 2d,
                    $"ReportWindow.SetOpen: returns (line 96) - inputs (open={open})");
            }

            return;
        }

        // [Weekly Report] Client - Window Style changed since the window was built: build it again for the new style.
        if (open && _window != null && _builtStyle != CurrentStyle())
        {
            DestroyUi();
        }

        if (open && !EnsureUi())
        {
            Notify(Loc.T("vdr_report_failed"));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.SetOpen:105", 2d,
                        $"ReportWindow.SetOpen: returns (line 105) - inputs (open={open})");
                }

                return;
            }
        }

        _open = open;
        _resizing = false;
        _dragging = false;

        if (!open)
        {
            _awaiting = false;

            if (_window != null)
            {
                _window.style.display = DisplayStyle.None;
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.SetOpen:119", 2d,
                        $"ReportWindow.SetOpen: returns (line 119) - inputs (open={open})");
                }

                return;
            }
        }

        _message = null;

        PositionWindow();
        RefreshPresence();
        RequestNow();
        RebuildTexts();

        ReloadStylesIfChanged();

        _window.style.display = DisplayStyle.Flex;
        _listDirty = true;
        UpdateUi();
    }

    /// <summary>
    ///     Per-frame work while the window is open: reply timeout, automatic refresh, who is online, the countdown
    ///     text.
    /// </summary>
    private void TickOpen()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.TickOpen", 2d,
                $"ReportWindow.TickOpen: _awaiting={_awaiting}, _lastRequestTime={_lastRequestTime}");
        }

        float now = Time.unscaledTime;

        if (_awaiting && now - _lastRequestTime > ReplyTimeoutSeconds)
        {
            _awaiting = false;
            _message = _data == null
                ? NoAnswerText
                : "The server did not answer the last refresh. The numbers shown may be out of date.";
        }

        if (!_awaiting && now >= _nextAutoRefresh)
        {
            RequestNow();
        }

        if (now >= _nextPresenceRefresh)
        {
            RefreshPresence();
        }

        if (now >= _nextTextRebuild)
        {
            RebuildTexts();
        }
    }

    private void RequestNow()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RequestNow", 2d,
                $"ReportWindow.RequestNow: _lastRequestTime={_lastRequestTime}, _nextAutoRefresh={_nextAutoRefresh}");
        }

        float now = Time.unscaledTime;
        _lastRequestTime = now;
        _nextAutoRefresh = now + AutoRefreshSeconds;

        // Set before asking: when this game is the server the answer arrives before RequestSnapshot() returns.
        _awaiting = true;

        if (!ReportWindowRpc.RequestSnapshot())
        {
            _awaiting = false;
            _message = "Not connected to a server.";
        }
    }

    private void OnData(ReportWindowData data)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.OnData", 2d, $"ReportWindow.OnData(data={data})");
        }

        if (!_open)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.OnData:181", 2d,
                    $"ReportWindow.OnData: returns (line 181) - inputs (data={data})");
            }

            return;
        }

        // Only an answer to a recent request counts.
        if (Time.unscaledTime - _lastRequestTime > AcceptReplyWithinSeconds)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.OnData:185", 2d,
                    $"ReportWindow.OnData: returns (line 185) - inputs (data={data})");
            }

            return;
        }

        _awaiting = false;

        if (data == null)
        {
            ClearData(BadReplyText);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.OnData:192", 2d,
                        $"ReportWindow.OnData: returns (line 192) - inputs (data={data})");
                }

                return;
            }
        }

        if (data.Status != ReportProtocol.SnapshotStatusOk)
        {
            ClearData(StatusText(data.Status));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.OnData:198", 2d,
                        $"ReportWindow.OnData: returns (line 198) - inputs (data={data})");
                }

                return;
            }
        }

        _data = data;
        _message = null;
        _updatedText = Loc.T("vdr_updated", DateTime.Now.ToString("HH:mm:ss", Inv));

        _tileJoined = data.JoinedTotal.ToString("N0", Inv);
        _tileKills = data.KillsTotal.ToString("N0", Inv);
        _tileDeaths = data.DeathsTotal.ToString("N0", Inv);
        _tileBosses = data.BossTotal.ToString("N0", Inv);

        if (data.TopDamage > 0.0)
        {
            _tileTopValue = Math.Round(data.TopDamage).ToString("N0", Inv);
            _tileTopCaption = Loc.T("vdr_top_damage_name", Truncate(data.TopDamageName, 14));
        }
        else
        {
            _tileTopValue = "-";
            _tileTopCaption = Loc.T("vdr_top_damage");
        }

        int listedPlayers = data.Players.Count + data.HiddenPlayers;
        _tabPlayersLabel = Loc.T("vdr_tab_players_n", listedPlayers.ToString(Inv));
        _tabBossesLabel = Loc.T("vdr_tab_bosses_n", data.BossTotal.ToString(Inv));

        RebuildRows();
        UpdateHeaderLabels();
        RebuildTexts();
    }

    private void ClearData(string message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ClearData", 2d, $"ReportWindow.ClearData(message={message})");
        }

        _data = null;
        _message = message;
        _rows.Clear();
        _bossRows.Clear();
        _hitRows.Clear();
        _killPlayers.Clear();
        _killerPlayers.Clear();
        _deathPlayers.Clear();
        _bossKillsByPlayer.Clear();
        _topCache.Clear();
        _listDirty = true;
        RebuildTexts();
    }

    private static string StatusText(int status)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.StatusText", 2d, $"ReportWindow.StatusText(status={status})");
        }

        if (status == ReportProtocol.SnapshotStatusReportDisabled)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StatusText:251", 2d,
                    $"ReportWindow.StatusText: returns \"The weekly report is turned off on this server.\" (line " +
                    $"251) - inputs (status={status})");
            }

            return Loc.T("vdr_report_off");
        }

        if (status == ReportProtocol.SnapshotStatusWindowDisabled)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StatusText:254", 2d,
                    $"ReportWindow.StatusText: returns \"The server admin has turned off the in-game weekly " +
                    $"report.\" (line 254) - inputs (status={status})");
            }

            return Loc.T("vdr_report_admin_off");
        }

        {
            string statusText = BadReplyText;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StatusText:256", 2d,
                    $"ReportWindow.StatusText: returns {statusText} (line 256)");
            }

            return statusText;
        }
    }

    private static void Notify(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Notify", 2d, $"ReportWindow.Notify(text={text})");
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
            ModLog.Every("ReportWindow.ReportFailure", 2d, $"ReportWindow.ReportFailure(ex={ex})");
        }

        // Throttled: an error in the per-frame update repeats every frame.
        float now = Time.unscaledTime;
        if (now < _nextFailureLog)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.ReportFailure:279", 2d,
                    $"ReportWindow.ReportFailure: returns (line 279) - inputs (ex={ex})");
            }

            return;
        }

        _nextFailureLog = now + 30f;
        RelayDiagnostics.Error("[Report] The in-game weekly report window failed.", ex);
    }

    /// <summary>
    ///     Runs a click handler; a failure is logged (throttled) instead of surfacing as a raw Unity exception.
    /// </summary>
    private void Guard(Action action)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Guard", 2d, $"ReportWindow.Guard(action={action})");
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

    // ---------------------------------------------------------------- clicks

    private void OnTabClicked(int tab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.OnTabClicked", 2d, $"ReportWindow.OnTabClicked(tab={tab})");
        }

        if (_tab == tab)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.OnTabClicked:307", 2d,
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
            ModLog.Every("ReportWindow.OnSortClicked", 2d, $"ReportWindow.OnSortClicked(column={column})");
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
