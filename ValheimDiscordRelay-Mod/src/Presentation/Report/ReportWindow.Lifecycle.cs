// ReportWindow.Lifecycle.cs - Report Window

using System;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    private const int LongestTileName = 14;

    // ---------------------------------------------------------------- opening, closing, refreshing

    private static bool HotkeyPressed()
    {
        ConfigEntry<KeyboardShortcut> entry = ReportConfig.WindowKey;
        bool pressed = entry != null && entry.Value.MainKey != KeyCode.None && CompletedNow(entry.Value) && !Typing();
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.HotkeyPressed", LogSeconds,
                $"ReportWindow.HotkeyPressed: returns {pressed} (key={entry?.Value})");
        }

        return pressed;
    }

    /// <summary>
    ///     The shortcut is complete on the frame its last key goes down; the order of the keys does not matter.
    /// </summary>
    private static bool CompletedNow(KeyboardShortcut shortcut)
    {
        bool allHeld = Input.GetKey(shortcut.MainKey);
        bool anyWentDown = Input.GetKeyDown(shortcut.MainKey);
        if (allHeld)
        {
            foreach (KeyCode modifier in shortcut.Modifiers)
            {
                allHeld &= Input.GetKey(modifier);
                anyWentDown |= Input.GetKeyDown(modifier);
            }
        }

        bool completed = allHeld && anyWentDown;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.CompletedNow", LogSeconds,
                $"ReportWindow.CompletedNow(shortcut={shortcut}): returns {completed}");
        }

        return completed;
    }

    /// <summary>Keys typed into the chat or the console are not hotkeys.</summary>
    private static bool Typing()
    {
        bool chat = Chat.instance != null && Chat.instance.HasFocus();
        bool typing = chat || Console.IsVisible() || TextInput.IsVisible();
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Typing", LogSeconds, $"ReportWindow.Typing: returns {typing} (chat={chat})");
        }

        return typing;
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
                ModLog.Every("ReportWindow.CanStayOpen:63", LogSeconds,
                    $"ReportWindow.CanStayOpen: returns false (line 63) - when Player.m_localPlayer == null: " +
                    $"Player.m_localPlayer={Player.m_localPlayer}");
            }

            return false;
        }

        if (Menu.IsVisible() || InventoryGui.IsVisible() || StoreGui.IsVisible() || Minimap.IsOpen())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:66", LogSeconds,
                    $"ReportWindow.CanStayOpen: returns false (line 66) - returns {false}");
            }

            return false;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CanStayOpen:68", LogSeconds,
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
                ModLog.Every("ReportWindow.TryOpen:75", LogSeconds,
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
                    ModLog.Every("ReportWindow.TryOpen:80", LogSeconds,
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
                    ModLog.Every("ReportWindow.TryOpen:86", LogSeconds,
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
        if (open != _open)
        {
            // [Weekly Report] Client - Window Style changed since the window was built: build it again.
            if (open && _window != null && _builtStyle != CurrentStyle())
            {
                DestroyUi();
            }

            if (open && !EnsureUi())
            {
                Notify(Loc.T("vdr_report_failed"));
            }
            else
            {
                ApplyOpen(open);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SetOpen", LogSeconds, $"ReportWindow.SetOpen: asked={open}, open={_open}");
        }
    }

    private void ApplyOpen(bool open)
    {
        _open = open;
        _resizing = false;
        _dragging = false;
        _awaiting = open && _awaiting;
        if (open)
        {
            ShowWindow();
        }
        else if (_window != null)
        {
            _window.style.display = DisplayStyle.None;
        }
        else
        {
            // no window was built yet
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ApplyOpen", LogSeconds, $"ReportWindow.ApplyOpen: open={open}");
        }
    }

    private void ShowWindow()
    {
        _message = null;

        PositionWindow();
        RefreshPresence();
        RequestNow();
        RebuildTexts();

        ReloadStylesIfChanged();

        _window.style.display = DisplayStyle.Flex;
        _listDirty = true;
        UpdateUi();

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ShowWindow", LogSeconds, $"ReportWindow.ShowWindow: awaiting={_awaiting}");
        }
    }

    /// <summary>
    ///     Per-frame work while the window is open: reply timeout, automatic refresh, who is online, the countdown
    ///     text.
    /// </summary>
    private void TickOpen()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.TickOpen", LogSeconds,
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
            ModLog.Every("ReportWindow.RequestNow", LogSeconds,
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
        // Only an answer to a recent request counts.
        bool expected = _open && Time.unscaledTime - _lastRequestTime <= AcceptReplyWithinSeconds;
        if (expected)
        {
            _awaiting = false;
            if (data == null)
            {
                ClearData(BadReplyText);
            }
            else if (data.Status != ReportProtocol.SnapshotStatusOk)
            {
                ClearData(StatusText(data.Status));
            }
            else
            {
                ShowData(data);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.OnData", LogSeconds, $"ReportWindow.OnData: data={data}, expected={expected}");
        }
    }

    private void ShowData(ReportWindowData data)
    {
        _data = data;
        _message = null;
        _updatedText = Loc.T("vdr_updated", KyClock.Now.ToString("HH:mm:ss", Inv));

        _tileJoined = data.JoinedTotal.ToString("N0", Inv);
        _tileKills = data.KillsTotal.ToString("N0", Inv);
        _tileDeaths = data.DeathsTotal.ToString("N0", Inv);
        _tileBosses = data.BossTotal.ToString("N0", Inv);

        if (data.TopDamage > 0.0)
        {
            _tileTopValue = Math.Round(data.TopDamage).ToString("N0", Inv);
            _tileTopCaption = Loc.T("vdr_top_damage_name", Truncate(data.TopDamageName, LongestTileName));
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ShowData", LogSeconds,
                $"ReportWindow.ShowData: players={data.JoinedTotal}, kills={data.KillsTotal}");
        }
    }

    private void ClearData(string entry)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ClearData", LogSeconds, $"ReportWindow.ClearData(entry={entry})");
        }

        _data = null;
        _message = entry;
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
