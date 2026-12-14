// ClientCaptureService.ScreenshotRequest.cs - Which screenshot was asked for (key or F6 hub button) and the hiding of
// the HUD / ...

using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Which screenshot was asked for (key or F6 hub button) and the hiding of the HUD / player around it.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService
{
    /// <summary>
    ///     Frames to wait after hiding the HUD so the game has drawn a frame without it before the capture starts.
    /// </summary>
    private const int HiddenSettleFrames = 2;

    private readonly ScreenshotSceneHider _sceneHider = new();

    /// <summary>What the screenshot in progress shows; Normal when none is running.</summary>
    private ScreenshotMode _screenshotMode = ScreenshotMode.Normal;

    /// <summary>
    ///     True while a screenshot is waiting, being captured or uploading its capture (read by the TestLab hooks).
    /// </summary>
    internal bool ScreenshotRunning { get; private set; }

    /// <summary>The suffix of the uploaded file name that tells which kind of screenshot it is.</summary>
    private static string ModeFileSuffix(ScreenshotMode mode)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ModeFileSuffix", Number2,
                $"ClientCaptureService.ModeFileSuffix(mode={mode})");
        }

        if (mode == ScreenshotMode.HudHidden)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ModeFileSuffix:30", Number2,
                    $"ClientCaptureService.ModeFileSuffix: returns \"-nohud\" (line 30) - inputs (mode={mode})");
            }

            return "-nohud";
        }

        {
            string modeFileSuffix = mode == ScreenshotMode.HudAndPlayerHidden ? "-nohud-noplayer" : string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ModeFileSuffix:32", Number2,
                    $"ClientCaptureService.ModeFileSuffix: returns {modeFileSuffix} (line 32)");
            }

            return modeFileSuffix;
        }
    }

    /// <summary>
    ///     Called every frame: checks the three screenshot keys. The normal screenshot (HUD on) works at any time; the
    ///     two HUD-free ones are ignored while the player types in the chat, the console or a text box (P is a letter).
    /// </summary>
    private void TickScreenshotHotkeys()
    {
        // Safety net: if a screenshot coroutine was killed half way, the HUD must not stay hidden.
        if (!ScreenshotRunning)
        {
            _sceneHider.Restore();
        }

        if (!ClientConfig.ScreenshotsActive || ScreenshotRunning)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickScreenshotHotkeys:47", Number2,
                    $"ClientCaptureService.TickScreenshotHotkeys: returns (line 47) - when " +
                    $"!ClientConfig.ScreenshotsActive || _screenshotInProgress: " +
                    $"ClientConfig.ScreenshotsActive={ClientConfig.ScreenshotsActive}, " +
                    $"_screenshotInProgress={ScreenshotRunning}");
            }

            return;
        }

        KeyboardShortcut normal = ClientConfig.ScreenshotKey.Value;
        KeyboardShortcut hud = ClientConfig.ScreenshotHudHiddenKey.Value;
        KeyboardShortcut bare = ClientConfig.ScreenshotHudPlayerHiddenKey.Value;

        // Most specific first: Alt+P must not also count as P.
        ScreenshotMode mode;
        if (ClientConfig.ScreenshotBarePad.Down() || IsScreenshotHotkeyDown(bare, hud, normal))
        {
            mode = ScreenshotMode.HudAndPlayerHidden;
        }
        else if (ClientConfig.ScreenshotHudPad.Down() || IsScreenshotHotkeyDown(hud, bare, normal))
        {
            mode = ScreenshotMode.HudHidden;
        }
        else if (ClientConfig.ScreenshotPad.Down() || IsScreenshotHotkeyDown(normal, bare, hud))
        {
            mode = ScreenshotMode.Normal;
        }
        else
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickScreenshotHotkeys:62", Number2,
                    $"ClientCaptureService.TickScreenshotHotkeys: returns (line 62) - state: " +
                    $"_sceneHider={_sceneHider}");
            }

            return;
        }

        if (!ClientConfig.ScreenshotKindActive(mode))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickScreenshotHotkeys:65", Number2,
                    $"ClientCaptureService.TickScreenshotHotkeys: returns (line 65) - when " +
                    $"!ClientConfig.ScreenshotKindActive(mode): mode={mode}");
            }

            return;
        }

        if (mode != ScreenshotMode.Normal && ClientTextUtils.IsTypingInGame())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickScreenshotHotkeys:68", Number2,
                    $"ClientCaptureService.TickScreenshotHotkeys: returns (line 68) - when mode != " +
                    $"ScreenshotMode.Normal && ClientTextUtils.IsTypingInGame(): mode={mode}, " +
                    $"ScreenshotMode.Normal={ScreenshotMode.Normal}");
            }

            return;
        }

        RequestScreenshot(mode, 0f);
    }

    /// <summary>
    ///     True on the frame the shortcut's key goes down. Deliberately not <c>KeyboardShortcut.IsDown()</c>: BepInEx's
    ///     version also rejects the press while any other key (W, Shift) is held, which made the screenshot silently
    ///     fail during gameplay. Here only the main key and the configured modifiers matter. A key that another
    ///     shortcut shares (P and Alt+P) only counts when none of the OTHER shortcut's extra modifiers is held. Left
    ///     and right Alt / Ctrl / Shift count the same.
    /// </summary>
    private static bool IsScreenshotHotkeyDown(KeyboardShortcut shortcut, params KeyboardShortcut[] siblings)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsScreenshotHotkeyDown", Number2,
                $"ClientCaptureService.IsScreenshotHotkeyDown(shortcut={shortcut})");
        }

        KeyCode mainKey = shortcut.MainKey;
        if (mainKey == KeyCode.None || !Input.GetKeyDown(mainKey))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.IsScreenshotHotkeyDown:84", Number2,
                    $"ClientCaptureService.IsScreenshotHotkeyDown: returns false (line 84) - inputs " +
                    $"(shortcut={shortcut})");
            }

            return false;
        }

        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            if (!IsHeld(modifier))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.IsScreenshotHotkeyDown:89", Number2,
                        $"ClientCaptureService.IsScreenshotHotkeyDown: returns false (line 89) - inputs " +
                        $"(shortcut={shortcut})");
                }

                return false;
            }
        }

        foreach (KeyboardShortcut other in siblings)
        {
            if (other.MainKey != mainKey)
            {
                continue;
            }

            foreach (KeyCode modifier in other.Modifiers)
            {
                if (!shortcut.Modifiers.Contains(modifier) && IsHeld(modifier))
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.IsScreenshotHotkeyDown:100", Number2,
                            $"ClientCaptureService.IsScreenshotHotkeyDown: returns false (line 100) - inputs " +
                            $"(shortcut={shortcut})");
                    }

                    return false;
                }
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.IsScreenshotHotkeyDown:104", Number2,
                    $"ClientCaptureService.IsScreenshotHotkeyDown: returns true (line 104) - inputs " +
                    $"(shortcut={shortcut})");
            }

            return true;
        }
    }

    private static bool IsHeld(KeyCode key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsHeld", Number2, $"ClientCaptureService.IsHeld(key={key})");
        }

        switch (key)
        {
            case KeyCode.LeftAlt:
            case KeyCode.RightAlt:
            {
                bool isHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.IsHeld:114", Number2,
                        $"ClientCaptureService.IsHeld: returns {isHeld} (line 114)");
                }

                return isHeld;
            }
            case KeyCode.LeftControl:
            case KeyCode.RightControl:
            {
                bool isHeldResult = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.IsHeld:117", Number2,
                        $"ClientCaptureService.IsHeld: returns {isHeldResult} (line 117)");
                }

                return isHeldResult;
            }
            case KeyCode.LeftShift:
            case KeyCode.RightShift:
            {
                bool keyResult = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.IsHeld:120", Number2,
                        $"ClientCaptureService.IsHeld: returns {keyResult} (line 120)");
                }

                return keyResult;
            }
            default:
            {
                bool keyValue = Input.GetKey(key);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.IsHeld:122", Number2,
                        $"ClientCaptureService.IsHeld: returns {keyValue} (line 122)");
                }

                return keyValue;
            }
        }
    }

    /// <summary>
    ///     Starts one screenshot of the given kind (from a key or from the F6 hub). Does nothing while another one is
    ///     running.
    /// </summary>
    /// <param name="mode">What the screenshot shows.</param>
    /// <param name="delaySeconds">How long to wait first, e.g. for the F6 window to disappear.</param>
    /// <returns>
    ///     False when nothing was started (this kind is off or has no webhook, or another screenshot is running).
    /// </returns>
    internal bool RequestScreenshot(ScreenshotMode mode, float delaySeconds)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RequestScreenshot", Number2,
                $"ClientCaptureService.RequestScreenshot(mode={mode}, delaySeconds={delaySeconds})");
        }

        if (!ClientConfig.ScreenshotKindActive(mode))
        {
            RelayDiagnostics.Debug("[Screenshot] The " + mode +
                                   " screenshot is off or has no webhook; the request is ignored.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.RequestScreenshot:138", Number2,
                        $"ClientCaptureService.RequestScreenshot: returns false (line 138) - inputs (mode={mode}, " +
                        $"delaySeconds={delaySeconds})");
                }

                return false;
            }
        }

        if (ScreenshotRunning)
        {
            RelayDiagnostics.Debug("[Screenshot] A screenshot is already running; the " + mode +
                                   " request is ignored.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.RequestScreenshot:144", Number2,
                        $"ClientCaptureService.RequestScreenshot: returns false (line 144) - inputs (mode={mode}, " +
                        $"delaySeconds={delaySeconds})");
                }

                return false;
            }
        }

        _host.StartCoroutine(CaptureRequestedScreenshot(mode, delaySeconds));
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.RequestScreenshot:148", Number2,
                    $"ClientCaptureService.RequestScreenshot: returns true (line 148) - inputs (mode={mode}, " +
                    $"delaySeconds={delaySeconds})");
            }

            return true;
        }
    }

    private IEnumerator CaptureRequestedScreenshot(ScreenshotMode mode, float delaySeconds)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureRequestedScreenshot", Number2,
                $"ClientCaptureService.CaptureRequestedScreenshot(mode={mode}, delaySeconds={delaySeconds})");
        }

        // Set at once, so no second request starts during the delay or while the HUD is hidden.
        ScreenshotRunning = true;

        try
        {
            if (delaySeconds > 0f)
            {
                float until = Time.unscaledTime + delaySeconds;
                while (Time.unscaledTime < until)
                {
                    yield return null;
                }
            }

            if (!_sceneHider.Apply(mode))
            {
                RelayDiagnostics.Warning("Screenshot (" + mode +
                                         ") skipped: the HUD could not be hidden in this game version.");
                yield break;
            }

            if (mode != ScreenshotMode.Normal)
            {
                for (int i = 0; i < HiddenSettleFrames; i++)
                {
                    yield return null;
                }
            }

            _screenshotMode = mode;
            RelayDiagnostics.Info("Screenshot requested: " + mode + ".");

            // Run the capture inside this coroutine (not as a nested one) so the HUD is restored in the same step the
            // capture ends.
            IEnumerator capture = CaptureManualScreenshot();
            while (capture.MoveNext())
            {
                yield return capture.Current;
            }
        }
        finally
        {
            _screenshotMode = ScreenshotMode.Normal;
            _sceneHider.Restore();
            ScreenshotRunning = false;
        }
    }
}
