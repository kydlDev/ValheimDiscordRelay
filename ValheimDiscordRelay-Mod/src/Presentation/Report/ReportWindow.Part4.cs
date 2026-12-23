// ReportWindow.Part4.cs - more members of ReportWindow (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

public sealed partial class ReportWindow
{
    private const int Number5Int = 5;

    private static Label MakeHeading(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeHeading", LogSeconds, $"ReportWindow.MakeHeading(text={text})");
        }

        {
            Label makeHeading = MakeLabel(text, "vdr-heading");
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeHeading:304", LogSeconds,
                    $"ReportWindow.MakeHeading: returns {makeHeading} (line 304)");
            }

            return makeHeading;
        }
    }

    private KeyValuePair<string, int>[] GetTopFive(Dictionary<string, int> counts)
    {
        KeyValuePair<string, int>[] cached;
        if (_topCache.TryGetValue(counts, out cached))
        {
            return cached;
        }

        var rows = new List<KeyValuePair<string, int>>(counts);
        rows.Sort((a, b) =>
        {
            int byCount = b.Value.CompareTo(a.Value);
            return byCount != 0 ? byCount : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
        });

        cached = new KeyValuePair<string, int>[Math.Min(Number5Int, rows.Count)];
        for (int i = 0; i < cached.Length; i++)
        {
            cached[i] = rows[i];
        }

        _topCache[counts] = cached;
        return cached;
    }

    private int BossesKilledBy(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.BossesKilledBy", LogSeconds, $"ReportWindow.BossesKilledBy(name={name})");
        }

        int count;
        {
            int bossesKilledBy = name != null && _bossKillsByPlayer.TryGetValue(name, out count) ? count : 0;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.BossesKilledBy:332", LogSeconds,
                    $"ReportWindow.BossesKilledBy: returns {bossesKilledBy} (line 332)");
            }

            return bossesKilledBy;
        }
    }

    private bool IsYou(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.IsYou", LogSeconds, $"ReportWindow.IsYou(name={name})");
        }

        {
            bool isYou = _localName.Length > 0 && string.Equals(name, _localName, StringComparison.OrdinalIgnoreCase);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.IsYou:338", LogSeconds, $"ReportWindow.IsYou: returns {isYou} (line 338)");
            }

            return isYou;
        }
    }

    private VisualElement MakeSortHeader(string text, int column, bool right, float width)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.MakeSortHeader", LogSeconds,
                $"ReportWindow.MakeSortHeader(text={text}, column={column}, right={right}, width={width})");
        }

        var button = new Btn(() => Guard(() => OnSortClicked(column)), "vdr-sort-btn");
        button.Element.text = text;

        if (right)
        {
            button.Element.AddToClassList("vdr-right");
        }

        IStyle s = button.Element.style;

        if (width > 0f)
        {
            s.width = width;
            s.flexShrink = 0f;
        }
        else
        {
            s.flexGrow = 1f;
            s.flexShrink = 1f;
            s.minWidth = 0f;
        }

        {
            Button makeSortHeader = button.Element;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.MakeSortHeader:364", LogSeconds,
                    $"ReportWindow.MakeSortHeader: returns {makeSortHeader} (line 364)");
            }

            return makeSortHeader;
        }
    }

    /// <summary>
    ///     Expected outcome: the style class of a list row: yours is highlighted, every other row alternates.
    /// </summary>
    private static string RowStyleFor(bool isYou, int index)
    {
        string style = null;
        if (isYou)
        {
            style = "vdr-row-you";
        }
        else if ((index & 1) == 0)
        {
            style = "vdr-row-alt";
        }
        else
        {
            // every second row keeps the plain background
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"ReportWindow.RowStyleFor: returns {style ?? "none"} (row {index}, yours: {isYou})");
        }

        return style;
    }
}
