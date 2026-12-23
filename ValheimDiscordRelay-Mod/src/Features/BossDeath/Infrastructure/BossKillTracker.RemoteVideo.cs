// BossKillTracker.RemoteVideo.cs - A last attacker whose hit is older than this before the kill is not trusted to be
// ...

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
    private const float VideoMemorySeconds = 600f;
    private const int MostCancelled = 16;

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
            ModLog.Every("BossKillTracker.IsRemoteReplyPending", LogSeconds,
                $"BossKillTracker.IsRemoteReplyPending(key={key})");
        }

        RemoteRequest request;
        {
            bool getValue = Remote.TryGetValue(key, out request) && request.State == RemoteState.Pending;
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsRemoteReplyPending:23", LogSeconds,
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
            ModLog.Every("BossKillTracker.IsVideoTakenOver", LogSeconds, $"BossKillTracker.IsVideoTakenOver(key={key}" +
                                                                         $")");
        }

        RemoteRequest request;
        if (!Remote.TryGetValue(key, out request))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:36", LogSeconds,
                    $"BossKillTracker.IsVideoTakenOver: returns false (line 36) - inputs (key={key})");
            }

            return false;
        }

        if (request.State == RemoteState.Accepted)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:39", LogSeconds,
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
                ModLog.Every("BossKillTracker.IsVideoTakenOver:48", LogSeconds,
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
            ModLog.Every("BossKillTracker.OnRemoteReply", LogSeconds,
                $"BossKillTracker.OnRemoteReply(sender={sender}, key={key}, status={status})");
        }

        RemoteRequest request;
        if (Remote.TryGetValue(key, out request) && request.Target == sender)
        {
            ApplyRemoteStatus(request, key, status);
        }
    }

    private static void ApplyRemoteStatus(RemoteRequest request, string key, int status)
    {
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
            DeclineRemote(request, key);
        }
        else if (status == BossVideoRpc.StatusReady && request.State != RemoteState.Declined)
        {
            request.State = RemoteState.Accepted;
            SendDeferredDeath(key);
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.ApplyRemoteStatus", LogSeconds,
                $"BossKillTracker.ApplyRemoteStatus: key={key}, status={status}, state={request.State}");
        }
    }

    private static void DeclineRemote(RemoteRequest request, string key)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.DeclineRemote", LogSeconds,
                $"BossKillTracker.DeclineRemote: key={key}, state={request.State}, ownVideo={request.OwnVideo}");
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
            if (RemoteCancelled.Count >= MostCancelled)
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
            ModLog.Every("BossKillTracker.IsRemoteCancelled", LogSeconds, $"BossKillTracker.IsRemoteCancelled(key=" +
                                                                          $"{key})");
        }

        lock (RemoteCancelled)
        {
            {
                bool contains = RemoteCancelled.Contains(key);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsRemoteCancelled:111", LogSeconds,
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
            ModLog.Every("BossKillTracker.ClearRemoteCancelled", LogSeconds,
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
            ModLog.Every("BossKillTracker.NoteLastAttacker", LogSeconds,
                $"BossKillTracker.NoteLastAttacker(key={key}, name={name}, hit={hit})");
        }

        long uid = BossConfig.UseLastAttackerVideo && hit != null ? AttackerUid(hit) : 0;

        if (uid != 0)
        {
            float now = Time.unscaledTime;

            if (LastAttackers.Count >= MaxTrackedAttackers)
            {
                PruneLastAttackers(now);
            }

            LastAttackers[key] = new LastAttackerInfo { Name = name, Uid = uid, Time = now };
        }
    }

    /// <summary>The user id of whoever dealt the hit, 0 when it cannot be read.</summary>
    private static long AttackerUid(HitData hit)
    {
        long uid = 0;

        try
        {
            uid = hit.m_attacker.UserID;
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillTracker.268: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.AttackerUid", LogSeconds,
                $"BossKillTracker.AttackerUid: returns {uid} (line 266)");
        }

        return uid;
    }

    /// <summary>Forgets the attackers not seen for a while, and everybody when that was not enough.</summary>
    private static void PruneLastAttackers(float now)
    {
        var stale = new List<string>();
        foreach (KeyValuePair<string, LastAttackerInfo> pair in LastAttackers)
        {
            if (now - pair.Value.Time > VideoMemorySeconds)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.PruneLastAttackers", LogSeconds,
                $"BossKillTracker.PruneLastAttackers: stale={stale.Count}, left={LastAttackers.Count}");
        }
    }

    private static bool IsLocalPlayerUid(long uid)
    {
        bool isLocalPlayerUid = false;

        try
        {
            Player local = Player.m_localPlayer;
            ZNetView view = local != null ? local.GetComponent<ZNetView>() : null;
            ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
            isLocalPlayerUid = zdo != null && zdo.m_uid.UserID == uid;
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillTracker.372: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.IsLocalPlayerUid", LogSeconds,
                $"BossKillTracker.IsLocalPlayerUid: returns {isLocalPlayerUid} (line 362) - uid={uid}");
        }

        return isLocalPlayerUid;
    }

    private sealed class LastAttackerInfo
    {
        internal string Name;
        internal float Time;
        internal long Uid;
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
        internal float ExpiresAt;

        /// <summary>True when this client is also recording its own clip (the fallback).</summary>
        internal bool OwnVideo;

        internal float ReplyDeadline;
        internal RemoteState State;
        internal long Target;
        internal string TargetName;
    }
}
