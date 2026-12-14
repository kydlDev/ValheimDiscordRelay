// ClientCaptureService.Clip.cs - Manual clips: press the hotkey and the last few seconds plus the next few seconds are
// ...

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Manual clips: press the hotkey and the last few seconds plus the next few seconds are sent to Discord as an
///     animated WebP, under the sender name "ValheimRelay Clips". Like the boss video, a clip does NOT capture anything
///     itself. The rolling frame buffer (see ClientCaptureService.RollingBuffer.cs) already holds the last ~4 seconds,
///     so on the key press the clip only remembers its time window, waits for the "post" part to be recorded, and then
///     copies that window out of the buffer. The frames are shared by reference, never removed, so a death or boss
///     video in the same moment is not affected. While a clip waits for its post part, pruning of the buffer is paused
///     (see CaptureRollingFrame). The buffer's frame rate and resolution are the ones of [Player Deaths] Client - Video
///     FPS / Resolution. The buffer runs whenever death videos are on OR clips are ready (see
///     <see cref="RollingBufferWanted" />), so clips work with death videos switched off. One clip at a time: a key
///     press while the previous clip is still being recorded or sent is ignored.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService
{
    private const int ClipMaxUploadBytes = 20 * 1024 * 1024;

    /// <summary>
    ///     Set once Discord has refused the normal sender name and accepted the fallback; later clips go straight to
    ///     the fallback.
    /// </summary>
    private static volatile bool _clipSenderNameRejected;

    private float _clipEnd;

    private string _clipPlayerName;

    /// <summary>True while the clip is being staged / encoded / uploaded on a worker thread.</summary>
    private volatile bool _clipProcessing;

    /// <summary>
    ///     True from the key press until the post part has been recorded (frames must not be pruned meanwhile).
    /// </summary>
    private volatile bool _clipRecording;

    /// <summary>The clip's time window, in Time.unscaledTime. Main thread only.</summary>
    private float _clipStart;

    /// <summary>
    ///     Text for the in-game notice; written by the worker thread, shown by the main thread (see
    ///     ShowPendingClipNotice).
    /// </summary>
    private string _pendingClipNotice;

    private bool _warnedClipWebhookEmpty;

    /// <summary>
    ///     True when the rolling frame buffer must be running: for death videos, or because a clip can be taken.
    /// </summary>
    private static bool RollingBufferWanted => ClientConfig.DeathVideoActive || ClipConfig.Ready;

    /// <summary>True while a clip is being recorded, staged, encoded or sent.</summary>
    internal bool ClipBusy => _clipRecording || _clipProcessing;

    private static void ClipLog(string message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ClipLog", Number2, $"ClientCaptureService.ClipLog(message={message})");
        }

        RelayDiagnostics.Debug("[Clip] " + message);
    }

    // --------------------------------------------------------------------------------------------------------- Hotkey
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Called every frame from Tick(): shows a finished clip's in-game notice and starts a new clip on the hotkey.
    /// </summary>
    private void TickClip()
    {
        ShowPendingClipNotice();

        if (!ClipConfig.Active)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickClip:80", Number2,
                    $"ClientCaptureService.TickClip: returns (line 80) - when !ClipConfig.Active: " +
                    $"ClipConfig.Active={ClipConfig.Active}");
            }

            return;
        }

        if (!(ClipConfig.Pad.Down() || IsHotkeyComboDown(ClipConfig.Key.Value)))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickClip:83", Number2,
                    $"ClientCaptureService.TickClip: returns (line 83) - when " +
                    $"!IsHotkeyComboDown(ClipConfig.Key.Value): ClipConfig.Key.Value={ClipConfig.Key.Value}");
            }

            return;
        }

        // A letter key must not start a clip while the player is typing (chat, console, sign / map pin text).
        if (ClientTextUtils.IsTypingInGame())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickClip:87", Number2,
                    $"ClientCaptureService.TickClip: returns (line 87) - typing in " +
                    $"game: {ClientTextUtils.IsTypingInGame()}");
            }

            return;
        }

        BeginClip();
    }

    /// <summary>
    ///     True on the frame the shortcut is completed: every key of it is held and at least one of them went down in
    ///     this frame. So "F9 + LeftControl" works whichever key is pressed first, and keys that are not part of the
    ///     shortcut are ignored (walking, sprinting). Single-key shortcuts behave like a normal key press.
    /// </summary>
    private static bool IsHotkeyComboDown(KeyboardShortcut shortcut)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsHotkeyComboDown", Number2,
                $"ClientCaptureService.IsHotkeyComboDown(shortcut={shortcut})");
        }

        KeyCode mainKey = shortcut.MainKey;
        if (mainKey == KeyCode.None)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.IsHotkeyComboDown:102", Number2,
                    $"ClientCaptureService.IsHotkeyComboDown: returns false (line 102) - inputs (shortcut={shortcut})");
            }

            return false;
        }

        bool allHeld = Input.GetKey(mainKey);
        bool anyWentDown = Input.GetKeyDown(mainKey);

        foreach (KeyCode modifier in shortcut.Modifiers)
        {
            if (!Input.GetKey(modifier))
            {
                allHeld = false;
            }

            if (Input.GetKeyDown(modifier))
            {
                anyWentDown = true;
            }
        }

        {
            bool isHotkeyComboDown = allHeld && anyWentDown;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.IsHotkeyComboDown:116", Number2,
                    $"ClientCaptureService.IsHotkeyComboDown: returns {isHotkeyComboDown} (line 116)");
            }

            return isHotkeyComboDown;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Recording window
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Starts a clip exactly as its hotkey does (used by the in-game test hooks).
    /// </summary>
    /// <returns>True when a clip is now being recorded.</returns>
    internal bool RequestClip()
    {
        if (!ClipConfig.Active)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"ClientCaptureService.RequestClip: returns false (line 131) - when !ClipConfig.Active: " +
                    $"ClipConfig.Active={ClipConfig.Active}");
            }

            return false;
        }

        BeginClip();
        {
            bool requestClip = _clipRecording;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ClientCaptureService.RequestClip: returns {requestClip} (line 134)");
            }

            return requestClip;
        }
    }

    private void BeginClip()
    {
        if (QuitRequested)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.BeginClip:144", Number2,
                    $"ClientCaptureService.BeginClip: returns (line 144) - when QuitRequested: " +
                    $"QuitRequested={QuitRequested}");
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(ClipConfig.WebhookUrl.Value))
        {
            if (!_warnedClipWebhookEmpty)
            {
                _warnedClipWebhookEmpty = true;
                RelayDiagnostics.Warning("Clip requested, but [Clips] Server - Webhook URL is empty.");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.BeginClip:154", Number2,
                        $"ClientCaptureService.BeginClip: returns (line 154) - when " +
                        $"string.IsNullOrWhiteSpace(ClipConfig.WebhookUrl.Value): " +
                        $"ClipConfig.WebhookUrl.Value={ClipConfig.WebhookUrl.Value}");
                }

                return;
            }
        }

        if (_clipRecording || _clipProcessing)
        {
            RelayDiagnostics.Info(
                "Clip hotkey pressed while the previous clip is still being recorded or sent; ignored.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.BeginClip:160", Number2,
                        $"ClientCaptureService.BeginClip: returns (line 160) - when _clipRecording || " +
                        $"_clipProcessing: _clipRecording={_clipRecording}, _clipProcessing={_clipProcessing}");
                }

                return;
            }
        }

        int pre = Mathf.Clamp(ClipConfig.PreDuration.Value, 2, 4);
        int post = Mathf.Clamp(ClipConfig.PostDuration.Value, 2, 4);
        float now = Time.unscaledTime;

        // The name is read now, on the main thread. After a death the local player does not exist for a moment.
        string playerName = null;
        if (ClipConfig.IncludePlayerName.Value)
        {
            playerName = Player.m_localPlayer != null ? ClientTextUtils.GetLocalPlayerName() : _lastKnownPlayerName;
        }

        _clipStart = now - pre;
        _clipEnd = now + post;
        _clipPlayerName = playerName;
        _clipRecording = true;

        RelayDiagnostics.Info("Clip hotkey pressed; saving the last " + pre + " s and the next " + post + " s.");

        _host.StartCoroutine(FinishClipRecording());
    }

    private IEnumerator FinishClipRecording()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishClipRecording", Number2,
                $"ClientCaptureService.FinishClipRecording: _clipStart={_clipStart}, _clipEnd={_clipEnd}");
        }

        float start = _clipStart;
        float end = _clipEnd;
        string playerName = _clipPlayerName;

        while (Time.unscaledTime < end)
        {
            yield return null;
        }

        // Processing is switched on before recording is switched off, so there is never a moment when neither is set.
        _clipProcessing = true;
        _clipRecording = false;

        var selected = new List<FrameEntry>();

        // Copy, never remove (see the class comment).
        lock (_sync)
        {
            for (int i = 0; i < _frames.Count; i++)
            {
                FrameEntry frame = _frames[i];
                if (frame.Time >= start && frame.Time <= end)
                {
                    selected.Add(frame);
                }
            }

            selected.Sort((a, b) => a.Time.CompareTo(b.Time));
        }

        ClipLog("Clip window complete. Selected " + selected.Count + " frames.");

        if (selected.Count == 0)
        {
            RelayDiagnostics.Warning(
                "No frames were buffered for the clip; nothing was uploaded. " +
                "(The frame buffer only runs while [Clips] is enabled with a webhook, or death videos are on.)");

            SetClipNotice("Clip could not be sent: nothing was recorded.");
            _clipProcessing = false;
            yield break;
        }

        // Everything the worker thread needs is read here, on the main thread.
        string webhookUrl = ClipConfig.WebhookUrl.Value.Trim();
        int fps = Mathf.Clamp(ClientConfig.DeathVideoFps.Value, 20, 30);
        int[] durations = PlanFrameDurations("Clip", selected, fps, end - start);
        string content = string.IsNullOrWhiteSpace(playerName) ? null : playerName + " saved a clip.";

        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                List<StagedFrame> staged = StageDeathFrames(selected, durations, "clip-");
                ClipLog("Frame staging complete. Staged " + staged.Count + " of " + selected.Count + " frames.");
                ProcessClipVideo(webhookUrl, content, staged);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ClientCaptureService.Clip.235: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Clip processing failed.", ex);
                _clipProcessing = false;
            }
        });
    }

    // --------------------------------------------------------------------------------------------------------- Encode
    // + upload (worker thread)
    // ---------------------------------------------------------------------------------------------------------

    // --------------------------------------------------------------------------------------------------------- In-game
    // notice
    //
    // Shown when the clip is finished, never when the key is pressed: a message at the moment of the press would sit in
    // the top-left corner of the very footage that is still being recorded.
    // ---------------------------------------------------------------------------------------------------------
}
