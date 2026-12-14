// ReportWindow.Lifecycle.cs - Report Window

using System;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6563:Use UTC when recording DateTime instants",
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
public sealed partial class ReportWindow
{
    private const int Number14 = 14;

    // ---------------------------------------------------------------- opening, closing, refreshing

    private static bool HotkeyPressed()
    {
        ConfigEntry<KeyboardShortcut> entry = ReportConfig.WindowKey;
        if (entry == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:23", Number2,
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
                ModLog.Every("ReportWindow.HotkeyPressed:28", Number2,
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
                ModLog.Every("ReportWindow.HotkeyPressed:44", Number2,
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
                ModLog.Every("ReportWindow.HotkeyPressed:48", Number2,
                    $"ReportWindow.HotkeyPressed: returns false (line 48) - when Chat.instance != null && " +
                    $"Chat.instance.HasFocus(): Chat.instance={Chat.instance}");
            }

            return false;
        }

        if (Console.IsVisible() || TextInput.IsVisible())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:51", Number2,
                    $"ReportWindow.HotkeyPressed: returns false (line 51) - returns {false}");
            }

            return false;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.HotkeyPressed:53", Number2,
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
                ModLog.Every("ReportWindow.CanStayOpen:63", Number2,
                    $"ReportWindow.CanStayOpen: returns false (line 63) - when Player.m_localPlayer == null: " +
                    $"Player.m_localPlayer={Player.m_localPlayer}");
            }

            return false;
        }

        if (Menu.IsVisible() || InventoryGui.IsVisible() || StoreGui.IsVisible() || Minimap.IsOpen())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:66", Number2,
                    $"ReportWindow.CanStayOpen: returns false (line 66) - returns {false}");
            }

            return false;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:68", Number2,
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
                ModLog.Every("ReportWindow.TryOpen:75", Number2,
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
                    ModLog.Every("ReportWindow.TryOpen:80", Number2,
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
                    ModLog.Every("ReportWindow.TryOpen:86", Number2,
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
            ModLog.Every("ReportWindow.SetOpen", Number2, $"ReportWindow.SetOpen(open={open})");
        }

        if (open == _open)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SetOpen:96", Number2,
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
                    ModLog.Every("ReportWindow.SetOpen:105", Number2,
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
                    ModLog.Every("ReportWindow.SetOpen:119", Number2,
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
            ModLog.Every("ReportWindow.TickOpen", Number2,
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
            ModLog.Every("ReportWindow.RequestNow", Number2,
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
            ModLog.Every("ReportWindow.OnData", Number2, $"ReportWindow.OnData(data={data})");
        }

        if (!_open)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.OnData:181", Number2,
                    $"ReportWindow.OnData: returns (line 181) - inputs (data={data})");
            }

            return;
        }

        // Only an answer to a recent request counts.
        if (Time.unscaledTime - _lastRequestTime > AcceptReplyWithinSeconds)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.OnData:185", Number2,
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
                    ModLog.Every("ReportWindow.OnData:192", Number2,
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
                    ModLog.Every("ReportWindow.OnData:198", Number2,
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
            _tileTopCaption = Loc.T("vdr_top_damage_name", Truncate(data.TopDamageName, Number14));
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
            ModLog.Every("ReportWindow.ClearData", Number2, $"ReportWindow.ClearData(message={message})");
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

    // ---------------------------------------------------------------- clicks
}
