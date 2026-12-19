// ClientCaptureService.ScreenshotContext.cs - A one-line snapshot of the game state around a screenshot: is there a
// local player, is ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    // ---------------------------------------------------------------------------------------------------------
    // Diagnostics context
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     A one-line snapshot of the game state around a screenshot: is there a local player, is the game loading,
    ///     teleporting or paused, and is the rolling capture alive. Distinguishes a screen that was genuinely black
    ///     from a capture that went wrong.
    /// </summary>
    private string DescribeScreenshotContext()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DescribeScreenshotContext", Number2,
                $"ClientCaptureService.DescribeScreenshotContext: local player present={Player.m_localPlayer != null}");
        }

        string player;
        try
        {
            Player local = Player.m_localPlayer;
            player = local == null
                ? "none (menu or loading)"
                : "present (teleporting=" + local.IsTeleporting() + ", dead=" + local.IsDead() + ")";
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.ScreenshotContext.35: caught {ex.GetType().FullName}: {ex.Message}");
            }

            player = "unknown (" + ex.GetType().Name + ")";
        }

        string world;
        try
        {
            world = ZNetScene.instance != null ? "loaded" : "not loaded";
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.ScreenshotContext.43: caught {caught.GetType().FullName}: {caught.Message}");
            }

            world = "unknown";
        }

        string paused;
        try
        {
            paused = Game.IsPaused().ToString();
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.ScreenshotContext.47: caught {caught.GetType().FullName}: {caught.Message}");
            }

            paused = "unknown";
        }

        float bufferedAge;
        FrameEntry buffered = GetNewestBufferedFrame(out bufferedAge);
        string bufferedText = buffered == null
            ? "none"
            : "age " + bufferedAge.ToString("0.00", CultureInfo.InvariantCulture) + "s";

        return "player=" + player +
               ", world=" + world +
               ", loadingScreen=" + DescribeLoadingScreen() +
               ", paused=" + paused +
               ", timeScale=" + Time.timeScale.ToString("0.##", CultureInfo.InvariantCulture) +
               ", screen=" + Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode +
               ", bufferedFrame=" + bufferedText;
    }

    /// <summary>
    ///     Whether Valheim's loading screen is showing. Read by reflection (Hud.instance.m_loadingScreen) so a change
    ///     in the game's UI classes can only make this say "unknown", never break the build or the screenshot.
    /// </summary>
    private static string DescribeLoadingScreen()
    {
        string description;

        try
        {
            description = ReadLoadingScreenState();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.DescribeLoadingScreen:110", Number2,
                    $"ClientCaptureService.DescribeLoadingScreen: returns \"unknown\" (line 110) " +
                    $"- {ex.GetType().FullName}: {ex.Message}");
            }

            description = "unknown";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DescribeLoadingScreen:106", Number2,
                $"ClientCaptureService.DescribeLoadingScreen: returns {description} (line 106)");
        }

        return description;
    }

    private static string ReadLoadingScreenState()
    {
        string state = "unknown";
        Type hudType = typeof(Player).Assembly.GetType("Hud");

        if (hudType != null)
        {
            FieldInfo instanceField = AccessTools.Field(hudType, "instance");
            object hud = instanceField != null ? instanceField.GetValue(null) : null;
            state = hud == null ? "no HUD" : DescribeLoadingScreenOf(hudType, hud);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ReadLoadingScreenState", Number2,
                $"ClientCaptureService.ReadLoadingScreenState: returns {state} (line 82) - hudType={hudType}");
        }

        return state;
    }

    private static string DescribeLoadingScreenOf(Type hudType, object hud)
    {
        string state = "unknown";
        FieldInfo screenField = AccessTools.Field(hudType, "m_loadingScreen");
        object screen = screenField != null ? screenField.GetValue(hud) : null;
        GameObject go = GameObjectOf(screen);

        if (go != null)
        {
            state = (go.activeInHierarchy ? "showing" : "hidden") + AlphaText(screen);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DescribeLoadingScreenOf", Number2,
                $"ClientCaptureService.DescribeLoadingScreenOf: returns {state} (line 100) - screen={screen}");
        }

        return state;
    }

    private static GameObject GameObjectOf(object screen)
    {
        GameObject go = screen as GameObject;

        if (go == null)
        {
            var component = screen as Component;
            if (component != null)
            {
                go = component.gameObject;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.GameObjectOf", Number2,
                $"ClientCaptureService.GameObjectOf: returns {go} (line 124) - inputs (screen={screen})");
        }

        return go;
    }

    private static string AlphaText(object screen)
    {
        string text = string.Empty;
        PropertyInfo alpha = AccessTools.Property(screen.GetType(), "alpha");

        if (alpha != null && alpha.PropertyType == typeof(float))
        {
            text = " (alpha " +
                   ((float)alpha.GetValue(screen, null)).ToString("0.00", CultureInfo.InvariantCulture) + ")";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.AlphaText", Number2,
                $"ClientCaptureService.AlphaText: returns {text} (line 142) - inputs (screen={screen})");
        }

        return text;
    }
}
