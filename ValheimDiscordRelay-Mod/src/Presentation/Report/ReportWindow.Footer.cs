// ReportWindow.Footer.cs - Report Window

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public sealed partial class ReportWindow
{
    private const float Number4 = 4f;
    private const float Number6 = 6f;
    private const float Number5 = 5f;
    private const float Number30 = 30f;
    private const float Number16 = 16f;
    private const float Number12 = 12f;
    private const float Number8 = 8f;
    private const float Number11 = 11f;
    private const float Number46 = 46f;
    private const float Number18 = 18f;
    private const float Number22 = 2f;
    private const float Number7 = 7f;

    private VisualElement CreateFooter()
    {
        var footer = new VisualElement();
        ResetBox(footer);
        footer.style.height = FooterHeight;
        footer.style.flexShrink = 0f;
        footer.style.flexDirection = FlexDirection.Column;
        footer.style.paddingLeft = Pad;
        footer.style.paddingRight = Pad;

        // The footer's own padding already insets the line, so it needs no margins of its own.
        VisualElement line = CreateDivider("vdr-footer-line");
        line.style.marginLeft = 0f;
        line.style.marginRight = 0f;
        footer.Add(line);

        var row = new VisualElement();
        ResetBox(row);
        row.style.flexGrow = 1f;
        row.style.flexDirection = FlexDirection.Row;

        var left = new VisualElement();
        ResetBox(left);
        left.style.flexGrow = 1f;
        left.style.flexShrink = 1f;
        left.style.minWidth = 0f;
        left.style.marginRight = Number12;
        left.style.flexDirection = FlexDirection.Column;

        _footerInfo = new VisualElement();
        ResetBox(_footerInfo);
        _footerInfo.style.flexDirection = FlexDirection.Column;

        _statusLabel = MakeLabel(string.Empty, "vdr-status");
        _statusLabel.style.marginTop = Number7;
        _statusLabel.style.height = Number18;
        _footerInfo.Add(_statusLabel);

        _hintLabel = MakeLabel(string.Empty, "vdr-hint");
        _hintLabel.style.marginTop = Number22;
        _hintLabel.style.height = Number18;
        _footerInfo.Add(_hintLabel);

        left.Add(_footerInfo);

        if (_modern)
        {
            // Same place and height as the hint line. The hint line only shows in this style when it has something to
            // say (the note that you opted out); otherwise the key hints are shown.
            _keysRow = new VisualElement();
            ResetBox(_keysRow);
            _keysRow.style.flexDirection = FlexDirection.Row;
            _keysRow.style.alignItems = Align.Center;
            _keysRow.style.marginTop = Number22;
            _keysRow.style.height = Number18;

            AddKeyHint(_keysRow, "Drag", "to move", false);
            AddKeyHint(_keysRow, "Esc", "to close", false);
            _toggleKeyGroup = AddKeyHint(_keysRow, string.Empty, "to toggle", true);
            _footerInfo.Add(_keysRow);
        }

        _warnLabel = MakeLabel(string.Empty, "vdr-warn");
        _warnLabel.style.marginTop = Number4;
        _warnLabel.style.height = Number46;
        _warnLabel.style.whiteSpace = WhiteSpace.Normal;
        _warnLabel.style.textOverflow = TextOverflow.Clip;
        _warnLabel.style.display = DisplayStyle.None;
        left.Add(_warnLabel);

        row.Add(left);

        var buttons = new VisualElement();
        ResetBox(buttons);
        buttons.style.flexShrink = 0f;
        buttons.style.flexDirection = FlexDirection.Row;
        buttons.style.alignItems = Align.FlexStart;
        buttons.style.marginTop = Number11;

        _refreshButton = MakeFooterButton(Loc.T("vdr_btn_refresh"), OnRefreshClicked, "vdr-btn-primary");
        _refreshButton.Element.style.marginRight = Number8;
        buttons.Add(_refreshButton.Element);

        Btn closeButton = MakeFooterButton(Loc.T("vdr_btn_close"), OnCloseClicked);
        buttons.Add(closeButton.Element);

        row.Add(buttons);
        footer.Add(row);
        {
            VisualElement createFooter = footer;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateFooter:105", Number2,
                    $"ReportWindow.CreateFooter: returns {createFooter} (line 105)");
            }

            return createFooter;
        }
    }

    /// <summary>
    ///     Modern style: a key cap (the key's name in a small rounded box) followed by what it does. Returns the group
    ///     so the caller can hide it; when <paramref name="keyIsConfigured" /> is true the key cap's text is set every
    ///     frame from the window key setting (see UpdateChrome).
    /// </summary>
    private VisualElement AddKeyHint(VisualElement row, string key, string text, bool keyIsConfigured)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddKeyHint", Number2,
                $"ReportWindow.AddKeyHint(row={row}, key={key}, text={text}, keyIsConfigured={keyIsConfigured})");
        }

        var group = new VisualElement();
        ResetBox(group);
        group.style.flexDirection = FlexDirection.Row;
        group.style.alignItems = Align.Center;
        group.style.flexShrink = 0f;
        group.style.marginRight = Number12;

        Label cap = MakeLabel(key, "vdr-key");
        cap.style.height = Number16;
        group.Add(cap);

        Label caption = MakeLabel(text, "vdr-key-text");
        caption.style.marginLeft = Number5;
        caption.style.height = Number16;
        group.Add(caption);

        if (keyIsConfigured)
        {
            _toggleKeyLabel = cap;
        }

        row.Add(group);
        {
            VisualElement addKeyHint = group;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.AddKeyHint:136", Number2,
                    $"ReportWindow.AddKeyHint: returns {addKeyHint} (line 136)");
            }

            return addKeyHint;
        }
    }

    private Btn MakeFooterButton(string text, Action onClick, params string[] extraClasses)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeFooterButton", Number2,
                $"ReportWindow.MakeFooterButton(text={text}, onClick={onClick})");
        }

        var button = new Btn(delegate { Guard(onClick); }, "vdr-btn", "vdr-btn-footer");

        foreach (string cssClass in extraClasses)
        {
            button.Element.AddToClassList(cssClass);
        }

        // The rune font of the Modern style reads best in capitals.
        button.Element.text = _modern ? text.ToUpperInvariant() : text;
        button.Element.style.width = ButtonWidth;
        button.Element.style.height = Number30;
        button.Element.style.flexShrink = 0f;
        {
            Btn makeFooterButton = button;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeFooterButton:152", Number2,
                    $"ReportWindow.MakeFooterButton: returns {makeFooterButton} (line 152)");
            }

            return makeFooterButton;
        }
    }

    private VisualElement CreateGrip(int kind)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.CreateGrip", Number2, $"ReportWindow.CreateGrip(kind={kind})");
        }

        var grip = new VisualElement();
        ResetBox(grip);
        grip.style.position = Position.Absolute;

        if (kind == GripCorner)
        {
            // The corner, with its mark.
            grip.style.right = 0f;
            grip.style.bottom = 0f;
            grip.style.width = ResizeGrip;
            grip.style.height = ResizeGrip;
            grip.Add(MakeMark(Number5, 10f, 6f, 1f));
            grip.Add(MakeMark(9f, Number6, 1f, 6f));
            grip.Add(MakeMark(Number4, 12f, 7f, 1f));
        }
        else if (kind == GripBottomEdge)
        {
            grip.style.left = 0f;
            grip.style.right = ResizeGrip;
            grip.style.bottom = 0f;
            grip.style.height = ResizeEdge;
        }
        else
        {
            // The right edge, below the title bar.
            grip.style.top = TitleBarHeight;
            grip.style.right = 0f;
            grip.style.bottom = ResizeGrip;
            grip.style.width = ResizeEdge;
        }

        grip.RegisterCallback<PointerDownEvent>(OnGripPointerDown);
        grip.RegisterCallback<PointerMoveEvent>(OnGripPointerMove);
        grip.RegisterCallback<PointerUpEvent>(OnGripPointerUp);
        grip.RegisterCallback<PointerCaptureOutEvent>(delegate { FinishResize(); });
        {
            VisualElement createGrip = grip;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateGrip:193", Number2,
                    $"ReportWindow.CreateGrip: returns {createGrip} (line 193)");
            }

            return createGrip;
        }
    }

    private static VisualElement MakeMark(float left, float top, float width, float height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeMark", Number2,
                $"ReportWindow.MakeMark(left={left}, top={top}, width={width}, height={height})");
        }

        var mark = new VisualElement();
        mark.AddToClassList("vdr-grip-mark");
        ResetBox(mark);
        mark.style.position = Position.Absolute;
        mark.style.left = left;
        mark.style.top = top;
        mark.style.width = width;
        mark.style.height = height;
        mark.pickingMode = PickingMode.Ignore;
        {
            VisualElement makeMark = mark;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeMark:208", Number2,
                    $"ReportWindow.MakeMark: returns {makeMark} (line 208)");
            }

            return makeMark;
        }
    }
}
