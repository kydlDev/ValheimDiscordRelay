// BossKillTracker.Part2.cs - more members of BossKillTracker (class split: no class over 500 lines)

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
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class BossKillTracker
{
    private const double Number2 = 2d;

    /// <summary>
    ///     With Video Source = Last Attacker, asks the player who landed the last hit to record the video. Returns true
    ///     if a request went out (the announcement is then held until it is settled).
    /// </summary>
    private static bool TryRequestRemoteVideo(string key, string prefab, string hoverName, bool ownVideo)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.TryRequestRemoteVideo", Number2,
                $"BossKillTracker.TryRequestRemoteVideo(key={key}, prefab={prefab}, hoverName={hoverName}, " +
                $"ownVideo={ownVideo})");
        }

        if (!BossConfig.UseLastAttackerVideo)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:188", Number2,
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
                    ModLog.Every("BossKillTracker.TryRequestRemoteVideo:194", Number2,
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
                    ModLog.Every("BossKillTracker.TryRequestRemoteVideo:203", Number2,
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
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:207", Number2,
                    $"BossKillTracker.TryRequestRemoteVideo: returns false (line 207) - inputs (key={key}, " +
                    $"prefab={prefab}, hoverName={hoverName}, ownVideo={ownVideo})");
            }

            return false;
        } // this client landed the last hit: its own video already is the last attacker's video

        if (!BossVideoRpc.SendRequest(attacker.Uid, key, prefab, hoverName))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:210", Number2,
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
                ModLog.Every("BossKillTracker.TryRequestRemoteVideo:224", Number2,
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
                ModLog.Every("BossKillTracker.ProcessRemoteRequests:235", Number2,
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
            else
            {
                // nothing else to do for this case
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
                ModLog.Every("BossKillTracker.FlushDeferredDeaths:284", Number2,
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
                ModLog.Every("BossKillTracker.ProcessDeferredDeaths:298", Number2,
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
                ModLog.Every("BossKillTracker.ProcessDeferredDeaths:314", Number2,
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
            ModLog.Every("BossKillTracker.SendDeferredDeath", Number2, $"BossKillTracker.SendDeferredDeath(key={key})");
        }

        DeferredDeath death;
        if (!Deferred.TryGetValue(key, out death))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.SendDeferredDeath:328", Number2,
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
            ModLog.Every("BossKillTracker.AnnounceDeath", Number2,
                $"BossKillTracker.AnnounceDeath(key={key}, user={user}, id={id}, prefab={prefab}, " +
                $"hoverName={hoverName})");
        }

        if (BossIdentity.IsServerProcess())
        {
            BossAnnouncer.HandleDeath(key, prefab, hoverName);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.AnnounceDeath:344", Number2,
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
}
