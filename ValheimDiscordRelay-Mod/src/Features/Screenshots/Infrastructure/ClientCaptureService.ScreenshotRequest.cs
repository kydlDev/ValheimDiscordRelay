// ClientCaptureService.ScreenshotRequest.cs - Which screenshot was asked for (key or F6 hub button) and the hiding of
// the HUD / ...

using System.Collections;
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
            ModLog.Every("ClientCaptureService.ModeFileSuffix", LogSeconds,
                $"ClientCaptureService.ModeFileSuffix(mode={mode})");
        }

        if (mode == ScreenshotMode.HudHidden)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ModeFileSuffix:30", LogSeconds,
                    $"ClientCaptureService.ModeFileSuffix: returns \"-nohud\" (line 30) - inputs (mode={mode})");
            }

            return "-nohud";
        }

        {
            string modeFileSuffix = mode == ScreenshotMode.HudAndPlayerHidden ? "-nohud-noplayer" : string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.ModeFileSuffix:32", LogSeconds,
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

        ScreenshotMode? pressed = null;

        if (ClientConfig.ScreenshotsActive && !ScreenshotRunning)
        {
            pressed = PressedScreenshotMode();

            if (pressed.HasValue && CanStartHotkeyScreenshot(pressed.Value))
            {
                RequestScreenshot(pressed.Value, 0f);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.TickScreenshotHotkeys", LogSeconds,
                $"ClientCaptureService.TickScreenshotHotkeys: pressed={pressed}, _sceneHider={_sceneHider}");
        }
    }

    /// <summary>The kind of screenshot whose key went down this frame, or null. Most specific first.</summary>
    private static ScreenshotMode? PressedScreenshotMode()
    {
        KeyboardShortcut normal = ClientConfig.ScreenshotKey.Value;
        KeyboardShortcut hud = ClientConfig.ScreenshotHudHiddenKey.Value;
        KeyboardShortcut bare = ClientConfig.ScreenshotHudPlayerHiddenKey.Value;
        ScreenshotMode? mode = null;

        // Most specific first: Alt+P must not also count as P.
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
            // no screenshot key went down
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.PressedScreenshotMode", LogSeconds,
                $"ClientCaptureService.PressedScreenshotMode: returns {mode} (line 85)");
        }

        return mode;
    }

    /// <summary>The HUD-free kinds are ignored while the player types in the chat, the console or a text box.</summary>
    private static bool CanStartHotkeyScreenshot(ScreenshotMode mode)
    {
        bool can = ClientConfig.ScreenshotKindActive(mode) &&
                   !(mode != ScreenshotMode.Normal && ClientTextUtils.IsTypingInGame());

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CanStartHotkeyScreenshot", LogSeconds,
                $"ClientCaptureService.CanStartHotkeyScreenshot: returns {can} (line 100) - inputs (mode={mode})");
        }

        return can;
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
        KeyCode mainKey = shortcut.MainKey;
        bool down = mainKey != KeyCode.None && Input.GetKeyDown(mainKey) &&
                    AllModifiersHeld(shortcut) && !SiblingModifierHeld(shortcut, siblings, mainKey);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsScreenshotHotkeyDown", LogSeconds,
                $"ClientCaptureService.IsScreenshotHotkeyDown: returns {down} (line 118) - inputs " +
                $"(shortcut={shortcut})");
        }

        return down;
    }

    private static bool AllModifiersHeld(KeyboardShortcut shortcut)
    {
        bool allHeld = true;

        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            allHeld = allHeld && IsHeld(modifier);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.AllModifiersHeld", LogSeconds,
                $"ClientCaptureService.AllModifiersHeld: returns {allHeld} (line 135) - inputs (shortcut={shortcut})");
        }

        return allHeld;
    }

    /// <summary>True when another shortcut on the same main key has an extra modifier that is held.</summary>
    private static bool SiblingModifierHeld(KeyboardShortcut shortcut, KeyboardShortcut[] siblings, KeyCode mainKey)
    {
        bool held = false;

        foreach (KeyboardShortcut other in siblings)
        {
            held = held || (other.MainKey == mainKey && ExtraModifierHeld(shortcut, other));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SiblingModifierHeld", LogSeconds,
                $"ClientCaptureService.SiblingModifierHeld: returns {held} (line 152) - inputs (mainKey={mainKey})");
        }

        return held;
    }

    private static bool ExtraModifierHeld(KeyboardShortcut shortcut, KeyboardShortcut other)
    {
        bool held = false;

        foreach (KeyCode modifier in other.Modifiers)
        {
            held = held || (!shortcut.Modifiers.Contains(modifier) && IsHeld(modifier));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ExtraModifierHeld", LogSeconds,
                $"ClientCaptureService.ExtraModifierHeld: returns {held} (line 168) - inputs (other={other})");
        }

        return held;
    }

    private static bool IsHeld(KeyCode key)
    {
        bool held = Input.GetKey(key) || Input.GetKey(OtherSide(key));

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsHeld", LogSeconds,
                $"ClientCaptureService.IsHeld: returns {held} (line 181) - inputs (key={key})");
        }

        return held;
    }

    /// <summary>The other hand's key for a left or right modifier; any other key is its own.</summary>
    private static KeyCode OtherSide(KeyCode key)
    {
        KeyCode other;

        switch (key)
        {
            case KeyCode.LeftAlt:
                other = KeyCode.RightAlt;
                break;
            case KeyCode.RightAlt:
                other = KeyCode.LeftAlt;
                break;
            case KeyCode.LeftControl:
                other = KeyCode.RightControl;
                break;
            case KeyCode.RightControl:
                other = KeyCode.LeftControl;
                break;
            case KeyCode.LeftShift:
                other = KeyCode.RightShift;
                break;
            case KeyCode.RightShift:
                other = KeyCode.LeftShift;
                break;
            default:
                other = key; // every other key has no second side
                break;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.OtherSide", LogSeconds,
                $"ClientCaptureService.OtherSide: returns {other} (line 200) - inputs (key={key})");
        }

        return other;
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
        bool started = false;

        if (!ClientConfig.ScreenshotKindActive(mode))
        {
            RelayDiagnostics.Debug("[Screenshot] The " + mode +
                                   " screenshot is off or has no webhook; the request is ignored.");
        }
        else if (ScreenshotRunning)
        {
            RelayDiagnostics.Debug("[Screenshot] A screenshot is already running; the " + mode +
                                   " request is ignored.");
        }
        else
        {
            _host.StartCoroutine(CaptureRequestedScreenshot(mode, delaySeconds));
            started = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RequestScreenshot", LogSeconds,
                $"ClientCaptureService.RequestScreenshot: returns {started} (line 138) - inputs (mode={mode}, " +
                $"delaySeconds={delaySeconds})");
        }

        return started;
    }

    private IEnumerator CaptureRequestedScreenshot(ScreenshotMode mode, float delaySeconds)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureRequestedScreenshot", LogSeconds,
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
