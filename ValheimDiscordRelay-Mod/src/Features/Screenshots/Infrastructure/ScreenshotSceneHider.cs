// ScreenshotSceneHider.cs - What a manual screenshot shows

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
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
internal sealed class ScreenshotSceneHider
{
    private const double LogSeconds = 2d;

    // Ctrl+F3 in Valheim flips Hud.m_userHidden; setting it is the same thing as pressing the key.
    private static readonly FieldInfo UserHiddenField = AccessTools.Field(typeof(Hud), "m_userHidden");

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
        Restore();
        bool applied = mode == ScreenshotMode.Normal;
        try
        {
            if (!applied && Hud.instance != null && UserHiddenField != null)
            {
                _hudWasUserHidden = (bool)UserHiddenField.GetValue(Hud.instance);
                UserHiddenField.SetValue(Hud.instance, true);
                _hudChanged = true;
                Active = true;
                if (mode == ScreenshotMode.HudAndPlayerHidden)
                {
                    HidePlayer();
                }

                applied = true;
            }
        }
        catch (Exception ex)
        {
            RuleLog.Verbose($"ScreenshotSceneHider.Apply: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Error("Could not hide the HUD for a screenshot.", ex);
            Restore();
            applied = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotSceneHider.Apply", LogSeconds,
                $"ScreenshotSceneHider.Apply: mode={mode}: returns {applied}");
        }

        return applied;
    }

    /// <summary>Puts the HUD and the player back. Does nothing when nothing is hidden.</summary>
    internal void Restore()
    {
        if (_hudChanged)
        {
            ShowHud();
        }

        // A renderer the game destroyed in the meantime (an unequipped item) compares equal to null.
        foreach (Renderer renderer in _hiddenRenderers.FindAll(hidden => hidden != null))
        {
            renderer.enabled = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotSceneHider.Restore", LogSeconds,
                $"ScreenshotSceneHider.Restore: active={Active}, hud={_hudChanged}, {_hiddenRenderers.Count} " +
                $"renderer(s)");
        }

        _hiddenRenderers.Clear();
        _hudChanged = false;
        Active = false;
    }

    private void ShowHud()
    {
        try
        {
            if (Hud.instance != null && UserHiddenField != null)
            {
                UserHiddenField.SetValue(Hud.instance, _hudWasUserHidden);
            }
        }
        catch (Exception ex)
        {
            RuleLog.Verbose($"ScreenshotSceneHider.ShowHud: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Error("Could not bring the HUD back after a screenshot.", ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotSceneHider.ShowHud", LogSeconds,
                $"ScreenshotSceneHider.ShowHud: hidden by the player={_hudWasUserHidden}");
        }
    }

    private void HidePlayer()
    {
        Player player = Player.m_localPlayer;
        if (player == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenshotSceneHider.HidePlayer:109", LogSeconds,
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
