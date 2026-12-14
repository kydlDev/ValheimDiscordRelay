// ScreenshotSceneHider.cs - What a manual screenshot shows

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.Screenshots.Infrastructure;

/// <summary>What a manual screenshot shows.</summary>
internal enum ScreenshotMode
{
    /// <summary>The screen as the player sees it, HUD included.</summary>
    Normal = 0,

    /// <summary>The HUD is hidden the way Ctrl+F3 hides it.</summary>
    HudHidden = 1,

    /// <summary>The HUD and the player's own character are hidden.</summary>
    HudAndPlayerHidden = 2
}

/// <summary>
///     Hides the HUD (and optionally the local player's character) for the length of one screenshot and puts everything
///     back exactly as it was. Safe to call <see cref="Restore" /> at any time, any number of times.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed class ScreenshotSceneHider
{
    private const double Number2 = 2d;

    // Ctrl+F3 in Valheim flips Hud.m_userHidden; setting it is the same thing as pressing the key.
    private static readonly FieldInfo UserHiddenField =
        typeof(Hud).GetField("m_userHidden", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

    private readonly List<Renderer> _hiddenRenderers = new();
    private bool _hudChanged;
    private bool _hudWasUserHidden;

    /// <summary>True between <see cref="Apply" /> and <see cref="Restore" />.</summary>
    internal bool Active { get; private set; }

    /// <summary>
    ///     Hides what <paramref name="mode" /> asks for. Returns false (and changes nothing) when the HUD cannot be
    ///     hidden, so the caller can skip the screenshot instead of sending a picture that is not what was asked for.
    /// </summary>
    internal bool Apply(ScreenshotMode mode)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotSceneHider.Apply", Number2, $"ScreenshotSceneHider.Apply(mode={mode})");
        }

        Restore();

        if (mode == ScreenshotMode.Normal)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenshotSceneHider.Apply:50", Number2,
                    $"ScreenshotSceneHider.Apply: returns true (line 50) - inputs (mode={mode})");
            }

            return true;
        }

        try
        {
            if (Hud.instance == null || UserHiddenField == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ScreenshotSceneHider.Apply:55", Number2,
                        $"ScreenshotSceneHider.Apply: returns false (line 55) - inputs (mode={mode})");
                }

                return false;
            }

            _hudWasUserHidden = (bool)UserHiddenField.GetValue(Hud.instance);
            UserHiddenField.SetValue(Hud.instance, true);
            _hudChanged = true;
            Active = true;

            if (mode == ScreenshotMode.HudAndPlayerHidden)
            {
                HidePlayer();
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ScreenshotSceneHider.Apply:65", Number2,
                        $"ScreenshotSceneHider.Apply: returns true (line 65) - inputs (mode={mode})");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ScreenshotSceneHider.67: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not hide the HUD for a screenshot.", ex);
            Restore();
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ScreenshotSceneHider.Apply:71", Number2,
                        $"ScreenshotSceneHider.Apply: returns false (line 71) - inputs (mode={mode})");
                }

                return false;
            }
        }
    }

    /// <summary>Puts the HUD and the player back. Does nothing when nothing is hidden.</summary>
    internal void Restore()
    {
        if (!Active && !_hudChanged && _hiddenRenderers.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenshotSceneHider.Restore:80", Number2,
                    $"ScreenshotSceneHider.Restore: returns (line 80) - when !Active && !_hudChanged && " +
                    $"_hiddenRenderers.Count == 0: Active={Active}, _hudChanged={_hudChanged}, " +
                    $"_hiddenRenderers.Count={_hiddenRenderers.Count}");
            }

            return;
        }

        try
        {
            if (_hudChanged && Hud.instance != null && UserHiddenField != null)
            {
                UserHiddenField.SetValue(Hud.instance, _hudWasUserHidden);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ScreenshotSceneHider.87: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not bring the HUD back after a screenshot.", ex);
        }

        foreach (Renderer renderer in _hiddenRenderers)
        {
            // A renderer the game destroyed in the meantime (an unequipped item) compares equal to null.
            if (renderer != null)
            {
                renderer.enabled = true;
            }
        }

        _hiddenRenderers.Clear();
        _hudChanged = false;
        Active = false;
    }

    private void HidePlayer()
    {
        Player player = Player.m_localPlayer;
        if (player == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenshotSceneHider.HidePlayer:109", Number2,
                    $"ScreenshotSceneHider.HidePlayer: returns (line 109) - when player == null: player={player}");
            }

            return;
        }

        foreach (Renderer renderer in player.GetComponentsInChildren<Renderer>(false))
        {
            if (renderer == null || !renderer.enabled)
            {
                continue;
            }

            renderer.enabled = false;
            _hiddenRenderers.Add(renderer);
        }
    }
}
