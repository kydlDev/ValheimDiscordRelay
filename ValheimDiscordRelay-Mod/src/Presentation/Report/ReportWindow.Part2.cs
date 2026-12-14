// ReportWindow.Part2.cs - more members of ReportWindow (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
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
public sealed partial class ReportWindow
{
    /// <summary>
    ///     Reads the built-in style sheet, then the player's file on top of it (written first, with the default rules,
    ///     when it does not exist yet). A file that cannot be read is skipped; the built-in look still applies.
    /// </summary>
    private void LoadStyles()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.LoadStyles", Number2,
                $"ReportWindow.LoadStyles: _styleStamp={_styleStamp}, _builtStyle={_builtStyle}");
        }

        var sheet = new ReportStyleSheet();
        _styleStamp = DateTime.MinValue;

        // Look for Valheim's fonts again (the style sheet may ask for them by name).
        ReportFonts.Reset();

        try
        {
            sheet.AddSource(ReportDefaultStyle.BuiltInText(_builtStyle), "(built in, " + _builtStyle + ")");
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Panel.309: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] The built-in style sheet could not be read.", ex);
        }

        string path = StylePath();
        if (path != null)
        {
            try
            {
                if (!File.Exists(path))
                {
                    File.WriteAllText(path, ReportDefaultStyle.FileTextFor(_builtStyle), new UTF8Encoding(false));
                }

                if (File.Exists(path))
                {
                    _styleStamp = File.GetLastWriteTimeUtc(path);
                    sheet.AddSource(File.ReadAllText(path, Encoding.UTF8), ReportDefaultStyle.FileNameFor(_builtStyle));
                }
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportWindow.Panel.329: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Warning("[Report] The style sheet " + path + " could not be used: " + ex.Message);
            }
        }

        _styles = sheet.RuleCount > 0 ? sheet : null;
    }

    /// <summary>
    ///     Called when the window opens: if the player edited (or deleted) the style sheet file since it was read, read
    ///     it again and restyle the window, so changes show without restarting the game.
    /// </summary>
    private void ReloadStylesIfChanged()
    {
        if (_window == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.ReloadStylesIfChanged:348", Number2,
                    $"ReportWindow.ReloadStylesIfChanged: returns (line 348) - when _window == null: " +
                    $"_window={_window}");
            }

            return;
        }

        try
        {
            string path = StylePath();
            if (path == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ReloadStylesIfChanged:354", Number2,
                        $"ReportWindow.ReloadStylesIfChanged: returns (line 354) - when path == null: path={path}");
                }

                return;
            }

            DateTime stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (stamp == _styleStamp)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ReloadStylesIfChanged:358", Number2,
                        $"ReportWindow.ReloadStylesIfChanged: returns (line 358) - when stamp == _styleStamp: " +
                        $"stamp={stamp}, _styleStamp={_styleStamp}");
                }

                return;
            }
        }
        catch (Exception ex)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.ReloadStylesIfChanged:362", Number2,
                        $"ReportWindow.ReloadStylesIfChanged: returns (line 362) " +
                        $"- {ex.GetType().FullName}: {ex.Message}");
                }

                return;
            }
        }

        LoadStyles();
        SkinTree(_window);
        _listDirty = true;
    }

    /// <summary>Applies the style sheet to an element and everything below it (new rows, a new header ...).</summary>
    private void SkinTree(VisualElement root)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SkinTree", Number2, $"ReportWindow.SkinTree(root={root})");
        }

        if (root == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SkinTree:375", Number2,
                    $"ReportWindow.SkinTree: returns (line 375) - inputs (root={root})");
            }

            return;
        }

        if (_styles == null)
        {
            EmergencySkin(root);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportWindow.SkinTree:380", Number2,
                        $"ReportWindow.SkinTree: returns (line 380) - inputs (root={root})");
                }

                return;
            }
        }

        try
        {
            _styles.Apply(root);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Panel.385: caught {ex.GetType().FullName}: {ex.Message}");
            }

            ReportFailure(ex);
        }
    }

    /// <summary>Applies the style sheet to one element again, after a class or its enabled state changed.</summary>
    private void SkinElement(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.SkinElement", Number2, $"ReportWindow.SkinElement(element={element})");
        }

        if (_styles == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportWindow.SkinElement:398", Number2,
                    $"ReportWindow.SkinElement: returns (line 398) - inputs (element={element})");
            }

            return;
        }

        try
        {
            _styles.Refresh(element);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportWindow.Panel.403: caught {ex.GetType().FullName}: {ex.Message}");
            }

            ReportFailure(ex);
        }
    }

    /// <summary>
    ///     Only used when no style rule could be read at all (which should not happen: the built-in sheet is part of
    ///     the mod): readable colours, so the window is not black text on a clear background.
    /// </summary>
    private static void EmergencySkin(VisualElement element)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportWindow.EmergencySkin", Number2, $"ReportWindow.EmergencySkin(element={element})");
        }

        if (element.ClassListContains("vdr-window"))
        {
            element.style.backgroundColor = new Color(0.075f, 0.062f, 0.050f, 0.97f);
            element.style.borderLeftColor = new Color(0.55f, 0.42f, 0.20f, 1f);
            element.style.borderRightColor = new Color(0.55f, 0.42f, 0.20f, 1f);
            element.style.borderTopColor = new Color(0.55f, 0.42f, 0.20f, 1f);
            element.style.borderBottomColor = new Color(0.55f, 0.42f, 0.20f, 1f);
        }

        if (element is Label || element is Button)
        {
            element.style.color = new Color(0.93f, 0.90f, 0.84f, 1f);
        }

        if (element is Button)
        {
            element.style.backgroundColor = new Color(0.22f, 0.17f, 0.11f, 1f);
        }

        foreach (VisualElement child in element.Children())
        {
            EmergencySkin(child);
        }
    }
}
