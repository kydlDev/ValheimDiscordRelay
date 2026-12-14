// ClientCaptureService.BossVideo.cs - Boss death video. Normally (shared mode, while [Player Deaths] Client - Video
// Enabled ...

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Boss death video. Normally (shared mode, while [Player Deaths] Client - Video Enabled is on) it does NOT capture
///     anything itself: the player-death recorder already keeps the last few seconds of frames in memory, so the boss
///     clip is cut from those same frames. One capture + JPEG encode per frame, however many clips are wanted. In this
///     mode the clip uses the death video's FPS and resolution; only the boss Pre/Post durations are its own. If the
///     death video is switched off, it falls back to its own rolling buffer with its own settings ([Boss Death] Video
///     *), which only runs while this client is fighting a boss it owns (and for the post-death window), so it costs
///     nothing the rest of the time. With [Boss Death] Video Source = Last Attacker the boss owner asks the player who
///     landed the last hit to record instead (BossVideoRpc). That player's game cuts the clip from its own
///     death-recorder frames, so its FPS and resolution apply, and tells the owner when it is ready. The owner's own
///     clip is only used if that fails.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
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
    private const double Number2 = 2d;

    /// <summary>Keep buffering this long after the last boss hit this client handled.</summary>
    private const float BossEngagedSeconds = 45f;

    /// <summary>
    ///     How long past the end of its own clip the boss owner waits for the last attacker's answer before it uses its
    ///     own video. The answer normally arrives within a fraction of a second of the death.
    /// </summary>
    private const float RemoteReplyGraceSeconds = 1.5f;

    private readonly List<FrameEntry> _bossFrames = new();

    private readonly CaptureScheduler _bossScheduler = new();

    private readonly object _bossSync = new();

    /// <summary>
    ///     Boss identity of the clip being recorded; lets the tracker release the held-back announcement.
    /// </summary>
    private string _bossAnnounceKey;

    private float _bossDeathTime;
    private int _bossEncodeHeight;
    private Texture2D _bossEncodeTexture;
    private int _bossEncodeWidth;

    private float _bossEngagedUntil = -1f;

    private ScreenCapturePipeline _bossPipeline;
    private volatile bool _bossProcessing;
    private volatile bool _bossRecording;

    /// <summary>
    ///     Peer id of the boss owner when this clip is recorded on its request (Video Source = Last Attacker);
    ///     0 when this client owns the boss itself.
    /// </summary>
    private long _bossRemoteOwner;

    /// <summary>
    ///     True when the current boss clip is being cut from the death recorder's frames (decided when it starts).
    /// </summary>
    private volatile bool _bossUsesSharedFrames;

    private string _bossVideoAvatarUrl;
    private bool _warnedBossWebhookEmpty;

    /// <summary>
    ///     Shared mode: the boss clip reuses the frames the player-death recorder is already capturing.
    /// </summary>
    private static bool UsesSharedDeathFrames()
    {
        {
            bool usesSharedDeathFrames = ClientConfig.DeathVideoActive;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.UsesSharedDeathFrames:74", Number2,
                    $"ClientCaptureService.UsesSharedDeathFrames: returns {usesSharedDeathFrames} (line 74)");
            }

            return usesSharedDeathFrames;
        }
    }

    /// <summary>
    ///     Called whenever this client applies a hit to a boss it owns; keeps the rolling buffer running.
    /// </summary>
    internal void NoteBossEngaged()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.NoteBossEngaged", Number2,
                $"ClientCaptureService.NoteBossEngaged: _bossEngagedUntil={_bossEngagedUntil}");
        }

        _bossEngagedUntil = Time.unscaledTime + BossEngagedSeconds;
    }

    /// <summary>
    ///     Called every frame from Tick(). Captures boss frames only while engaged/recording, and frees them otherwise.
    /// </summary>
    private void TickBossVideo()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.TickBossVideo", Number2,
                $"ClientCaptureService.TickBossVideo: _bossRecording={_bossRecording}, " +
                $"_bossUsesSharedFrames={_bossUsesSharedFrames}");
        }

        // Shared mode: the death recorder is the only thing capturing; nothing to do here. (A clip that is already
        // recording keeps the mode it started with.)
        bool shared = _bossRecording ? _bossUsesSharedFrames : UsesSharedDeathFrames();
        if (shared)
        {
            if (!_bossRecording)
            {
                lock (_bossSync)
                {
                    if (_bossFrames.Count > 0)
                    {
                        _bossFrames.Clear();
                    }
                }
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.TickBossVideo:106", Number2,
                        $"ClientCaptureService.TickBossVideo: returns (line 106) - when shared: shared={shared}");
                }

                return;
            }
        }

        bool wanted = BossConfig.On &&
                      BossConfig.ClientOn &&
                      BossConfig.VideoEnabled.Value &&
                      !string.IsNullOrWhiteSpace(BossConfig.WebhookUrl.Value);

        bool active = wanted &&
                      !_bossProcessing &&
                      (_bossRecording || Time.unscaledTime < _bossEngagedUntil);

        if (!active)
        {
            if (!_bossRecording)
            {
                lock (_bossSync)
                {
                    if (_bossFrames.Count > 0)
                    {
                        _bossFrames.Clear();
                    }
                }
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.TickBossVideo:129", Number2,
                        $"ClientCaptureService.TickBossVideo: returns (line 129) - when !active: active={active}");
                }

                return;
            }
        }

        int fps = Mathf.Clamp(BossConfig.VideoFps.Value, 20, 30);

        if (_bossScheduler.TryBegin(Time.unscaledTime, fps))
        {
            _host.StartCoroutine(CaptureBossFrame());
        }
    }

    private IEnumerator CaptureBossFrame()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureBossFrame", Number2,
                $"ClientCaptureService.CaptureBossFrame: _bossScheduler={_bossScheduler}, " +
                $"_bossPipeline={_bossPipeline}");
        }

        // TickBossVideo has already counted this capture as in flight; it is released exactly once.
        Action release = CreateSlotRelease(_bossScheduler);
        yield return new WaitForEndOfFrame();

        if (_bossPipeline == null)
        {
            _bossPipeline = new ScreenCapturePipeline();
        }

        int width, height;
        BossConfig.GetVideoResolution(out width, out height);

        float capturedAt = Time.unscaledTime;

        _bossPipeline.CaptureAsync(
            width,
            height,
            (rgb24, w, h) => OnBossFrameCaptured(rgb24, w, h, capturedAt, release),
            release);
    }

    private void OnBossFrameCaptured(byte[] rgb24, int width, int height, float capturedAt, Action release)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.OnBossFrameCaptured", Number2,
                $"ClientCaptureService.OnBossFrameCaptured(rgb24={rgb24}, width={width}, height={height}, " +
                $"capturedAt={capturedAt}, release={release})");
        }

        try
        {
            EnsureBossEncodeTexture(width, height);
            _bossEncodeTexture.LoadRawTextureData(rgb24);
            _bossEncodeTexture.Apply(false, false);

            byte[] jpg = _bossEncodeTexture.EncodeToJPG(85);
            if (jpg == null || jpg.Length == 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.OnBossFrameCaptured:171", Number2,
                        $"ClientCaptureService.OnBossFrameCaptured: returns (line 171) - inputs (rgb24={rgb24}, " +
                        $"width={width}, height={height}, capturedAt={capturedAt}, release={release})");
                }

                return;
            }

            lock (_bossSync)
            {
                _bossFrames.Add(new FrameEntry
                {
                    Data = jpg,
                    Time = capturedAt
                });

                if (!_bossRecording)
                {
                    float cutoff = capturedAt - (Mathf.Clamp(BossConfig.VideoPreDuration.Value, 2, 4) + 0.1f);
                    for (int i = _bossFrames.Count - 1; i >= 0; i--)
                    {
                        if (_bossFrames[i].Time < cutoff)
                        {
                            _bossFrames.RemoveAt(i);
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.BossVideo.191: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Boss frame capture failed.", ex);
        }
        finally
        {
            release();
        }
    }

    private void EnsureBossEncodeTexture(int width, int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EnsureBossEncodeTexture", Number2,
                $"ClientCaptureService.EnsureBossEncodeTexture(width={width}, height={height})");
        }

        if (_bossEncodeTexture != null && _bossEncodeWidth == width && _bossEncodeHeight == height)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.EnsureBossEncodeTexture:206", Number2,
                    $"ClientCaptureService.EnsureBossEncodeTexture: returns (line 206) - inputs (width={width}, " +
                    $"height={height})");
            }

            return;
        }

        if (_bossEncodeTexture != null)
        {
            Object.Destroy(_bossEncodeTexture);
        }

        _bossEncodeTexture = new Texture2D(width, height, TextureFormat.RGB24, false);
        _bossEncodeWidth = width;
        _bossEncodeHeight = height;
    }
}
