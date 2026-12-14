// ReportFonts.cs - Valheim's own UI fonts, for the style sheet property -unity-font-definition. The game ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Presentation.Report;

/// <summary>
///     Valheim's own UI fonts, for the style sheet property <c>-unity-font-definition</c>. The game ships them as Unity
///     <see cref="Font" /> assets (the game's own font asset names): heading Norse the rune-like display font used for
///     window titles heading-bold Norsebold body AveriaSerifLibre-Regular the serif text font of the game's menus
///     body-bold AveriaSerifLibre-Bold A font that cannot be found is simply not applied (the style sheet then leaves
///     the element on the window's own font), so a game update that renames a font costs the look, never the window.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class ReportFonts
{
    private const double Number2 = 2d;

    private static readonly Dictionary<string, string> AssetNames = new(StringComparer.Ordinal)
    {
        { "heading", "Norse" },
        { "heading-bold", "Norsebold" },
        { "body", "AveriaSerifLibre-Regular" },
        { "body-bold", "AveriaSerifLibre-Bold" }
    };

    private static readonly Dictionary<string, Font> Cache = new(StringComparer.Ordinal);
    private static bool _searched;
    private static bool _loggedMissing;

    /// <summary>True for the keywords this class knows (heading, heading-bold, body, body-bold).</summary>
    internal static bool IsKeyword(string keyword)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportFonts.IsKeyword", Number2, $"ReportFonts.IsKeyword(keyword={keyword})");
        }

        {
            bool isKeyword = keyword != null && AssetNames.ContainsKey(keyword);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportFonts.IsKeyword:39", Number2,
                    $"ReportFonts.IsKeyword: returns {isKeyword} (line 39)");
            }

            return isKeyword;
        }
    }

    /// <summary>
    ///     Forgets what was found, so the next style sheet load looks again (the window calls this when it reads its
    ///     styles).
    /// </summary>
    internal static void Reset()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportFonts.Reset", Number2, $"ReportFonts.Reset: _searched={_searched}");
        }

        Cache.Clear();
        _searched = false;
    }

    /// <summary>The font for a keyword, or null when the game does not have it.</summary>
    internal static Font Get(string keyword)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportFonts.Get", Number2, $"ReportFonts.Get(keyword={keyword})");
        }

        if (!IsKeyword(keyword))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportFonts.Get:55", Number2,
                    $"ReportFonts.Get: returns null (line 55) - inputs (keyword={keyword})");
            }

            return null;
        }

        if (!_searched)
        {
            Search();
        }

        Font font;
        {
            Font get = Cache.TryGetValue(keyword, out font) ? font : null;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportFonts.Get:61", Number2, $"ReportFonts.Get: returns {get} (line 61)");
            }

            return get;
        }
    }

    private static void Search()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportFonts.Search", Number2,
                $"ReportFonts.Search: _searched={_searched}, _loggedMissing={_loggedMissing}");
        }

        _searched = true;

        try
        {
            Font[] all = Resources.FindObjectsOfTypeAll<Font>();

            foreach (KeyValuePair<string, string> pair in AssetNames)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && string.Equals(all[i].name, pair.Value, StringComparison.Ordinal))
                    {
                        // UI Toolkit builds its glyph atlas from a font file, so only dynamic (TrueType) fonts can be
                        // used.
                        if (!all[i].dynamic)
                        {
                            RelayDiagnostics.Warning("[Report] The font '" + pair.Value +
                                                     "' is not a dynamic font and is not used.");
                            continue;
                        }

                        Cache[pair.Key] = all[i];
                        break;
                    }
                }
            }

            if (Cache.Count < AssetNames.Count && !_loggedMissing)
            {
                _loggedMissing = true;
                RelayDiagnostics.Warning("[Report] Valheim fonts found: " + Cache.Count + " of " + AssetNames.Count +
                                         ". Text that wants a missing font keeps the window's default font.");
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportFonts.99: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("[Report] Valheim's fonts could not be looked up: " + ex.Message);
        }
    }
}
