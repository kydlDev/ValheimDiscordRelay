using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

internal static partial class BossKillTracker
{
    /// <summary>
    ///     A last attacker whose hit is older than this before the kill is not trusted to be facing the boss.
    /// </summary>
    private const float MaxLastAttackerAgeSeconds = 20f;

    private const int MaxTrackedAttackers = 32;

    /// <summary>
    ///     How long to wait for the last attacker's answer when this client has no clip of its own to fall back on.
    /// </summary>
    private const float RemoteReplyTimeoutSeconds = 6f;

    private const float RemoteEntryLifetimeSeconds = 180f;

    /// <summary>Last player hit seen per boss, only tracked while Video Source is Last Attacker.</summary>
    private static readonly Dictionary<string, LastAttackerInfo> LastAttackers = new(StringComparer.Ordinal);

    private static readonly Dictionary<string, RemoteRequest> Remote = new(StringComparer.Ordinal);

    /// <summary>
    ///     (boss owner, key) pairs the video worker thread wants to answer; drained on the main thread in Tick.
    /// </summary>
    private static readonly ConcurrentQueue<KeyValuePair<long, string>> ReadyToSend = new();

    /// <summary>Attacker side: boss owners that cancelled their request because they used their own video.</summary>
    private static readonly HashSet<string> RemoteCancelled = new(StringComparer.Ordinal);
    // ---------------------------------------------------------------- Video Source = Last Attacker

