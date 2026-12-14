// ReportWindow.Tree.cs - Report Window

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
    private const float Number3Float = 3f;
    private const float Number28 = 28f;
    private const float Number20 = 20f;
    private const float Number10 = 10f;
    private const float Number2p5 = 2.5f;
    private const float Number50 = 50f;
    private const float Number26 = 26f;
    private const float Number42 = 4f;

    // ---------------------------------------------------------------- the element tree

    private VisualElement CreateWindowTree()
    {
        var window = new VisualElement();
        window.name = "vdr-report-window";
        window.AddToClassList("vdr-window");
        ResetBox(window);
        SetBorderWidth(window, Frame);
        window.style.position = Position.Absolute;
        window.style.flexDirection = FlexDirection.Column;
        window.style.overflow = Overflow.Hidden;
        window.style.display = DisplayStyle.None;

        // Text style properties are inherited, so setting the font once here covers every label and button.
        if (_font != null)
        {
            window.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(_font));
        }

        window.Add(CreateTitleBar());

        VisualElement titleLine = CreateDivider("vdr-divider");
        if (_modern)
        {
            AddDiamond(titleLine);
        }

        window.Add(titleLine);

        var bodyHost = new VisualElement();
        ResetBox(bodyHost);
        bodyHost.style.flexGrow = 1f;
        bodyHost.style.flexShrink = 1f;
        bodyHost.style.minHeight = 0f;
        bodyHost.style.marginBottom = Number42;
        bodyHost.style.flexDirection = FlexDirection.Column;
        bodyHost.Add(CreateEmptyBody());
        bodyHost.Add(CreateReportBody());
        window.Add(bodyHost);

        window.Add(CreateFooter());

        // The resize grips are the last children, so they sit on top. Dragging starts on the right or bottom edge or on
        // the corner mark.
        window.Add(CreateGrip(GripRightEdge));
        window.Add(CreateGrip(GripBottomEdge));
        window.Add(CreateGrip(GripCorner));

        {
            VisualElement createWindowTree = window;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateWindowTree:61", Number2,
                    $"ReportWindow.CreateWindowTree: returns {createWindowTree} (line 61)");
            }

            return createWindowTree;
        }
    }

    private VisualElement CreateTitleBar()
    {
        var bar = new VisualElement();
        bar.AddToClassList("vdr-title-bar");
        ResetBox(bar);
        bar.style.height = TitleBarHeight;
        bar.style.flexShrink = 0f;
        bar.style.flexDirection = FlexDirection.Row;
        bar.style.alignItems = Align.Center;
        bar.style.paddingLeft = Pad;
        bar.style.paddingRight = Pad;
        bar.style.paddingTop = Number3Float;

        if (_modern)
        {
            bar.Add(CreateBadge());
        }

        Label title = MakeLabel(Loc.T("vdr_title"), "vdr-title");
        title.style.flexGrow = 1f;
        title.style.height = Number30;
        bar.Add(title);

        var close = new Btn(delegate { Guard(OnCloseClicked); }, "vdr-btn", "vdr-btn-close");
        close.Element.text = "X";
        close.Element.style.width = Number28;
        close.Element.style.height = Number26;
        close.Element.style.flexShrink = 0f;
        bar.Add(close.Element);

        // Only the title bar drags the window (buttons on it keep their clicks, see IsInsideButton).
        bar.RegisterCallback<PointerDownEvent>(OnTitlePointerDown);
        bar.RegisterCallback<PointerMoveEvent>(OnTitlePointerMove);
        bar.RegisterCallback<PointerUpEvent>(OnTitlePointerUp);
        bar.RegisterCallback<PointerCaptureOutEvent>(delegate { _dragging = false; });

        _titleBar = bar;
        {
            VisualElement createTitleBar = bar;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateTitleBar:100", Number2,
                    $"ReportWindow.CreateTitleBar: returns {createTitleBar} (line 100)");
            }

            return createTitleBar;
        }
    }

    private static VisualElement CreateDivider(string cssClass)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.CreateDivider", Number2, $"ReportWindow.CreateDivider(cssClass={cssClass})");
        }

        var line = new VisualElement();
        line.AddToClassList(cssClass);
        ResetBox(line);
        line.style.height = 1f;
        line.style.flexShrink = 0f;
        line.style.marginLeft = Pad;
        line.style.marginRight = Pad;
        line.pickingMode = PickingMode.Ignore;
        {
            VisualElement createDivider = line;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateDivider:114", Number2,
                    $"ReportWindow.CreateDivider: returns {createDivider} (line 114)");
            }

            return createDivider;
        }
    }

    /// <summary>Modern style: a small gold diamond in the middle of a divider line (a rotated square).</summary>
    private static void AddDiamond(VisualElement line)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddDiamond", Number2, $"ReportWindow.AddDiamond(line={line})");
        }

        var diamond = new VisualElement();
        diamond.AddToClassList("vdr-diamond");
        ResetBox(diamond);
        diamond.style.position = Position.Absolute;
        diamond.style.left = Percent(Number50);
        diamond.style.marginLeft = -Number3Float;
        diamond.style.top = -Number2p5;
        diamond.style.width = Number6;
        diamond.style.height = Number6;
        diamond.style.rotate = new StyleRotate(new Rotate(45f));
        diamond.pickingMode = PickingMode.Ignore;
        line.Add(diamond);
    }

    /// <summary>
    ///     Modern style: the round icon at the left of the title, with three bars (a tiny chart) drawn from plain
    ///     elements, so no image or icon font is needed.
    /// </summary>
    private static VisualElement CreateBadge()
    {
        var badge = new VisualElement();
        badge.AddToClassList("vdr-badge");
        ResetBox(badge);
        SetBorderWidth(badge, 1f);
        badge.style.width = Number28;
        badge.style.height = Number28;
        badge.style.flexShrink = 0f;
        badge.style.marginRight = Number10;
        badge.pickingMode = PickingMode.Ignore;

        // Inside the 1 px frame the badge is 26 x 26; the bars sit on a baseline 6 px above its bottom edge.
        float[] heights = { 6f, 10f, 14f };
        for (int i = 0; i < heights.Length; i++)
        {
            var bar = new VisualElement();
            bar.AddToClassList("vdr-badge-bar");
            ResetBox(bar);
            bar.style.position = Position.Absolute;
            bar.style.left = Number6 + i * 5f;
            bar.style.width = Number3Float;
            bar.style.height = heights[i];
            bar.style.top = Number20 - heights[i];
            bar.pickingMode = PickingMode.Ignore;
            badge.Add(bar);
        }

        {
            VisualElement createBadge = badge;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateBadge:168", Number2,
                    $"ReportWindow.CreateBadge: returns {createBadge} (line 168)");
            }

            return createBadge;
        }
    }

    private VisualElement CreateEmptyBody()
    {
        var body = new VisualElement();
        ResetBox(body);
        body.style.marginTop = EmptyBodyTop - TitleBarHeight - 1f;
        body.style.marginLeft = Pad + Number30;
        body.style.marginRight = Pad + Number30;
        body.style.height = EmptyBodyHeight;
        body.style.flexShrink = 0f;
        body.style.flexDirection = FlexDirection.Column;

        Label label = MakeLabel(string.Empty, "vdr-empty-text");
        label.style.flexGrow = 1f;
        label.style.whiteSpace = WhiteSpace.Normal;
        label.style.textOverflow = TextOverflow.Clip;
        body.Add(label);

        _emptyLabel = label;
        _emptyBody = body;
        {
            VisualElement createEmptyBody = body;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateEmptyBody:191", Number2,
                    $"ReportWindow.CreateEmptyBody: returns {createEmptyBody} (line 191)");
            }

            return createEmptyBody;
        }
    }

    private VisualElement CreateReportBody()
    {
        var body = new VisualElement();
        ResetBox(body);
        body.style.flexGrow = 1f;
        body.style.flexShrink = 1f;
        body.style.minHeight = 0f;
        body.style.paddingLeft = Pad;
        body.style.paddingRight = Pad;
        body.style.flexDirection = FlexDirection.Column;
        body.style.display = DisplayStyle.None;

        _subtitleLabel = MakeLabel(string.Empty, "vdr-subtitle");
        _subtitleLabel.style.marginTop = SubtitleGap;
        _subtitleLabel.style.height = SubtitleHeight;
        body.Add(_subtitleLabel);

        _nextReportLabel = MakeLabel(string.Empty, "vdr-subtitle");
        _nextReportLabel.style.height = SubtitleHeight;
        body.Add(_nextReportLabel);

        body.Add(CreateTiles());
        body.Add(CreateTabs());

        _legendLabel = MakeLabel(string.Empty, "vdr-legend");
        _legendLabel.style.marginTop = LegendGap;
        _legendLabel.style.height = LegendHeight;
        body.Add(_legendLabel);

        // Column header (rebuilt with the list) and the scrolling list under it.
        _tableHeader = new VisualElement();
        _tableHeader.AddToClassList("vdr-table-header");
        ResetBox(_tableHeader);
        _tableHeader.style.marginTop = HeaderGap;
        _tableHeader.style.height = HeaderHeight;
        _tableHeader.style.flexShrink = 0f;
        _tableHeader.style.flexDirection = FlexDirection.Row;
        _tableHeader.style.paddingRight = ScrollbarWidth;
        body.Add(_tableHeader);

        _listHost = new VisualElement();
        ResetBox(_listHost);
        _listHost.style.flexGrow = 1f;
        _listHost.style.flexShrink = 1f;
        _listHost.style.minHeight = 0f;

        _scroll = new ScrollPane();
        FillParent(_scroll);
        _listHost.Add(_scroll);

        _listMessage = MakeLabel(string.Empty, "vdr-list-message");
        FillParent(_listMessage);
        _listMessage.style.whiteSpace = WhiteSpace.Normal;
        _listMessage.style.textOverflow = TextOverflow.Clip;
        _listMessage.style.display = DisplayStyle.None;
        _listHost.Add(_listMessage);

        body.Add(_listHost);

        _reportBody = body;
        {
            VisualElement createReportBody = body;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateReportBody:255", Number2,
                    $"ReportWindow.CreateReportBody: returns {createReportBody} (line 255)");
            }

            return createReportBody;
        }
    }

    private VisualElement CreateTiles()
    {
        var row = new VisualElement();
        ResetBox(row);
        row.style.marginTop = TilesGap;
        row.style.height = TileHeight;
        row.style.flexShrink = 0f;
        row.style.flexDirection = FlexDirection.Row;

        string[] captions =
        {
            Loc.T("vdr_cap_joined"), Loc.T("vdr_cap_kills"), Loc.T("vdr_cap_deaths"), Loc.T("vdr_cap_bosses"),
            Loc.T("vdr_top_damage")
        };

        for (int i = 0; i < Number5Int; i++)
        {
            var tile = new VisualElement();
            tile.AddToClassList("vdr-tile");
            ResetBox(tile);
            tile.style.height = TileHeight;
            tile.style.flexDirection = FlexDirection.Column;

            // The last tile is wider: it carries a player name.
            if (i < Number4Int)
            {
                tile.style.width = TileSmall;
                tile.style.flexShrink = 0f;
                tile.style.marginRight = TileGap;
            }
            else
            {
                tile.style.flexGrow = 1f;
                tile.style.flexShrink = 1f;
                tile.style.minWidth = 0f;
            }

            Label value = i == 2
                ? MakeLabel("0", "vdr-tile-value", "vdr-tile-value-death")
                : MakeLabel("0", "vdr-tile-value");
            value.style.marginTop = Number6;
            value.style.height = Number28;
            tile.Add(value);

            Label caption = MakeLabel(captions[i], "vdr-tile-caption");
            caption.style.marginTop = 1f;
            caption.style.height = Number18;
            tile.Add(caption);

            _tileValues[i] = value;
            _tileCaptions[i] = caption;
            row.Add(tile);
        }

        {
            VisualElement createTiles = row;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateTiles:309", Number2,
                    $"ReportWindow.CreateTiles: returns {createTiles} (line 309)");
            }

            return createTiles;
        }
    }

    private VisualElement CreateTabs()
    {
        var holder = new VisualElement();
        ResetBox(holder);
        holder.style.flexShrink = 0f;
        holder.style.flexDirection = FlexDirection.Column;

        // Two rows of three tabs.
        VisualElement rowOne = MakeTabRow(TabsGap);
        AddTab(rowOne, TabPlayers, Loc.T("vdr_tab_players"), true);
        AddTab(rowOne, TabBosses, Loc.T("vdr_tab_bosses"), true);
        AddTab(rowOne, TabMobsKilled, Loc.T("vdr_tab_mobs_killed"), false);
        holder.Add(rowOne);

        VisualElement rowTwo = MakeTabRow(TabRowGap);
        AddTab(rowTwo, TabKillerMobs, Loc.T("vdr_tab_killer_mobs"), true);
        AddTab(rowTwo, TabDeathCauses, Loc.T("vdr_tab_death_causes"), true);
        AddTab(rowTwo, TabHighestHits, Loc.T("vdr_tab_highest_hits"), false);
        holder.Add(rowTwo);

        {
            VisualElement createTabs = holder;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.CreateTabs:333", Number2,
                    $"ReportWindow.CreateTabs: returns {createTabs} (line 333)");
            }

            return createTabs;
        }
    }

    private static VisualElement MakeTabRow(float marginTop)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeTabRow", Number2, $"ReportWindow.MakeTabRow(marginTop={marginTop})");
        }

        var row = new VisualElement();
        ResetBox(row);
        row.style.marginTop = marginTop;
        row.style.height = TabHeight;
        row.style.flexShrink = 0f;
        row.style.flexDirection = FlexDirection.Row;
        {
            VisualElement makeTabRow = row;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeTabRow:345", Number2,
                    $"ReportWindow.MakeTabRow: returns {makeTabRow} (line 345)");
            }

            return makeTabRow;
        }
    }

    private void AddTab(VisualElement row, int tab, string text, bool gapAfter)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.AddTab", Number2,
                $"ReportWindow.AddTab(row={row}, tab={tab}, text={text}, gapAfter={gapAfter})");
        }

        var button = new Btn(() => Guard(() => OnTabClicked(tab)), "vdr-tab");
        button.Element.text = text;
        button.Element.style.flexGrow = 1f;
        button.Element.style.flexShrink = 1f;
        button.Element.style.flexBasis = 0f;
        button.Element.style.minWidth = 0f;

        if (gapAfter)
        {
            button.Element.style.marginRight = TileGap;
        }

        _tabButtons[tab] = button;
        row.Add(button.Element);
    }
}
