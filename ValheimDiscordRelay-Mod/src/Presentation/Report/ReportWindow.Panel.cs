// ReportWindow.Panel.cs - Report Window

using System;
using System.IO;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    private const int FontSize = 16;
    private const int TopDamageTile = 4;
    private const int DeathsTile = 2;
    private const int BossesTile = 3;

    // ---------------------------------------------------------------- per-frame UI update

    private void UpdateUi()
    {
        if (_window == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.UpdateUi:22", LogSeconds,
                    $"ReportWindow.UpdateUi: returns (line 22) - when _window == null: _window={_window}");
            }

            return;
        }

        float scale = GetScale();
        if (!Mathf.Approximately(scale, _appliedScale))
        {
            _panelSettings.scale = scale;
            _appliedScale = scale;
        }

        ClampRect(scale);
        ApplyRect();
        UpdateChrome();

        if (_listDirty)
        {
            RebuildList();
        }
    }

    private void ApplyRect()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ApplyRect", LogSeconds,
                $"ReportWindow.ApplyRect: _window={_window}, _rect={_rect}");
        }

        IStyle s = _window.style;
        s.left = _rect.x;
        s.top = _rect.y;
        s.width = _rect.width;
        s.height = _rect.height;
    }

    /// <summary>
    ///     Everything that is cheap to set again every frame: texts, which body is shown, button states.
    /// </summary>
    private void UpdateChrome()
    {
        bool hasData = _data != null;
        SetDisplay(_emptyBody, !hasData);
        SetDisplay(_reportBody, hasData);
        if (hasData)
        {
            UpdateTiles();
            UpdateTabs();
        }
        else
        {
            string message = string.IsNullOrEmpty(_message) ? "No data yet." : _message;
            _emptyLabel.text = _awaiting ? "Loading the weekly report..." : message;
        }

        UpdateFooter(hasData);
        if (_refreshButton.SetEnabled(!_awaiting && Time.unscaledTime - _lastRequestTime >= RefreshCooldownSeconds))
        {
            SkinElement(_refreshButton.Element);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateChrome", LogSeconds,
                $"ReportWindow.UpdateChrome: hasData={hasData}, awaiting={_awaiting}");
        }
    }

    private void UpdateTiles()
    {
        _subtitleLabel.text = _subtitleText;
        _nextReportLabel.text = _nextReportText;

        _tileValues[0].text = _tileJoined;
        _tileValues[1].text = _tileKills;
        _tileValues[DeathsTile].text = _tileDeaths;
        _tileValues[BossesTile].text = _tileBosses;
        _tileValues[TopDamageTile].text = _tileTopValue;
        _tileCaptions[TopDamageTile].text = _tileTopCaption;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateTiles", LogSeconds,
                $"ReportWindow.UpdateTiles: joined={_tileJoined}, kills={_tileKills}, deaths={_tileDeaths}");
        }
    }

    private void UpdateTabs()
    {
        _tabButtons[TabPlayers].Element.text = _tabPlayersLabel;
        _tabButtons[TabBosses].Element.text = _tabBossesLabel;
        for (int i = 0; i < TabCount; i++)
        {
            bool active = _tab == i;
            if (_tabStyledActive[i] != active)
            {
                _tabButtons[i].Element.EnableInClassList("vdr-tab-active", active);
                _tabStyledActive[i] = active;
                SkinElement(_tabButtons[i].Element);
            }
        }

        _legendLabel.text = LegendFor(_tab);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateTabs", LogSeconds, $"ReportWindow.UpdateTabs: tab={_tab}");
        }
    }

    /// <summary>When something went wrong with the last refresh, the footer says so instead of its two lines.</summary>
    private void UpdateFooter(bool hasData)
    {
        bool showWarn = hasData && !string.IsNullOrEmpty(_message) && !_awaiting;
        SetDisplay(_warnLabel, showWarn);
        SetDisplay(_footerInfo, !showWarn);
        if (showWarn)
        {
            _warnLabel.text = _message;
        }
        else
        {
            UpdateFooterInfo();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateFooter", LogSeconds,
                $"ReportWindow.UpdateFooter: showWarn={showWarn}, message={_message}");
        }
    }

    private void UpdateFooterInfo()
    {
        bool optedOut = ReportConfig.ClientEnabled != null && !ReportConfig.ClientEnabled.Value;
        _statusLabel.text = _awaiting ? Loc.T("vdr_refreshing") : _updatedText;
        _hintLabel.text = optedOut
            ? "You opted out of the report: your kills and deaths are not counted."
            : "Mob kills and damage are counted for players running the mod.";

        if (_keysRow != null)
        {
            // Modern style: key hints instead of the standing note; the opt-out note still replaces them.
            SetDisplay(_hintLabel, optedOut);
            SetDisplay(_keysRow, !optedOut);
            UpdateToggleKeyHint();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateFooterInfo", LogSeconds,
                $"ReportWindow.UpdateFooterInfo: optedOut={optedOut}, status={_statusLabel.text}");
        }
    }

    /// <summary>Modern style: shows the key that opens and closes the window (hidden when it is set to None).</summary>
    private void UpdateToggleKeyHint()
    {
        if (_toggleKeyLabel == null || _toggleKeyGroup == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.UpdateToggleKeyHint:135", LogSeconds,
                    $"ReportWindow.UpdateToggleKeyHint: returns (line 135) - when _toggleKeyLabel == null || " +
                    $"_toggleKeyGroup == null: _toggleKeyLabel={_toggleKeyLabel}, _toggleKeyGroup={_toggleKeyGroup}");
            }

            return;
        }

        KeyboardShortcut shortcut =
            ReportConfig.WindowKey != null ? ReportConfig.WindowKey.Value : KeyboardShortcut.Empty;
        bool hasKey = shortcut.MainKey != KeyCode.None;

        SetDisplay(_toggleKeyGroup, hasKey);
        if (hasKey)
        {
            _toggleKeyLabel.text = shortcut.ToString();
        }
    }

    private static void SetDisplay(VisualElement element, bool visible)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SetDisplay", LogSeconds,
                $"ReportWindow.SetDisplay(element={element}, visible={visible})");
        }

        element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
    }

    // ---------------------------------------------------------------- creating the panel

    /// <summary>
    ///     Creates the runtime panel and the window's element tree once. False (after a log line) when that failed.
    /// </summary>
    private bool EnsureUi()
    {
        if (_window != null && _document != null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.EnsureUi:160", LogSeconds,
                    $"ReportWindow.EnsureUi: returns true (line 160) - when _window != null && _document != null: " +
                    $"_window={_window}, _document={_document}");
            }

            return true;
        }

        try
        {
            BuildUi();
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.EnsureUi:165", LogSeconds,
                        $"ReportWindow.EnsureUi: returns true (line 165) - returns {true}");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Panel.164: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not create the weekly report window (UI Toolkit).", ex);
            DestroyUi();
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.EnsureUi:171", LogSeconds,
                        $"ReportWindow.EnsureUi: returns false (line 171) - returns {false}");
                }

                return false;
            }
        }
    }

    /// <summary>The look the player chose (Classic when the setting is not available yet).</summary>
    private static ReportWindowStyle CurrentStyle()
    {
        {
            ReportWindowStyle currentStyle = ReportConfig.WindowStyle != null
                ? ReportConfig.WindowStyle.Value
                : ReportWindowStyle.Classic;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CurrentStyle:179", LogSeconds,
                    $"ReportWindow.CurrentStyle: returns {currentStyle} (line 179)");
            }

            return currentStyle;
        }
    }

    private void BuildUi()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.BuildUi", LogSeconds,
                $"ReportWindow.BuildUi: _builtStyle={_builtStyle}, _modern={_modern}");
        }

        _builtStyle = CurrentStyle();
        _modern = _builtStyle == ReportWindowStyle.Modern;

        _font = LoadFont();

        // A runtime panel needs a PanelSettings. It has no theme style sheet (there is none to load without an asset
        // bundle); the look comes from ReportStyleSheet, so the theme is not needed. Unity may log a warning about the
        // missing theme once; it is harmless here.
        _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        _panelSettings.hideFlags = HideFlags.HideAndDontSave;
        _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
        _appliedScale = GetScale();
        _panelSettings.scale = _appliedScale;
        _panelSettings.sortingOrder = PanelSortingOrder;
        _panelSettings.clearColor = false;
        _panelSettings.targetDisplay = 0;

        _uiObject = new GameObject("ValheimDiscordRelay.ReportWindow");
        _uiObject.transform.SetParent(transform, false);

        _document = _uiObject.AddComponent<UIDocument>();
        _document.panelSettings = _panelSettings;

        VisualElement root = _document.rootVisualElement;
        if (root == null)
        {
            throw new InvalidOperationException("The UI document has no root element.");
        }

        // The root covers the screen: it must never take clicks away from the game.
        root.pickingMode = PickingMode.Ignore;

        _window = CreateWindowTree();
        root.Add(_window);

        LoadStyles();
        SkinTree(_window);

        RelayDiagnostics.Info("[Report] The weekly report window uses UI Toolkit (" + _builtStyle + " style, font: " +
                              (_font != null ? _font.name : "Unity default") + ", " +
                              (_styles != null
                                  ? _styles.RuleCount.ToString(Inv) + " style rules"
                                  : "emergency colours") + ").");
    }

    private void DestroyUi()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.DestroyUi", LogSeconds,
                $"ReportWindow.DestroyUi: _uiObject={_uiObject}, _panelSettings={_panelSettings}");
        }

        if (_uiObject != null)
        {
            Destroy(_uiObject);
        }

        if (_panelSettings != null)
        {
            Destroy(_panelSettings);
        }

        _uiObject = null;
        _panelSettings = null;
        _document = null;
        _window = null;
        _titleBar = null;
        _keysRow = null;
        _toggleKeyGroup = null;
        _toggleKeyLabel = null;
        _scroll = null;
        _styles = null;
        _styleStamp = DateTimeOffset.MinValue;
        _builtTab = -1;
        _appliedScale = -1f;
        Array.Clear(_tabStyledActive, 0, _tabStyledActive.Length);
    }

    /// <summary>
    ///     The font the IMGUI window used (Unity's built-in one), so the text looks the same. Null lets UI Toolkit pick
    ///     its own.
    /// </summary>
    private static Font LoadFont()
    {
        Font font = null;

        try
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Panel.259: caught {caught.GetType().FullName}: {caught.Message}");
            }
            // Tried the next source below.
        }

        if (font == null)
        {
            try
            {
                font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Liberation Sans", "DejaVu Sans" },
                    FontSize);
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportWindow.Panel.271: caught {caught.GetType().FullName}: {caught.Message}");
                }
                // Falls back to UI Toolkit's default font.
            }
        }

        {
            Font loadFont = font;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.LoadFont:280", LogSeconds,
                    $"ReportWindow.LoadFont: returns {loadFont} (line 280)");
            }

            return loadFont;
        }
    }

    // ---------------------------------------------------------------- style sheet

    /// <summary>
    ///     Where the player's style sheet lives: next to the BepInEx config file. Null when that is unknown.
    /// </summary>
    private string StylePath()
    {
        string configFile = ModSettings.File != null ? ModSettings.File.ConfigFilePath : null;
        string directory = string.IsNullOrEmpty(configFile) ? null : Path.GetDirectoryName(configFile);

        {
            string stylePath = string.IsNullOrEmpty(directory)
                ? null
                : Path.Combine(directory, ReportDefaultStyle.FileNameFor(_builtStyle));
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.StylePath:292", LogSeconds,
                    $"ReportWindow.StylePath: returns {stylePath} (line 292)");
            }

            return stylePath;
        }
    }

    /// <summary>Expected outcome: the legend text under the list of the tab (empty for an unknown tab).</summary>
    private static string LegendFor(int tab)
    {
        string legend;
        switch (tab)
        {
            case TabPlayers:
                legend = Loc.T("vdr_legend_players");
                break;
            case TabBosses:
                legend = Loc.T("vdr_legend_bosses");
                break;
            case TabMobsKilled:
                legend = Loc.T("vdr_legend_mobs");
                break;
            case TabKillerMobs:
                legend = Loc.T("vdr_legend_killers");
                break;
            case TabDeathCauses:
                legend = Loc.T("vdr_legend_causes");
                break;
            default:
                legend = string.Empty;
                break;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"ReportWindow.LegendFor: returns '{legend}' for tab {tab}");
        }

        return legend;
    }
}
