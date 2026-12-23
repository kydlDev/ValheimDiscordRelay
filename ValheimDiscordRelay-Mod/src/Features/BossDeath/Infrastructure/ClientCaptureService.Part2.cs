// ClientCaptureService.Part2.cs - more members of ClientCaptureService (class split: no class over 500 lines)

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.Clips.Domain;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    /// <summary>
    ///     Starts the post-death part of the boss video. Called once, on the client that owned the boss when it died.
    /// </summary>
    /// <param name="bossName">Boss display name, for logging.</param>
    /// <param name="avatar">Webhook avatar to use for the upload, or null.</param>
    /// <param name="announceKey">Boss identity; the death announcement is held until this video is ready.</param>
    /// <param name="remoteOwner">
    ///     0 when this client owns the boss. Otherwise the peer id of the boss owner that asked this client, as the
    ///     last attacker, to record the video; "ready" is then reported back to that owner instead of released locally.
    /// </param>
    /// <returns>True if a video will be made (the caller may then hold the announcement for it).</returns>
    internal bool BeginBossVideo(string bossName, string avatar, string announceKey, long remoteOwner = 0)
    {
        bool started = CanStartBossVideo(bossName, remoteOwner);

        if (started)
        {
            MarkBossRecording(bossName, avatar, announceKey, remoteOwner);
            _host.StartCoroutine(FinishBossRecording(bossName));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.BeginBossVideo", LogSeconds,
                $"ClientCaptureService.BeginBossVideo: returns {started} (line 31) - inputs (bossName={bossName}, " +
                $"avatar={avatar}, announceKey={announceKey}, remoteOwner={remoteOwner})");
        }

        return started;
    }

    /// <summary>Every reason a boss video cannot be made; the first one that applies wins.</summary>
    private bool CanStartBossVideo(string bossName, long remoteOwner)
    {
        bool dedicated = ZNet.instance != null && ZNet.instance.IsDedicated();
        bool wanted = !dedicated && VideoWanted();
        bool ok = wanted && HasBossWebhook(remoteOwner) &&
                  (remoteOwner == 0 || CanRecordAsLastAttacker(bossName));
        if (ok && (_bossRecording || _bossProcessing))
        {
            DebugLog("Boss video already in progress; skipping video for '" + bossName + "'.");
            ok = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CanStartBossVideo", LogSeconds,
                $"ClientCaptureService.CanStartBossVideo: returns {ok} - inputs (bossName={bossName}, " +
                $"remoteOwner={remoteOwner}, wanted={wanted})");
        }

        return ok;
    }

    private static bool VideoWanted()
    {
        bool wanted = BossConfig.ClientOn && BossConfig.On && BossConfig.VideoEnabled.Value;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.VideoWanted", LogSeconds, $"ClientCaptureService.VideoWanted: {wanted}");
        }

        return wanted;
    }

    private bool HasBossWebhook(long remoteOwner)
    {
        bool set = !string.IsNullOrWhiteSpace(BossConfig.WebhookUrl.Value);
        if (!set)
        {
            WarnBossWebhookEmpty(remoteOwner);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.HasBossWebhook", LogSeconds,
                $"ClientCaptureService.HasBossWebhook(remoteOwner={remoteOwner}): returns {set}");
        }

        return set;
    }

    private void WarnBossWebhookEmpty(long remoteOwner)
    {
        if (remoteOwner == 0 && !_warnedBossWebhookEmpty)
        {
            _warnedBossWebhookEmpty = true;
            RelayDiagnostics.Warning(
                "A boss died in your game, but [Boss Death] Server - Webhook URL is empty on this client; no boss " +
                "video will be uploaded.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.WarnBossWebhookEmpty", LogSeconds,
                $"ClientCaptureService.WarnBossWebhookEmpty: remoteOwner={remoteOwner}, " +
                $"warned={_warnedBossWebhookEmpty}");
        }
    }

    /// <summary>
    ///     Recorded on request as the last attacker: only possible from the death recorder's frames, because this
    ///     client is not the boss owner and so never ran the boss recorder that needs "engaged" hits.
    /// </summary>
    private bool CanRecordAsLastAttacker(string bossName)
    {
        bool haveFrames;
        lock (_sync)
        {
            haveFrames = _frames.Count > 0;
        }

        bool can = UsesSharedDeathFrames() && haveFrames;
        if (!can)
        {
            DebugLog("Declined the last-attacker boss video for '" + bossName +
                     "': [Player Deaths] Client - Video Enabled is off or no frames are buffered.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CanRecordAsLastAttacker", LogSeconds,
                $"ClientCaptureService.CanRecordAsLastAttacker: returns {can} (line 112) - inputs " +
                $"(bossName={bossName}, haveFrames={haveFrames})");
        }

        return can;
    }

    private void MarkBossRecording(string bossName, string avatar, string announceKey, long remoteOwner)
    {
        lock (_bossSync)
        {
            _bossUsesSharedFrames = UsesSharedDeathFrames();
            _bossRecording = true;
            _bossDeathTime = Time.unscaledTime;
            _bossVideoAvatarUrl = avatar;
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.MarkBossRecording", LogSeconds,
                $"ClientCaptureService.MarkBossRecording: bossName={bossName}, shared={_bossUsesSharedFrames}, " +
                $"remoteOwner={remoteOwner}");
        }
    }

    private IEnumerator FinishBossRecording(string bossName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishBossRecording", LogSeconds,
                $"ClientCaptureService.FinishBossRecording(bossName={bossName})");
        }

        float postEnd = _bossDeathTime + Mathf.Clamp(BossConfig.VideoPostDuration.Value, 2, 4);

        while (Time.unscaledTime < postEnd)
        {
            yield return null;
        }

        string avatar;
        string announceKey;
        long remoteOwner;

        lock (_bossSync)
        {
            avatar = _bossVideoAvatarUrl;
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
                AbandonBossRecording();
                yield break;
            }
        }

        _bossRecording = false;
        _bossProcessing = true;
        EncodeBossFrames(bossName, avatar, announceKey, remoteOwner, postEnd);
    }

    private void AbandonBossRecording()
    {
        _bossRecording = false;

        lock (_bossSync)
        {
            _bossFrames.Clear();
        }

        DebugLog("Boss video skipped: the last attacker's game is recording it.");

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.AbandonBossRecording", LogSeconds,
                $"ClientCaptureService.AbandonBossRecording: bossRecording={_bossRecording}");
        }
    }

    /// <summary>Picks the frames of the clip and hands them to a worker thread for staging and upload.</summary>
    private void EncodeBossFrames(string bossName, string avatar, string announceKey, long remoteOwner, float postEnd)
    {
        bool shared = _bossUsesSharedFrames;
        float start = _bossDeathTime - Mathf.Clamp(BossConfig.VideoPreDuration.Value, 2, 4);
        List<FrameEntry> selected = shared ? SelectSharedBossFrames(start, postEnd) : TakeOwnBossFrames(start, postEnd);

        DebugLog("Boss capture complete. Selected " + selected.Count + " frames" +
                 (shared ? " (shared with the death video)." : "."));

        // Everything the worker thread needs is read here, on the main thread.
        var job = new BossVideoJob
        {
            BossName = bossName,
            Webhook = BossConfig.WebhookUrl.Value.Trim(),
            Username = ClientTextUtils.SanitizeUsername(BossConfig.WebhookUsername.Value),
            Avatar = avatar,
            AnnounceKey = announceKey,
            RemoteOwner = remoteOwner
        };

        // The configured rate is only the target of the capture: how long each frame is shown comes from the moments
        // the frames were captured (see FrameTiming), so the clip plays at the speed of the footage.
        int fps = shared
            ? Mathf.Clamp(ClientConfig.DeathVideoFps.Value, 20, 30)
            : Mathf.Clamp(BossConfig.VideoFps.Value, 20, 30);
        int[] durations = PlanFrameDurations("Boss", selected, fps, postEnd - start);

        QueueBossJob(selected, durations, job);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeBossFrames", LogSeconds,
                $"ClientCaptureService.EncodeBossFrames: bossName={bossName}, frames={selected.Count}, fps={fps}");
        }
    }

    /// <summary>
    ///     Copy (do not remove) the window from the death recorder's buffer. A FrameEntry's JPEG bytes are never
    ///     modified after capture, so the boss clip just references the same arrays: the "duplicate" costs no extra
    ///     memory. Leaving the originals in place also keeps a player death in the same moment intact; the normal
    ///     rolling prune drops them afterwards.
    /// </summary>
    private List<FrameEntry> SelectSharedBossFrames(float start, float postEnd)
    {
        var selected = new List<FrameEntry>();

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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SelectSharedBossFrames", LogSeconds,
                $"ClientCaptureService.SelectSharedBossFrames: returns {selected.Count} frames (line 292)");
        }

        return selected;
    }

    /// <summary>Takes (removes) the window from the boss recorder's own buffer and empties the buffer.</summary>
    private List<FrameEntry> TakeOwnBossFrames(float start, float postEnd)
    {
        var selected = new List<FrameEntry>();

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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.TakeOwnBossFrames", LogSeconds,
                $"ClientCaptureService.TakeOwnBossFrames: returns {selected.Count} frames (line 318)");
        }

        return selected;
    }

    private void QueueBossJob(List<FrameEntry> selected, int[] durations, BossVideoJob job)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            // An exception that escapes a pool thread ends the whole game process: catch everything here.
            try
            {
                List<StagedFrame> staged = StageDeathFrames(selected, durations, "boss-");
                DebugLog("Boss frame staging complete. Staged " + staged.Count + " of " + selected.Count + " frames.");
                job.Frames = staged;
                ProcessBossVideo(job);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ClientCaptureService.BossVideo.417: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Boss video processing failed.", ex);
                ReleaseBossAnnouncement(job.AnnounceKey, job.RemoteOwner);
                _bossProcessing = false;
            }
        });

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.QueueBossJob", LogSeconds,
                $"ClientCaptureService.QueueBossJob: frames={selected.Count}, bossName={job.BossName}");
        }
    }

    private void DisposeBossVideo()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DisposeBossVideo", LogSeconds,
                $"ClientCaptureService.DisposeBossVideo: _bossRecording={_bossRecording}, " +
                $"_bossProcessing={_bossProcessing}");
        }

        _bossRecording = false;
        _bossProcessing = false;

        lock (_bossSync)
        {
            _bossFrames.Clear();
        }

        ReleasePipeline(ref _bossPipeline);

        if (_bossEncodeTexture != null)
        {
            Object.Destroy(_bossEncodeTexture);
            _bossEncodeTexture = null;
        }
    }

    /// <summary>Disposes the pipeline held by the field and clears the field.</summary>
    private static void ReleasePipeline<T>(ref T pipeline) where T : class, IDisposable
    {
        T held = pipeline;
        pipeline = null;
        held?.Dispose();

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ReleasePipeline", LogSeconds,
                $"ClientCaptureService.ReleasePipeline: released={held != null}");
        }
    }
}
