// BossKillTracker.Part2.cs - more members of BossKillTracker (class split: no class over 500 lines)

using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

internal static partial class BossKillTracker
{
    private const double LogSeconds = 2d;

    /// <summary>
    ///     With Video Source = Last Attacker, asks the player who landed the last hit to record the video. Returns true
    ///     if a request went out (the announcement is then held until it is settled).
    /// </summary>
    private static bool TryRequestRemoteVideo(string key, string prefab, string hoverName, bool ownVideo)
    {
        bool requested = false;

        if (BossConfig.UseLastAttackerVideo)
        {
            LastAttackerInfo attacker = TakeLastAttacker(key);

            // When this client landed the last hit, its own video already is the last attacker's video.
            if (attacker != null && !IsLocalPlayerUid(attacker.Uid) &&
                BossVideoRpc.SendRequest(attacker.Uid, key, prefab, hoverName))
            {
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
                requested = true;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.TryRequestRemoteVideo", LogSeconds,
                $"BossKillTracker.TryRequestRemoteVideo: returns {requested} (line 113) - key={key}, " +
                $"prefab={prefab}, ownVideo={ownVideo}");
        }

        return requested;
    }

    /// <summary>The last attacker noted for this boss (and forgotten), or null when none or too old.</summary>
    private static LastAttackerInfo TakeLastAttacker(string key)
    {
        LastAttackerInfo attacker;
        if (!LastAttackers.TryGetValue(key, out attacker))
        {
            RelayDiagnostics.Info(
                "Video Source is Last Attacker, but no player hit was recorded here; using the boss owner's video.");
            attacker = null;
        }
        else
        {
            LastAttackers.Remove(key);

            if (Time.unscaledTime - attacker.Time > MaxLastAttackerAgeSeconds)
            {
                RelayDiagnostics.Info("The last player hit was more than " + (int)MaxLastAttackerAgeSeconds +
                                      " s before the kill; using the boss owner's video.");
                attacker = null;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.TakeLastAttacker", LogSeconds,
                $"BossKillTracker.TakeLastAttacker: returns {attacker} (line 73) - key={key}");
        }

        return attacker;
    }

    private static void ProcessRemoteRequests()
    {
        KeyValuePair<long, string> ready;
        while (ReadyToSend.TryDequeue(out ready))
        {
            BossVideoRpc.SendReply(ready.Key, ready.Value, BossVideoRpc.StatusReady);
        }

        if (Remote.Count > 0)
        {
            float now = Time.unscaledTime;
            var noAnswer = new List<string>();
            var expired = new List<string>();

            foreach (KeyValuePair<string, RemoteRequest> pair in Remote)
            {
                SortRemote(now, pair, noAnswer, expired);
            }

            foreach (string key in noAnswer)
            {
                GiveUpOnRemote(key);
            }

            foreach (string key in expired)
            {
                Remote.Remove(key);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.ProcessRemoteRequests", LogSeconds,
                $"BossKillTracker.ProcessRemoteRequests: pending={Remote.Count}");
        }
    }

    private static void SortRemote(float now, KeyValuePair<string, RemoteRequest> pair, List<string> noAnswer,
        List<string> expired)
    {
        if (now >= pair.Value.ExpiresAt)
        {
            expired.Add(pair.Key);
        }
        else if (pair.Value.State == RemoteState.Pending && !pair.Value.OwnVideo && now >= pair.Value.ReplyDeadline)
        {
            noAnswer.Add(pair.Key);
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.SortRemote", LogSeconds,
                $"BossKillTracker.SortRemote: key={pair.Key}, now={now}, expired={expired.Count}, " +
                $"noAnswer={noAnswer.Count}");
        }
    }

    private static void GiveUpOnRemote(string key)
    {
        RemoteRequest request = Remote[key];
        request.State = RemoteState.Declined;
        BossVideoRpc.SendCancel(request.Target, key);

        RelayDiagnostics.Warning(
            "The last attacker did not answer the boss video request; sending the boss announcement without a video.");
        SendDeferredDeath(key);

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossKillTracker.GiveUpOnRemote", LogSeconds,
                $"BossKillTracker.GiveUpOnRemote: key={key}, target={request.Target}");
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
                ModLog.Every("BossKillTracker.FlushDeferredDeaths:284", LogSeconds,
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
                ModLog.Every("BossKillTracker.ProcessDeferredDeaths:298", LogSeconds,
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
                ModLog.Every("BossKillTracker.ProcessDeferredDeaths:314", LogSeconds,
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
            ModLog.Every("BossKillTracker.SendDeferredDeath", LogSeconds, $"BossKillTracker.SendDeferredDeath(key=" +
                                                                          $"{key})");
        }

        DeferredDeath death;
        if (!Deferred.TryGetValue(key, out death))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossKillTracker.SendDeferredDeath:328", LogSeconds,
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
            ModLog.Every("BossKillTracker.AnnounceDeath", LogSeconds,
                $"BossKillTracker.AnnounceDeath(key={key}, user={user}, id={id}, prefab={prefab}, " +
                $"hoverName={hoverName})");
        }

        if (BossIdentity.IsServerProcess())
        {
            BossAnnouncer.HandleDeath(key, prefab, hoverName);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossKillTracker.AnnounceDeath:344", LogSeconds,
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
