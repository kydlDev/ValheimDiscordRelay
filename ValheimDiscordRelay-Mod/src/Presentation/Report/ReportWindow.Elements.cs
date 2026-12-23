// ReportWindow.Elements.cs - Gives an element a known starting point: no margin, padding, border or rounded ...

using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    // ---------------------------------------------------------------- element helpers

    /// <summary>
    ///     Gives an element a known starting point: no margin, padding, border or rounded corners, whatever a theme
    ///     would say.
    /// </summary>
    private static void ResetBox(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.ResetBox", LogSeconds, $"ReportWindow.ResetBox(element={element})");
        }

        IStyle s = element.style;
        s.marginLeft = 0f;
        s.marginRight = 0f;
        s.marginTop = 0f;
        s.marginBottom = 0f;
        s.paddingLeft = 0f;
        s.paddingRight = 0f;
        s.paddingTop = 0f;
        s.paddingBottom = 0f;
        s.borderLeftWidth = 0f;
        s.borderRightWidth = 0f;
        s.borderTopWidth = 0f;
        s.borderBottomWidth = 0f;
        s.borderTopLeftRadius = 0f;
        s.borderTopRightRadius = 0f;
        s.borderBottomLeftRadius = 0f;
        s.borderBottomRightRadius = 0f;
    }

    /// <summary>The frame's thickness is part of the layout; its colour comes from the style sheet.</summary>
    private static void SetBorderWidth(VisualElement element, float width)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SetBorderWidth", LogSeconds,
                $"ReportWindow.SetBorderWidth(element={element}, width={width})");
        }

        IStyle s = element.style;
        s.borderLeftWidth = width;
        s.borderRightWidth = width;
        s.borderTopWidth = width;
        s.borderBottomWidth = width;
    }

    private static void FillParent(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.FillParent", LogSeconds, $"ReportWindow.FillParent(element={element})");
        }

        IStyle s = element.style;
        s.position = Position.Absolute;
        s.left = 0f;
        s.right = 0f;
        s.top = 0f;
        s.bottom = 0f;
    }

    /// <summary>
    ///     A entry label with the given style classes. Only the behaviour is set here (one line, cut with "..." when
    ///     too long, not clickable); how it looks is up to the style sheet.
    /// </summary>
    private static Label MakeLabel(string entry, params string[] classes)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeLabel", LogSeconds, $"ReportWindow.MakeLabel(entry={entry})");
        }

        var label = new Label(entry);
        ResetBox(label);

        foreach (string cssClass in classes)
        {
            label.AddToClassList(cssClass);
        }

        IStyle s = label.style;
        s.whiteSpace = WhiteSpace.NoWrap;
        s.overflow = Overflow.Hidden;
        s.textOverflow = TextOverflow.Ellipsis;
        s.flexShrink = 0f;

        // Text never needs the pointer: clicks and wheel turns go to the element behind it.
        label.pickingMode = PickingMode.Ignore;
        {
            Label makeLabel = label;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeLabel:86", LogSeconds,
                    $"ReportWindow.MakeLabel: returns {makeLabel} (line 86)");
            }

            return makeLabel;
        }
    }

    /// <summary>
    ///     One list row: a flex row of cells, RowHeight high, with an optional style class (vdr-row-alt, vdr-row-you).
    /// </summary>
    private static VisualElement MakeRow(string cssClass)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeRow", LogSeconds, $"ReportWindow.MakeRow(cssClass={cssClass})");
        }

        var row = new VisualElement();
        ResetBox(row);
        row.style.height = RowHeight;
        row.style.flexShrink = 0f;
        row.style.flexDirection = FlexDirection.Row;

        if (!string.IsNullOrEmpty(cssClass))
        {
            row.AddToClassList(cssClass);
        }

        {
            VisualElement makeRow = row;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeRow:102", LogSeconds,
                    $"ReportWindow.MakeRow: returns {makeRow} (line 102)");
            }

            return makeRow;
        }
    }

    /// <summary>
    ///     A list row that is at least RowHeight high and as tall as its tallest cell (cells that wrap make it taller).
    /// </summary>
    private static VisualElement MakeFlexRow(string cssClass)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeFlexRow", LogSeconds, $"ReportWindow.MakeFlexRow(cssClass={cssClass})");
        }

        var row = new VisualElement();
        ResetBox(row);
        row.style.minHeight = RowHeight;
        row.style.flexShrink = 0f;
        row.style.flexDirection = FlexDirection.Row;

        if (!string.IsNullOrEmpty(cssClass))
        {
            row.AddToClassList(cssClass);
        }

        {
            VisualElement makeFlexRow = row;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeFlexRow:120", LogSeconds,
                    $"ReportWindow.MakeFlexRow: returns {makeFlexRow} (line 120)");
            }

            return makeFlexRow;
        }
    }

    /// <summary>
    ///     A text cell that takes the rest of the row and wraps its text onto more lines instead of cutting it with
    ///     "...". The wrapping is behaviour, so it is set here and does not depend on the style sheet.
    /// </summary>
    private static Label WrappedCell(string entry, string baseClass, string state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.WrappedCell", LogSeconds,
                $"ReportWindow.WrappedCell(entry={entry}, baseClass={baseClass}, state={state})");
        }

        Label cell = MakeLabel(entry, baseClass, "vdr-wrap");

        if (!string.IsNullOrEmpty(state))
        {
            cell.AddToClassList(state);
        }

        IStyle s = cell.style;
        s.whiteSpace = WhiteSpace.Normal;
        s.textOverflow = TextOverflow.Clip;
        s.flexGrow = 1f;
        s.flexShrink = 1f;
        s.flexBasis = 0f;
        s.minWidth = 0f;
        {
            Label wrappedCell = cell;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.WrappedCell:142", LogSeconds,
                    $"ReportWindow.WrappedCell: returns {wrappedCell} (line 142)");
            }

            return wrappedCell;
        }
    }

    /// <summary>
    ///     Like WrappedCell, but never narrower than <paramref name="minWidth" />: the column that takes the rest of
    ///     the row, with a minimum worked out from the text it holds.
    /// </summary>
    private static Label WrappedNameCell(string entry, string baseClass, string state, float minWidth)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.WrappedNameCell", LogSeconds,
                $"ReportWindow.WrappedNameCell(entry={entry}, baseClass={baseClass}, state={state}, " +
                $"minWidth={minWidth})");
        }

        Label cell = WrappedCell(entry, baseClass, state);
        cell.style.minWidth = minWidth;
        {
            Label wrappedNameCell = cell;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.WrappedNameCell:154", LogSeconds,
                    $"ReportWindow.WrappedNameCell: returns {wrappedNameCell} (line 154)");
            }

            return wrappedNameCell;
        }
    }

    /// <summary>
    ///     A text cell of a fixed width whose text wraps onto more lines instead of being cut with "...". The row it is
    ///     in must be a flex row (MakeFlexRow) so it grows with the cell.
    /// </summary>
    private static Label WrappedFixedCell(string entry, string baseClass, bool right, float width, string state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.WrappedFixedCell", LogSeconds,
                $"ReportWindow.WrappedFixedCell(entry={entry}, baseClass={baseClass}, right={right}, width={width}, " +
                $"state={state})");
        }

        Label cell = MakeLabel(entry, baseClass, "vdr-wrap");

        if (right)
        {
            cell.AddToClassList("vdr-right");
        }

        if (!string.IsNullOrEmpty(state))
        {
            cell.AddToClassList(state);
        }

        IStyle s = cell.style;
        s.whiteSpace = WhiteSpace.Normal;
        s.textOverflow = TextOverflow.Clip;
        s.width = Pixels(width);
        s.flexShrink = 0f;
        {
            Label wrappedFixedCell = cell;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.WrappedFixedCell:177", LogSeconds,
                    $"ReportWindow.WrappedFixedCell: returns {wrappedFixedCell} (line 177)");
            }

            return wrappedFixedCell;
        }
    }

    /// <summary>
    ///     Like WrappedFixedCell, but the width is a percentage of the row (so a header cell with the same percentage
    ///     lines up with it). The row it is in must be a flex row (MakeFlexRow).
    /// </summary>
    private static Label WrappedPercentCell(string text, string baseClass, bool right, float percent, string state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.WrappedPercentCell", LogSeconds,
                $"ReportWindow.WrappedPercentCell(text={text}, baseClass={baseClass}, right={right}, " +
                $"percent={percent}, state={state})");
        }

        Label cell = MakeLabel(text, baseClass, "vdr-wrap");

        if (right)
        {
            cell.AddToClassList("vdr-right");
        }

        if (!string.IsNullOrEmpty(state))
        {
            cell.AddToClassList(state);
        }

        IStyle s = cell.style;
        s.whiteSpace = WhiteSpace.Normal;
        s.textOverflow = TextOverflow.Clip;
        s.width = Percent(percent);
        s.flexShrink = 0f;
        {
            Label wrappedPercentCell = cell;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.WrappedPercentCell:200", LogSeconds,
                    $"ReportWindow.WrappedPercentCell: returns {wrappedPercentCell} (line 200)");
            }

            return wrappedPercentCell;
        }
    }

    private static VisualElement MakeBlock(float height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeBlock", LogSeconds, $"ReportWindow.MakeBlock(height={height})");
        }

        var block = new VisualElement();
        ResetBox(block);
        block.style.height = height;
        block.style.flexShrink = 0f;
        {
            VisualElement makeBlock = block;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeBlock:210", LogSeconds,
                    $"ReportWindow.MakeBlock: returns {makeBlock} (line 210)");
            }

            return makeBlock;
        }
    }

    /// <summary>
    ///     One cell of a row. Width 0 means "takes the rest of the row" (and may shrink, so a long name is cut with
    ///     "..."). <paramref name="state" /> is an extra style class (vdr-you, vdr-online, vdr-death) or null.
    /// </summary>
    private static Label RowCell(string entry, string baseClass, bool right, float width, bool widthIsPercent,
        string state)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.RowCell", LogSeconds,
                $"ReportWindow.RowCell(entry={entry}, baseClass={baseClass}, right={right}, width={width}, " +
                $"widthIsPercent={widthIsPercent}, state={state})");
        }

        Label cell = MakeLabel(entry, baseClass);

        if (right)
        {
            cell.AddToClassList("vdr-right");
        }

        if (!string.IsNullOrEmpty(state))
        {
            cell.AddToClassList(state);
        }

        if (width > 0f)
        {
            cell.style.width = widthIsPercent ? Percent(width) : Pixels(width);
            cell.style.flexShrink = 0f;
        }
        else
        {
            cell.style.flexGrow = 1f;
            cell.style.flexShrink = 1f;
            cell.style.minWidth = 0f;
        }

        {
            Label rowCell = cell;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.RowCell:240", LogSeconds,
                    $"ReportWindow.RowCell: returns {rowCell} (line 240)");
            }

            return rowCell;
        }
    }

    private static Length Pixels(float value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Pixels", LogSeconds, $"ReportWindow.Pixels(value={value})");
        }

        {
            var pixels = new Length(value, LengthUnit.Pixel);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Pixels:246", LogSeconds, $"ReportWindow.Pixels: returns {pixels} (line " +
                                                                    $"246)");
            }

            return pixels;
        }
    }

    private static Length Percent(float value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.Percent", LogSeconds, $"ReportWindow.Percent(value={value})");
        }

        {
            var percentResult = new Length(value, LengthUnit.Percent);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.Percent:252", LogSeconds,
                    $"ReportWindow.Percent: returns {percentResult} (line 252)");
            }

            return percentResult;
        }
    }
}