    /// <summary>
    ///     Owner side, main thread: true while the last attacker has been asked but has not answered yet.
    /// </summary>
    internal static bool IsRemoteReplyPending(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.IsRemoteReplyPending", 2d,
                $"BossKillTracker.IsRemoteReplyPending(key={key})");
        }

        RemoteRequest request;
        {
            bool getValue = Remote.TryGetValue(key, out request) && request.State == RemoteState.Pending;
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsRemoteReplyPending:23", 2d,
                    $"BossKillTracker.IsRemoteReplyPending: returns {getValue} (line 23)");
            }

            return getValue;
        }
    }

    /// <summary>
    ///     Owner side, main thread: called when this client's own clip is ready. True if the last attacker's game has
    ///     taken the video over, so this client must not upload its own. If the attacker has not answered by now it is
    ///     told to stand down and this client's clip is used (so there is never a second video).
    /// </summary>
    internal static bool IsVideoTakenOver(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.IsVideoTakenOver", 2d, $"BossKillTracker.IsVideoTakenOver(key={key})");
        }

        RemoteRequest request;
        if (!Remote.TryGetValue(key, out request))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:36", 2d,
                    $"BossKillTracker.IsVideoTakenOver: returns false (line 36) - inputs (key={key})");
            }

            return false;
        }

        if (request.State == RemoteState.Accepted)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:39", 2d,
                    $"BossKillTracker.IsVideoTakenOver: returns true (line 39) - inputs (key={key})");
            }

            return true;
        }

        if (request.State == RemoteState.Pending)
        {
            request.State = RemoteState.Declined;
            BossVideoRpc.SendCancel(request.Target, key);
            RelayDiagnostics.Info("The last attacker did not answer in time; using the boss owner's video.");
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:48", 2d,
                    $"BossKillTracker.IsVideoTakenOver: returns false (line 48) - inputs (key={key})");
            }

            return false;
        }
    }

    /// <summary>
    ///     Owner side: an answer from the player we asked to record the video.
    /// </summary>
    internal static void OnRemoteReply(long sender, string key, int status)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"BossKillTracker.OnRemoteReply(sender={sender}, key={key}, status={status})");
        }

        RemoteRequest request;
        if (!Remote.TryGetValue(key, out request) || request.Target != sender)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"BossKillTracker.OnRemoteReply: returns (line 59) - inputs (sender={sender}, key={key}, " +
                    $"status={status})");
            }

            return;
        }

        if (status == BossVideoRpc.StatusAccepted)
        {
            if (request.State == RemoteState.Pending)
            {
                request.State = RemoteState.Accepted;
                RelayDiagnostics.Info("'" + request.TargetName + "' (last attacker) is recording the boss video.");
            }
        }
        else if (status == BossVideoRpc.StatusDeclined)
        {
            if (request.State == RemoteState.Pending)
            {
                request.State = RemoteState.Declined;
                RelayDiagnostics.Info("'" + request.TargetName +
                                      "' (last attacker) cannot record the boss video; using the boss owner's video.");

                // With no clip of our own to wait for, there is nothing left to hold the announcement for.
                if (!request.OwnVideo)
                {
                    SendDeferredDeath(key);
                }
            }
        }
        else if (status == BossVideoRpc.StatusReady)
        {
            if (request.State != RemoteState.Declined)
            {
                request.State = RemoteState.Accepted;
                SendDeferredDeath(key);
            }
        }
    }

    /// <summary>
    ///     Attacker side: the boss owner took its own video after all, so this game must not upload one.
    /// </summary>
    internal static void MarkRemoteCancelled(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"BossKillTracker.MarkRemoteCancelled(key={key})");
        }

        lock (RemoteCancelled)
        {
            if (RemoteCancelled.Count >= 16)
            {
                RemoteCancelled.Clear();
            }

            RemoteCancelled.Add(key);
        }
    }

    internal static bool IsRemoteCancelled(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.IsRemoteCancelled", 2d, $"BossKillTracker.IsRemoteCancelled(key={key})");
        }

        lock (RemoteCancelled)
        {
            {
                bool contains = RemoteCancelled.Contains(key);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsRemoteCancelled:111", 2d,
                        $"BossKillTracker.IsRemoteCancelled: returns {contains} (line 111)");
                }

                return contains;
            }
        }
    }

    internal static void ClearRemoteCancelled(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.ClearRemoteCancelled", 2d,
                $"BossKillTracker.ClearRemoteCancelled(key={key})");
        }

        lock (RemoteCancelled)
        {
            RemoteCancelled.Remove(key);
        }
    }

    private static void NoteLastAttacker(string key, string name, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.NoteLastAttacker", 2d,
                $"BossKillTracker.NoteLastAttacker(key={key}, name={name}, hit={hit})");
        }

        if (!BossConfig.UseLastAttackerVideo || hit == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.NoteLastAttacker:128", 2d,
                    $"BossKillTracker.NoteLastAttacker: returns (line 128) - inputs (key={key}, name={name}, " +
                    $"hit={hit})");
            }

            return;
        }

        long uid;
        try
        {
            uid = hit.m_attacker.UserID;
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"BossKillTracker.RemoteVideo.132: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.NoteLastAttacker:132", 2d,
                        $"BossKillTracker.NoteLastAttacker: returns (line 132) - inputs (key={key}, name={name}, " +
                        $"hit={hit})");
                }

                return;
            }
        }

        if (uid == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.NoteLastAttacker:135", 2d,
                    $"BossKillTracker.NoteLastAttacker: returns (line 135) - inputs (key={key}, name={name}, " +
                    $"hit={hit})");
            }

            return;
        }

        float now = Time.unscaledTime;

        if (LastAttackers.Count >= MaxTrackedAttackers)
        {
            var stale = new List<string>();
            foreach (KeyValuePair<string, LastAttackerInfo> pair in LastAttackers)
            {
                if (now - pair.Value.Time > 600f)
                {
                    stale.Add(pair.Key);
                }
            }

            foreach (string staleKey in stale)
            {
                LastAttackers.Remove(staleKey);
            }

            if (LastAttackers.Count >= MaxTrackedAttackers)
            {
                LastAttackers.Clear();
            }
        }

        LastAttackers[key] = new LastAttackerInfo { Name = name, Uid = uid, Time = now };
    }

    private static bool IsLocalPlayerUid(long uid)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.IsLocalPlayerUid", 2d, $"BossKillTracker.IsLocalPlayerUid(uid={uid})");
        }

        try
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:165", 2d,
                        $"BossKillTracker.IsLocalPlayerUid: returns false (line 165) - inputs (uid={uid})");
                }

                return false;
            }

            ZNetView view = local.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:169", 2d,
                        $"BossKillTracker.IsLocalPlayerUid: returns false (line 169) - inputs (uid={uid})");
                }

                return false;
            }

            ZDO zdo = view.GetZDO();
            {
                bool isLocalPlayerUid = zdo != null && zdo.m_uid.UserID == uid;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:172", 2d,
                        $"BossKillTracker.IsLocalPlayerUid: returns {isLocalPlayerUid} (line 172)");
                }

                return isLocalPlayerUid;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"BossKillTracker.RemoteVideo.174: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:176", 2d,
                        $"BossKillTracker.IsLocalPlayerUid: returns false (line 176) - inputs (uid={uid})");
                }

                return false;
            }
        }
    }

    /// <summary>
    ///     With Video Source = Last Attacker, asks the player who landed the last hit to record the video. Returns true
    ///     if a request went out (the announcement is then held until it is settled).
    /// </summary>
    private static bool TryRequestRemoteVideo(string key, string prefab, string hoverName, bool ownVideo)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.TryRequestRemoteVideo", 2d,
                $"BossKillTracker.TryRequestRemoteVideo(key={key}, prefab={prefab}, hoverName={hoverName}, " +
                $"ownVideo={ownVideo})");
        }

        if (!BossConfig.UseLastAttackerVideo)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:188", 2d,
                    $"BossKillTracker.TryRequestRemoteVideo: returns false (line 188) - inputs (key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
            }

            return false;
        }

        LastAttackerInfo attacker;
        if (!LastAttackers.TryGetValue(key, out attacker))
        {
            RelayDiagnostics.Info(
                "Video Source is Last Attacker, but no player hit was recorded here; using the boss owner's video.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.TryRequestRemoteVideo:194", 2d,
                        $"BossKillTracker.TryRequestRemoteVideo: returns false (line 194) - inputs (key={key}, " +
                        $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
                }

                return false;
            }
        }

        LastAttackers.Remove(key);

        if (Time.unscaledTime - attacker.Time > MaxLastAttackerAgeSeconds)
        {
            RelayDiagnostics.Info("The last player hit was more than " + (int)MaxLastAttackerAgeSeconds +
                                  " s before the kill; using the boss owner's video.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.TryRequestRemoteVideo:203", 2d,
                        $"BossKillTracker.TryRequestRemoteVideo: returns false (line 203) - inputs (key={key}, " +
                        $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
                }

                return false;
            }
        }

        if (IsLocalPlayerUid(attacker.Uid))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:207", 2d,
                    $"BossKillTracker.TryRequestRemoteVideo: returns false (line 207) - inputs (key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
            }

            return false;
        } // this client landed the last hit: its own video already is the last attacker's video

        if (!BossVideoRpc.SendRequest(attacker.Uid, key, prefab, hoverName))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:210", 2d,
                    $"BossKillTracker.TryRequestRemoteVideo: returns false (line 210) - inputs (key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
            }

            return false;
        }

        float now = Time.unscaledTime;
        Remote[key] = new RemoteRequest
        {
            Target = attacker.Uid,
            TargetName = attacker.Name,
            State = RemoteState.Pending,
            OwnVideo = ownVideo,
            ReplyDeadline = now + RemoteReplyTimeoutSeconds,
            ExpiresAt = now + RemoteEntryLifetimeSeconds
        };

        RelayDiagnostics.Info("Asked '" + attacker.Name + "' (last attacker) to record the boss video.");
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:224", 2d,
                    $"BossKillTracker.TryRequestRemoteVideo: returns true (line 224) - inputs (key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
            }

            return true;
        }
    }

    private static void ProcessRemoteRequests()
    {
        KeyValuePair<long, string> ready;
        while (ReadyToSend.TryDequeue(out ready))
        {
            BossVideoRpc.SendReply(ready.Key, ready.Value, BossVideoRpc.StatusReady);
        }

        if (Remote.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.ProcessRemoteRequests:235", 2d,
                    $"BossKillTracker.ProcessRemoteRequests: returns (line 235) - when Remote.Count == 0: " +
                    $"Remote.Count={Remote.Count}");
            }

            return;
        }

        float now = Time.unscaledTime;
        List<string> noAnswer = null;
        List<string> expired = null;

        foreach (KeyValuePair<string, RemoteRequest> pair in Remote)
        {
            if (now >= pair.Value.ExpiresAt)
            {
                if (expired == null)
                {
                    expired = new List<string>();
                }

                expired.Add(pair.Key);
            }
            else if (pair.Value.State == RemoteState.Pending && !pair.Value.OwnVideo && now >= pair.Value.ReplyDeadline)
            {
                if (noAnswer == null)
                {
                    noAnswer = new List<string>();
                }

                noAnswer.Add(pair.Key);
            }
        }

        if (noAnswer != null)
        {
            foreach (string key in noAnswer)
            {
                RemoteRequest request = Remote[key];
                request.State = RemoteState.Declined;
                BossVideoRpc.SendCancel(request.Target, key);

                RelayDiagnostics.Warning(
                    "The last attacker did not answer the boss video request; sending the boss announcement without " +
                    "a video.");
                SendDeferredDeath(key);
            }
        }

        if (expired != null)
        {
            foreach (string key in expired)
            {
                Remote.Remove(key);
            }
        }
    }

    /// <summary>
    ///     Sends every held-back death report immediately (used when the game session is being torn down).
    /// </summary>
    internal static void FlushDeferredDeaths()
    {
        if (Deferred.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.FlushDeferredDeaths:284", 2d,
                    $"BossKillTracker.FlushDeferredDeaths: returns (line 284) - when Deferred.Count == 0: " +
                    $"Deferred.Count={Deferred.Count}");
            }

            return;
        }

        foreach (string key in new List<string>(Deferred.Keys))
        {
            SendDeferredDeath(key);
        }
    }

    private static void ProcessDeferredDeaths()
    {
        string releasedKey;
        while (Released.TryDequeue(out releasedKey))
        {
            SendDeferredDeath(releasedKey);
        }

        if (Deferred.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.ProcessDeferredDeaths:298", 2d,
                    $"BossKillTracker.ProcessDeferredDeaths: returns (line 298) - when Deferred.Count == 0: " +
                    $"Deferred.Count={Deferred.Count}");
            }

            return;
        }

        float now = Time.unscaledTime;
        List<string> overdue = null;

        foreach (KeyValuePair<string, DeferredDeath> pair in Deferred)
        {
            if (now >= pair.Value.Deadline)
            {
                if (overdue == null)
                {
                    overdue = new List<string>();
                }

                overdue.Add(pair.Key);
            }
        }

        if (overdue == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.ProcessDeferredDeaths:314", 2d,
                    $"BossKillTracker.ProcessDeferredDeaths: returns (line 314) - when overdue == null: " +
                    $"overdue={overdue}");
            }

            return;
        }

        foreach (string key in overdue)
        {
            RelayDiagnostics.Warning(
                "The boss video was not ready in time; sending the boss announcement without waiting for it.");
            SendDeferredDeath(key);
        }
    }

    private static void SendDeferredDeath(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.SendDeferredDeath", 2d, $"BossKillTracker.SendDeferredDeath(key={key})");
        }

        DeferredDeath death;
        if (!Deferred.TryGetValue(key, out death))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.SendDeferredDeath:328", 2d,
                    $"BossKillTracker.SendDeferredDeath: returns (line 328) - inputs (key={key})");
            }

            return;
        }

        Deferred.Remove(key);
        AnnounceDeath(key, death.User, death.Id, death.Prefab, death.HoverName);
    }

    /// <summary>
    ///     Hands the boss death to the server so it posts the announcement: directly when this process is the server,
    ///     otherwise as RPCs (the damage still pending for this boss first, then the death, on the same connection).
    /// </summary>
    private static void AnnounceDeath(string key, long user, long id, string prefab, string hoverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.AnnounceDeath", 2d,
                $"BossKillTracker.AnnounceDeath(key={key}, user={user}, id={id}, prefab={prefab}, " +
                $"hoverName={hoverName})");
        }

        if (BossIdentity.IsServerProcess())
        {
            BossAnnouncer.HandleDeath(key, prefab, hoverName);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.AnnounceDeath:344", 2d,
                        $"BossKillTracker.AnnounceDeath: returns (line 344) - inputs (key={key}, user={user}, " +
                        $"id={id}, prefab={prefab}, hoverName={hoverName})");
                }

                return;
            }
        }

        PendingBoss pending;
        if (Pending.TryGetValue(key, out pending))
        {
            Pending.Remove(key);
            SendDamage(pending);
        }

        SendDeath(user, id, prefab, hoverName);
    }

    private sealed class LastAttackerInfo
    {
        public string Name;
        public float Time;
        public long Uid;
    }

    private enum RemoteState
    {
        Pending,
        Accepted,
        Declined
    }

    /// <summary>A request to the last attacker's game to record the boss video.</summary>
    private sealed class RemoteRequest
    {
        public float ExpiresAt;

        /// <summary>True when this client is also recording its own clip (the fallback).</summary>
        public bool OwnVideo;

        public float ReplyDeadline;
        public RemoteState State;
        public long Target;
        public string TargetName;
    }
}
