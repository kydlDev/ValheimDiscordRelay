// ClientCaptureService.Part2.cs - more members of ClientCaptureService (class split: no class over 500 lines)

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Clips.Domain;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3994",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S2952",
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
    /// <summary>
    ///     Starts the post-death part of the boss video. Called once, on the client that owned the boss when it died.
    /// </summary>
    /// <param name="bossName">Boss display name, for logging.</param>
    /// <param name="avatarUrl">Webhook avatar to use for the upload, or null.</param>
    /// <param name="announceKey">Boss identity; the death announcement is held until this video is ready.</param>
    /// <param name="remoteOwner">
    ///     0 when this client owns the boss. Otherwise the peer id of the boss owner that asked this client, as the
    ///     last attacker, to record the video; "ready" is then reported back to that owner instead of released locally.
    /// </param>
    /// <returns>True if a video will be made (the caller may then hold the announcement for it).</returns>
    internal bool BeginBossVideo(string bossName, string avatarUrl, string announceKey, long remoteOwner = 0)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.BeginBossVideo", Number2,
                $"ClientCaptureService.BeginBossVideo(bossName={bossName}, avatarUrl={avatarUrl}, " +
                $"announceKey={announceKey}, remoteOwner={remoteOwner})");
        }

        if (!BossConfig.ClientOn || !BossConfig.On || !BossConfig.VideoEnabled.Value)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.BeginBossVideo:231", Number2,
                    $"ClientCaptureService.BeginBossVideo: returns false (line 231) - inputs (bossName={bossName}, " +
                    $"avatarUrl={avatarUrl}, announceKey={announceKey}, remoteOwner={remoteOwner})");
            }

            return false;
        }

        if (ZNet.instance != null && ZNet.instance.IsDedicated())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.BeginBossVideo:234", Number2,
                    $"ClientCaptureService.BeginBossVideo: returns false (line 234) - inputs (bossName={bossName}, " +
                    $"avatarUrl={avatarUrl}, announceKey={announceKey}, remoteOwner={remoteOwner})");
            }

            return false;
        }

        if (string.IsNullOrWhiteSpace(BossConfig.WebhookUrl.Value))
        {
            if (remoteOwner == 0 && !_warnedBossWebhookEmpty)
            {
                _warnedBossWebhookEmpty = true;
                RelayDiagnostics.Warning(
                    "A boss died in your game, but [Boss Death] Server - Webhook URL is empty on this client; no " +
                    "boss video will be uploaded.");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.BeginBossVideo:244", Number2,
                        $"ClientCaptureService.BeginBossVideo: returns false (line 244) - inputs " +
                        $"(bossName={bossName}, avatarUrl={avatarUrl}, announceKey={announceKey}, " +
                        $"remoteOwner={remoteOwner})");
                }

                return false;
            }
        }

        if (remoteOwner != 0)
        {
            // Recorded on request as the last attacker: only possible from the death recorder's frames, because this
            // client is not the boss owner and so never ran the boss recorder that needs "engaged" hits.
            bool haveFrames;
            lock (_sync)
            {
                haveFrames = _frames.Count > 0;
            }

            if (!UsesSharedDeathFrames() || !haveFrames)
            {
                DebugLog("Declined the last-attacker boss video for '" + bossName +
                         "': [Player Deaths] Client - Video Enabled is off or no frames are buffered.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.BeginBossVideo:261", Number2,
                            $"ClientCaptureService.BeginBossVideo: returns false (line 261) - inputs " +
                            $"(bossName={bossName}, avatarUrl={avatarUrl}, announceKey={announceKey}, " +
                            $"remoteOwner={remoteOwner})");
                    }

                    return false;
                }
            }
        }

        if (_bossRecording || _bossProcessing)
        {
            DebugLog("Boss video already in progress; skipping video for '" + bossName + "'.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.BeginBossVideo:268", Number2,
                        $"ClientCaptureService.BeginBossVideo: returns false (line 268) - inputs " +
                        $"(bossName={bossName}, avatarUrl={avatarUrl}, announceKey={announceKey}, " +
                        $"remoteOwner={remoteOwner})");
                }

                return false;
            }
        }

        lock (_bossSync)
        {
            _bossUsesSharedFrames = UsesSharedDeathFrames();
            _bossRecording = true;
            _bossDeathTime = Time.unscaledTime;
            _bossVideoAvatarUrl = avatarUrl;
            _bossAnnounceKey = announceKey;
            _bossRemoteOwner = remoteOwner;
        }

        if (_bossUsesSharedFrames)
        {
            DebugLog("Boss death video started for '" + bossName +
                     "' from the shared death-video frames. Settings: FPS=" +
                     ClientConfig.DeathVideoFps.Value + ", Resolution=" + ClientConfig.DeathVideoResolution.Value +
                     " (Death Video), Pre=" + BossConfig.VideoPreDuration.Value +
                     ", Post=" + BossConfig.VideoPostDuration.Value);
        }
        else
        {
            DebugLog("Boss death video started for '" + bossName + "'. Settings: FPS=" + BossConfig.VideoFps.Value +
                     ", Resolution=" + BossConfig.VideoResolution.Value +
                     ", Pre=" + BossConfig.VideoPreDuration.Value +
                     ", Post=" + BossConfig.VideoPostDuration.Value);
        }

        _host.StartCoroutine(FinishBossRecording(bossName));
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.BeginBossVideo:297", Number2,
                    $"ClientCaptureService.BeginBossVideo: returns true (line 297) - inputs (bossName={bossName}, " +
                    $"avatarUrl={avatarUrl}, announceKey={announceKey}, remoteOwner={remoteOwner})");
            }

            return true;
        }
    }

    private IEnumerator FinishBossRecording(string bossName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishBossRecording", Number2,
                $"ClientCaptureService.FinishBossRecording(bossName={bossName})");
        }

        float postEnd = _bossDeathTime + Mathf.Clamp(BossConfig.VideoPostDuration.Value, 2, 4);

        while (Time.unscaledTime < postEnd)
        {
            yield return null;
        }

        string avatarUrl;
        string announceKey;
        long remoteOwner;

        lock (_bossSync)
        {
            avatarUrl = _bossVideoAvatarUrl;
            announceKey = _bossAnnounceKey;
            remoteOwner = _bossRemoteOwner;
        }

        // Video Source = Last Attacker: this client owns the boss and asked the last attacker's game to record the
        // video. Give the answer a moment to arrive, then either leave the job to that game or use this clip.
        // (Recording stays "on" meanwhile so the frames this clip needs are not pruned.)
        if (remoteOwner == 0 && !string.IsNullOrEmpty(announceKey))
        {
            float graceEnd = postEnd + RemoteReplyGraceSeconds;
            while (BossKillTracker.IsRemoteReplyPending(announceKey) && Time.unscaledTime < graceEnd)
            {
                yield return null;
            }

            if (BossKillTracker.IsVideoTakenOver(announceKey))
            {
                _bossRecording = false;

                lock (_bossSync)
                {
                    _bossFrames.Clear();
                }

                DebugLog("Boss video skipped: the last attacker's game is recording it.");
                yield break;
            }
        }

        _bossRecording = false;
        _bossProcessing = true;

        var selected = new List<FrameEntry>();
        bool shared = _bossUsesSharedFrames;
        float start = _bossDeathTime - Mathf.Clamp(BossConfig.VideoPreDuration.Value, 2, 4);

        if (shared)
        {
            // Copy (do not remove) the window from the death recorder's buffer. A FrameEntry's JPEG bytes are never
            // modified after capture, so the boss clip just references the same arrays: the "duplicate" costs no
            // extra memory. Leaving the originals in place also keeps a player death in the same moment intact;
            // the normal rolling prune drops them afterwards.
            lock (_sync)
            {
                for (int i = 0; i < _frames.Count; i++)
                {
                    FrameEntry frame = _frames[i];
                    if (frame.Time >= start && frame.Time <= postEnd)
                    {
                        selected.Add(frame);
                    }
                }
            }

            selected.Sort((a, b) => a.Time.CompareTo(b.Time));
        }
        else
        {
            lock (_bossSync)
            {
                for (int i = _bossFrames.Count - 1; i >= 0; i--)
                {
                    if (_bossFrames[i].Time >= start && _bossFrames[i].Time <= postEnd)
                    {
                        selected.Add(_bossFrames[i]);
                        _bossFrames.RemoveAt(i);
                    }
                }

                selected.Reverse();
                _bossFrames.Clear();
            }
        }

        DebugLog("Boss capture complete. Selected " + selected.Count + " frames" +
                 (shared ? " (shared with the death video)." : "."));

        // Everything the worker thread needs is read here, on the main thread.
        string webhookUrl = BossConfig.WebhookUrl.Value.Trim();
        string username = ClientTextUtils.SanitizeUsername(BossConfig.WebhookUsername.Value);

        // The configured rate is only the target of the capture: how long each frame is shown comes from the moments
        // the frames were captured (see FrameTiming), so the clip plays at the speed of the footage.
        int fps = shared
            ? Mathf.Clamp(ClientConfig.DeathVideoFps.Value, 20, 30)
            : Mathf.Clamp(BossConfig.VideoFps.Value, 20, 30);
        int[] durations = PlanFrameDurations("Boss", selected, fps, postEnd - start);

        ThreadPool.QueueUserWorkItem(delegate
        {
            // An exception that escapes a pool thread ends the whole game process: catch everything here.
            try
            {
                List<StagedFrame> staged = StageDeathFrames(selected, durations, "boss-");
                DebugLog("Boss frame staging complete. Staged " + staged.Count + " of " + selected.Count + " frames.");
                ProcessBossVideo(new BossVideoJob
                {
                    BossName = bossName,
                    WebhookUrl = webhookUrl,
                    Username = username,
                    AvatarUrl = avatarUrl,
                    Frames = staged,
                    AnnounceKey = announceKey,
                    RemoteOwner = remoteOwner
                });
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ClientCaptureService.BossVideo.417: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Boss video processing failed.", ex);
                ReleaseBossAnnouncement(announceKey, remoteOwner);
                _bossProcessing = false;
            }
        });
    }

    private void DisposeBossVideo()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DisposeBossVideo", Number2,
                $"ClientCaptureService.DisposeBossVideo: _bossRecording={_bossRecording}, " +
                $"_bossProcessing={_bossProcessing}");
        }

        _bossRecording = false;
        _bossProcessing = false;

        lock (_bossSync)
        {
            _bossFrames.Clear();
        }

        if (_bossPipeline != null)
        {
            _bossPipeline.Dispose();
            _bossPipeline = null;
        }

        if (_bossEncodeTexture != null)
        {
            Object.Destroy(_bossEncodeTexture);
            _bossEncodeTexture = null;
        }
    }
}
