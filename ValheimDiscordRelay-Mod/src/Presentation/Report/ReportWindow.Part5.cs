// ReportWindow.Part5.cs - more members of ReportWindow (class split: no class over 500 lines)

using System;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    private bool IsInsideButton(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.IsInsideButton(element={element})");
        }

        while (element != null && element != _titleBar)
        {
            if (element is Button)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ReportWindow.IsInsideButton: returns true (line 250) - inputs (element={element})");
                }

                return true;
            }

            element = element.parent;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindow.IsInsideButton: returns false (line 255) - inputs (element={element})");
            }

            return false;
        }
    }

    private void OnGripPointerDown(PointerDownEvent evt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnGripPointerDown(evt={evt})");
        }

        var grip = evt.currentTarget as VisualElement;
        if (evt.button != 0 || grip == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindow.OnGripPointerDown: returns (line 263) - inputs (evt={evt})");
            }

            return;
        }

        _resizing = true;
        _resizeStartPointer = evt.position;
        _resizeStartRect = _rect;
        grip.CapturePointer(evt.pointerId);
        evt.StopPropagation();
    }

    private void OnGripPointerMove(PointerMoveEvent evt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnGripPointerMove(evt={evt})");
        }

        var grip = evt.currentTarget as VisualElement;
        if (!_resizing || grip == null || !grip.HasPointerCapture(evt.pointerId))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportWindow.OnGripPointerMove: returns (line 277) - inputs (evt={evt})");
            }

            return;
        }

        // Pointer positions are in panel units, which are the units the window rectangle is in: no scaling needed.
        Vector2 pointer = evt.position;
        float dx = pointer.x - _resizeStartPointer.x;
        float dy = pointer.y - _resizeStartPointer.y;

        float scale = Mathf.Max(0.01f, GetScale());
        float availableWidth = Screen.width / scale;
        float availableHeight = Screen.height / scale;

        // Never smaller than the content needs, never bigger than the screen.
        float minWidth = Mathf.Min(MinWidth, Mathf.Max(1f, availableWidth - 24f));
        float minHeight = RequiredHeight();
        float maxWidth = Mathf.Max(minWidth, availableWidth - _resizeStartRect.x - 12f);
        float maxHeight = Mathf.Max(minHeight, availableHeight - _resizeStartRect.y - 12f);

        _rect.width = Mathf.Clamp(_resizeStartRect.width + dx, minWidth, maxWidth);
        _rect.height = Mathf.Clamp(_resizeStartRect.height + dy, minHeight, maxHeight);
        evt.StopPropagation();
    }

    private void OnGripPointerUp(PointerUpEvent evt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportWindow.OnGripPointerUp(evt={evt})");
        }

        var grip = evt.currentTarget as VisualElement;
        if (grip != null && grip.HasPointerCapture(evt.pointerId))
        {
            grip.ReleasePointer(evt.pointerId);
        }

        FinishResize();
    }

    private void FinishResize()
    {
        if (!_resizing)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.FinishResize:313", 2d,
                    $"ReportWindow.FinishResize: returns (line 313) - when !_resizing: _resizing={_resizing}");
            }

            return;
        }

        _resizing = false;

        // Only a real resize is remembered: a click on a grip that moved nothing must not turn a temporary enlargement
        // (more content than usual) into the player's chosen size.
        if (Mathf.Abs(_rect.width - _resizeStartRect.width) > 0.5f ||
            Mathf.Abs(_rect.height - _resizeStartRect.height) > 0.5f)
        {
            _prefWidth = _rect.width;
            _prefHeight = _rect.height;
            SavePreferredSize();
        }
    }
}
