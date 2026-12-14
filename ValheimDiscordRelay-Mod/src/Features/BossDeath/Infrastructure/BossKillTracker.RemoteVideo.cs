// BossKillTracker.RemoteVideo.cs - A last attacker whose hit is older than this before the kill is not trusted to be
// ...

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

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
internal static partial class BossKillTracker
{
    private const float Number600 = 600f;
    private const int Number16 = 16;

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
            ModLog.Every("BossKillTracker.IsRemoteReplyPending", Number2,
                $"BossKillTracker.IsRemoteReplyPending(key={key})");
        }

        RemoteRequest request;
        {
            bool getValue = Remote.TryGetValue(key, out request) && request.State == RemoteState.Pending;
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsRemoteReplyPending:23", Number2,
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
            ModLog.Every("BossKillTracker.IsVideoTakenOver", Number2, $"BossKillTracker.IsVideoTakenOver(key={key})");
        }

        RemoteRequest request;
        if (!Remote.TryGetValue(key, out request))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:36", Number2,
                    $"BossKillTracker.IsVideoTakenOver: returns false (line 36) - inputs (key={key})");
            }

            return false;
        }

        if (request.State == RemoteState.Accepted)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.IsVideoTakenOver:39", Number2,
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
                ModLog.Every("BossKillTracker.IsVideoTakenOver:48", Number2,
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
        else
        {
            // nothing else to do for this case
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
            if (RemoteCancelled.Count >= Number16)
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
            ModLog.Every("BossKillTracker.IsRemoteCancelled", Number2, $"BossKillTracker.IsRemoteCancelled(key={key})");
        }

        lock (RemoteCancelled)
        {
            {
                bool contains = RemoteCancelled.Contains(key);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsRemoteCancelled:111", Number2,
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
            ModLog.Every("BossKillTracker.ClearRemoteCancelled", Number2,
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
            ModLog.Every("BossKillTracker.NoteLastAttacker", Number2,
                $"BossKillTracker.NoteLastAttacker(key={key}, name={name}, hit={hit})");
        }

        if (!BossConfig.UseLastAttackerVideo || hit == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.NoteLastAttacker:128", Number2,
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
                    ModLog.Every("BossKillTracker.NoteLastAttacker:132", Number2,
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
                ModLog.Every("BossKillTracker.NoteLastAttacker:135", Number2,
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
                if (now - pair.Value.Time > Number600)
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
            ModLog.Every("BossKillTracker.IsLocalPlayerUid", Number2, $"BossKillTracker.IsLocalPlayerUid(uid={uid})");
        }

        try
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:165", Number2,
                        $"BossKillTracker.IsLocalPlayerUid: returns false (line 165) - inputs (uid={uid})");
                }

                return false;
            }

            ZNetView view = local.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:169", Number2,
                        $"BossKillTracker.IsLocalPlayerUid: returns false (line 169) - inputs (uid={uid})");
                }

                return false;
            }

            ZDO zdo = view.GetZDO();
            {
                bool isLocalPlayerUid = zdo != null && zdo.m_uid.UserID == uid;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:172", Number2,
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
                    ModLog.Every("BossKillTracker.IsLocalPlayerUid:176", Number2,
                        $"BossKillTracker.IsLocalPlayerUid: returns false (line 176) - inputs (uid={uid})");
                }

                return false;
            }
        }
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
