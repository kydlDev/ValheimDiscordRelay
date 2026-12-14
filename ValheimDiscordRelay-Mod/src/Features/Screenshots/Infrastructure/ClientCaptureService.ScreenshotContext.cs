// ClientCaptureService.ScreenshotContext.cs - A one-line snapshot of the game state around a screenshot: is there a
// local player, is ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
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
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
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
        try
        {
            Type hudType = typeof(Player).Assembly.GetType("Hud");
            if (hudType == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DescribeLoadingScreen:74", Number2,
                        $"ClientCaptureService.DescribeLoadingScreen: returns \"unknown\" (line 74) - when hudType " +
                        $"== null: hudType={hudType}");
                }

                return "unknown";
            }

            const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            FieldInfo instanceField = hudType.GetField("instance", AnyStatic);
            object hud = instanceField != null ? instanceField.GetValue(null) : null;
            if (hud == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DescribeLoadingScreen:82", Number2,
                        $"ClientCaptureService.DescribeLoadingScreen: returns \"no HUD\" (line 82) - when hud == " +
                        $"null: hud={hud}");
                }

                return "no HUD";
            }

            FieldInfo screenField = hudType.GetField("m_loadingScreen", AnyInstance);
            object screen = screenField != null ? screenField.GetValue(hud) : null;
            if (screen == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DescribeLoadingScreen:87", Number2,
                        $"ClientCaptureService.DescribeLoadingScreen: returns \"unknown\" (line 87) - when screen == " +
                        $"null: screen={screen}");
                }

                return "unknown";
            }

            var go = screen as GameObject;
            if (go == null)
            {
                var component = screen as Component;
                if (component != null)
                {
                    go = component.gameObject;
                }
            }

            if (go == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DescribeLoadingScreen:98", Number2,
                        $"ClientCaptureService.DescribeLoadingScreen: returns \"unknown\" (line 98) - when go == " +
                        $"null: go={go}");
                }

                return "unknown";
            }

            string state = go.activeInHierarchy ? "showing" : "hidden";

            PropertyInfo alpha = screen.GetType().GetProperty("alpha", AnyInstance);
            if (alpha != null && alpha.PropertyType == typeof(float))
            {
                state += " (alpha " +
                         ((float)alpha.GetValue(screen, null)).ToString("0.00", CultureInfo.InvariantCulture) + ")";
            }

            {
                string describeLoadingScreen = state;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DescribeLoadingScreen:106", Number2,
                        $"ClientCaptureService.DescribeLoadingScreen: returns {describeLoadingScreen} (line 106)");
                }

                return describeLoadingScreen;
            }
        }
        catch (Exception ex)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.DescribeLoadingScreen:110", Number2,
                        $"ClientCaptureService.DescribeLoadingScreen: returns \"unknown\" (line 110) " +
                        $"- {ex.GetType().FullName}: {ex.Message}");
                }

                return "unknown";
            }
        }
    }
}
