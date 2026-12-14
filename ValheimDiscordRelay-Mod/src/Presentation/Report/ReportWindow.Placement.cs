// ReportWindow.Placement.cs - Opening: the size is the one the player left the window at (or the compact default), ...

using System;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public sealed partial class ReportWindow
{
    private const float Number0p01 = 0.01f;
    private const float Number44 = 44f;
    private const float Number122 = 12f;

    // ---------------------------------------------------------------- window placement

    /// <summary>
    ///     Opening: the size is the one the player left the window at (or the compact default), and never less than the
    ///     content needs; the position is remembered between openings (centred the first time).
    /// </summary>
    private void PositionWindow()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.PositionWindow", Number2,
                $"ReportWindow.PositionWindow: _resizing={_resizing}, _dragging={_dragging}");
        }

        LoadPreferredSize();

        float scale = GetScale();
        float availableWidth = Screen.width / scale;
        float availableHeight = Screen.height / scale;

        _resizing = false;
        _dragging = false;
        _lastHeight = 0f;

        // Size first, so the window can be centred with its real size.
        ClampRect(scale);

        if (!_rectPlaced)
        {
            _rect.x = (availableWidth - _rect.width) * Number0p5;
            _rect.y = (availableHeight - _rect.height) * Number0p5;
            _rectPlaced = true;
        }

        ClampRect(scale);
    }

    /// <summary>
    ///     Reads the size the player left the window at last time. 0 (never resized) means the default.
    /// </summary>
    private void LoadPreferredSize()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.LoadPreferredSize", Number2,
                $"ReportWindow.LoadPreferredSize: _prefWidth={_prefWidth}, _prefHeight={_prefHeight}");
        }

        float width = ReportConfig.WindowWidth != null ? ReportConfig.WindowWidth.Value : 0f;
        float height = ReportConfig.WindowHeight != null ? ReportConfig.WindowHeight.Value : 0f;

        _prefWidth = width >= 1f ? width : DefaultWidth;
        _prefHeight = height >= 1f ? height : DefaultHeight;
    }

    /// <summary>
    ///     Saves the size the player gave the window, so it is the same next time (also after restarting the game).
    /// </summary>
    private void SavePreferredSize()
    {
        try
        {
            ConfigEntry<float> widthEntry = ReportConfig.WindowWidth;
            ConfigEntry<float> heightEntry = ReportConfig.WindowHeight;
            if (widthEntry == null || heightEntry == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.SavePreferredSize:72", Number2,
                        $"ReportWindow.SavePreferredSize: returns (line 72) - when widthEntry == null || heightEntry " +
                        $"== null: widthEntry={widthEntry}, heightEntry={heightEntry}");
                }

                return;
            }

            float width = Mathf.Round(_prefWidth);
            float height = Mathf.Round(_prefHeight);

            if (Mathf.Approximately(widthEntry.Value, width) && Mathf.Approximately(heightEntry.Value, height))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.SavePreferredSize:78", Number2,
                        $"ReportWindow.SavePreferredSize: returns (line 78) - when " +
                        $"Mathf.Approximately(widthEntry.Value, width) && Mathf.Approximately(heightEntry.: " +
                        $"widthEntry.Value={widthEntry.Value}, width={width}, " +
                        $"heightEntry.Value={heightEntry.Value}, height={height}");
                }

                return;
            }

            // One write to the file for both values.
            ConfigFile file = ModSettings.File;
            bool saveOnSet = file.SaveOnConfigSet;
            file.SaveOnConfigSet = false;

            try
            {
                widthEntry.Value = width;
                heightEntry.Value = height;
            }
            finally
            {
                file.SaveOnConfigSet = saveOnSet;
            }

            file.Save();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Placement.96: caught {ex.GetType().FullName}: {ex.Message}");
            }

            ReportFailure(ex);
        }
    }

    /// <summary>
    ///     The tabs that have no column header of their own above the list (their tables, if any, carry their own
    ///     headers), so their list starts higher.
    /// </summary>
    private bool TabIsRankings()
    {
        {
            bool tabIsRankings = _tab == TabMobsKilled || _tab == TabKillerMobs || _tab == TabDeathCauses;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.TabIsRankings:110", Number2,
                    $"ReportWindow.TabIsRankings: returns {tabIsRankings} (line 110)");
            }

            return tabIsRankings;
        }
    }

    /// <summary>
    ///     How tall what the current tab shows is, as a list (rows, or blocks of rows). Zero without data.
    /// </summary>
    private float ContentHeight()
    {
        if (_data == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.ContentHeight:120", Number2,
                    $"ReportWindow.ContentHeight: returns 0f (line 120) - when _data == null: _data={_data}");
            }

            return 0f;
        }

        switch (_tab)
        {
            case TabBosses:
            {
                float contentHeight = _bossRows.Count * BossRowHeight;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ContentHeight:125", Number2,
                        $"ReportWindow.ContentHeight: returns {contentHeight} (line 125)");
                }

                return contentHeight;
            }

            case TabMobsKilled:
            {
                float contentHeightResult = MobsKilledContentHeight();
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ContentHeight:128", Number2,
                        $"ReportWindow.ContentHeight: returns {contentHeightResult} (line 128)");
                }

                return contentHeightResult;
            }

            case TabKillerMobs:
            {
                float contentHeightValue = KillerMobsContentHeight();
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ContentHeight:131", Number2,
                        $"ReportWindow.ContentHeight: returns {contentHeightValue} (line 131)");
                }

                return contentHeightValue;
            }

            case TabDeathCauses:
            {
                float contentHeight2 = DeathCausesContentHeight();
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ContentHeight:134", Number2,
                        $"ReportWindow.ContentHeight: returns {contentHeight2} (line 134)");
                }

                return contentHeight2;
            }

            case TabHighestHits:
            {
                float contentHeight3 = _hitRows.Count * RowHeight;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ContentHeight:137", Number2,
                        $"ReportWindow.ContentHeight: returns {contentHeight3} (line 137)");
                }

                return contentHeight3;
            }

            default:
            {
                float contentHeight4 = _rows.Count * RowHeight + (_data.HiddenPlayers > 0 ? RowHeight : 0f);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ContentHeight:140", Number2,
                        $"ReportWindow.ContentHeight: returns {contentHeight4} (line 140)");
                }

                return contentHeight4;
            }
        }
    }

    /// <summary>
    ///     The smallest height at which nothing the current tab shows is cut off: the fixed parts (title, tiles, tabs,
    ///     column header, footer) plus the list. A long list scrolls, so it counts for at most MaxRequiredListHeight; a
    ///     short one still gets MinListHeight so the list is never squeezed to nothing.
    /// </summary>
    private float RequiredHeight()
    {
        if (_data == null)
        {
            float requiredHeight = EmptyBodyTop + EmptyBodyHeight + FooterHeight + 4f + 2f * Frame;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.RequiredHeight:153", Number2,
                    $"ReportWindow.RequiredHeight: returns {requiredHeight} (line 153)");
            }

            return requiredHeight;
        }

        float top = TabIsRankings() ? HeaderTop : ListTop;
        float list = Mathf.Clamp(ContentHeight(), MinListHeight, MaxRequiredListHeight);
        {
            float requiredHeightResult = top + list + FooterHeight + 4f + 2f * Frame;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.RequiredHeight:157", Number2,
                    $"ReportWindow.RequiredHeight: returns {requiredHeightResult} (line 157)");
            }

            return requiredHeightResult;
        }
    }

    /// <summary>
    ///     Applies the chosen size (or the larger one the content needs) and keeps the window on the screen: at least
    ///     the title bar stays visible, so the window can always be dragged back.
    /// </summary>
    private void ClampRect(float scale)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ClampRect", Number2, $"ReportWindow.ClampRect(scale={scale})");
        }

        float availableWidth = Screen.width / scale;
        float availableHeight = Screen.height / scale;
        const float minVisible = 80f;

        float maxWidth = Mathf.Max(1f, availableWidth - 24f);
        float maxHeight = Mathf.Max(1f, availableHeight - 24f);
        float minWidth = Mathf.Min(MinWidth, maxWidth);
        float minHeight = Mathf.Min(RequiredHeight(), maxHeight);

        // While a grip is being dragged the drag decides the size; otherwise it is what the player chose.
        if (!_resizing)
        {
            _rect.width = _prefWidth;
            _rect.height = _prefHeight;
        }

        _rect.width = Mathf.Clamp(_rect.width, minWidth, maxWidth);
        _rect.height = Mathf.Clamp(_rect.height, minHeight, maxHeight);

        // A tab whose content needs more room must not push the bottom (and the buttons) off the screen.
        if (!_resizing && _lastHeight > 0f && _rect.height > _lastHeight + Number0p5 &&
            _rect.yMax > availableHeight - Number12)
        {
            _rect.y = Mathf.Max(0f, availableHeight - Number122 - _rect.height);
        }

        _lastHeight = _rect.height;

        _rect.x = Mathf.Clamp(_rect.x, minVisible - _rect.width, availableWidth - minVisible);
        _rect.y = Mathf.Clamp(_rect.y, 0f, Mathf.Max(0f, availableHeight - Number44));
    }

    private static float GetScale()
    {
        float configured = ReportConfig.WindowScale != null ? ReportConfig.WindowScale.Value : 0f;

        // 0 = automatic: 1.0 at 1080p, bigger on taller screens so the text stays readable.
        if (configured <= Number0p01)
        {
            float clamp = Mathf.Clamp(Screen.height / 1080f, 0.85f, 2f);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.GetScale:203", Number2,
                    $"ReportWindow.GetScale: returns {clamp} (line 203)");
            }

            return clamp;
        }

        {
            float getScale = Mathf.Clamp(configured, 0.7f, 2f);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.GetScale:205", Number2,
                    $"ReportWindow.GetScale: returns {getScale} (line 205)");
            }

            return getScale;
        }
    }

    // ---------------------------------------------------------------- dragging and resizing

    private void OnTitlePointerDown(PointerDownEvent evt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnTitlePointerDown(evt={evt})");
        }

        if (evt.button != 0 || IsInsideButton(evt.target as VisualElement))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindow.OnTitlePointerDown: returns (line 214) - inputs (evt={evt})");
            }

            return;
        }

        _dragging = true;
        _dragStartPointer = evt.position;
        _dragStartRect = _rect;
        _titleBar.CapturePointer(evt.pointerId);
        evt.StopPropagation();
    }

    private void OnTitlePointerMove(PointerMoveEvent evt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnTitlePointerMove(evt={evt})");
        }

        if (!_dragging || !_titleBar.HasPointerCapture(evt.pointerId))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindow.OnTitlePointerMove: returns (line 227) - inputs (evt={evt})");
            }

            return;
        }

        Vector2 pointer = evt.position;
        _rect.x = _dragStartRect.x + (pointer.x - _dragStartPointer.x);
        _rect.y = _dragStartRect.y + (pointer.y - _dragStartPointer.y);
        evt.StopPropagation();
    }

    private void OnTitlePointerUp(PointerUpEvent evt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnTitlePointerUp(evt={evt})");
        }

        if (_titleBar.HasPointerCapture(evt.pointerId))
        {
            _titleBar.ReleasePointer(evt.pointerId);
        }

        _dragging = false;
    }
}
