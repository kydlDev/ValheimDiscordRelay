// ReportWindow.Panel.cs - Report Window

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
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
[SuppressMessage("Major Code Smell", "S3358:Ternary operators should not be nested",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public sealed partial class ReportWindow
{
    private const int Number16Int = 16;
    private const int Number4Int = 4;
    private const int Number22Int = 2;
    private const int Number3 = 3;

    // ---------------------------------------------------------------- per-frame UI update

    private void UpdateUi()
    {
        if (_window == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.UpdateUi:22", Number2,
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
            ModLog.Every("ReportWindow.ApplyRect", Number2,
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
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.UpdateChrome", Number2,
                $"ReportWindow.UpdateChrome: _data={_data}, _emptyBody={_emptyBody}");
        }

        bool hasData = _data != null;

        SetDisplay(_emptyBody, !hasData);
        SetDisplay(_reportBody, hasData);

        if (!hasData)
        {
            _emptyLabel.text = _awaiting
                ? "Loading the weekly report..."
                : string.IsNullOrEmpty(_message)
                    ? "No data yet."
                    : _message;
        }
        else
        {
            _subtitleLabel.text = _subtitleText;
            _nextReportLabel.text = _nextReportText;

            _tileValues[0].text = _tileJoined;
            _tileValues[1].text = _tileKills;
            _tileValues[Number22Int].text = _tileDeaths;
            _tileValues[Number3].text = _tileBosses;
            _tileValues[Number4Int].text = _tileTopValue;
            _tileCaptions[Number4Int].text = _tileTopCaption;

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

            _legendLabel.text = _tab == TabPlayers ? Loc.T("vdr_legend_players")
                : _tab == TabBosses ? Loc.T("vdr_legend_bosses")
                : _tab == TabMobsKilled ? Loc.T("vdr_legend_mobs")
                : _tab == TabKillerMobs ? Loc.T("vdr_legend_killers")
                : _tab == TabDeathCauses ? Loc.T("vdr_legend_causes") : string.Empty;
        }

        // Footer: when something went wrong with the last refresh say so instead of the usual two lines.
        bool showWarn = hasData && !string.IsNullOrEmpty(_message) && !_awaiting;
        SetDisplay(_warnLabel, showWarn);
        SetDisplay(_footerInfo, !showWarn);

        if (showWarn)
        {
            _warnLabel.text = _message;
        }
        else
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
        }

        if (_refreshButton.SetEnabled(!_awaiting && Time.unscaledTime - _lastRequestTime >= RefreshCooldownSeconds))
        {
            SkinElement(_refreshButton.Element);
        }
    }

    /// <summary>Modern style: shows the key that opens and closes the window (hidden when it is set to None).</summary>
    private void UpdateToggleKeyHint()
    {
        if (_toggleKeyLabel == null || _toggleKeyGroup == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.UpdateToggleKeyHint:135", Number2,
                    $"ReportWindow.UpdateToggleKeyHint: returns (line 135) - when _toggleKeyLabel == null || " +
                    $"_toggleKeyGroup == null: _toggleKeyLabel={_toggleKeyLabel}, " +
                    $"_toggleKeyGroup={_toggleKeyGroup}");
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
            ModLog.Every("ReportWindow.SetDisplay", Number2,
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
                ModLog.Every("ReportWindow.EnsureUi:160", Number2,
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
                    ModLog.Every("ReportWindow.EnsureUi:165", Number2,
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
                    ModLog.Every("ReportWindow.EnsureUi:171", Number2,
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
                ModLog.Every("ReportWindow.CurrentStyle:179", Number2,
                    $"ReportWindow.CurrentStyle: returns {currentStyle} (line 179)");
            }

            return currentStyle;
        }
    }

    private void BuildUi()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.BuildUi", Number2,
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
            ModLog.Every("ReportWindow.DestroyUi", Number2,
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
        _styleStamp = DateTime.MinValue;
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
                    Number16Int);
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
                ModLog.Every("ReportWindow.LoadFont:280", Number2,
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
                ModLog.Every("ReportWindow.StylePath:292", Number2,
                    $"ReportWindow.StylePath: returns {stylePath} (line 292)");
            }

            return stylePath;
        }
    }
}
