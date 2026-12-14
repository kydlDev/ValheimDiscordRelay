// BossKillTracker.Part3.cs - more members of BossKillTracker (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Capture;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S3358:Ternary operators should not be nested",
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
    private static void ReportDeath(Character boss, string key, long user, long id, string prefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ReportDeath", Number2,
                $"HitState.ReportDeath(boss={boss}, key={key}, user={user}, id={id}, prefab={prefab})");
        }

        // Multi-phase bosses (Kall Fimbulbringer) die once per phase; only the final phase is a real kill. The damage
        // already dealt in this phase is still sent to the server and merged into the final announcement.
        if (BossCatalog.IsIntermediatePhase(prefab))
        {
            if (Handled.Add(key))
            {
                HandledOrder.Enqueue(key);
                while (HandledOrder.Count > MaxHandledRemembered)
                {
                    Handled.Remove(HandledOrder.Dequeue());
                }

                RelayDiagnostics.Info("Boss phase ended (prefab '" + prefab +
                                      "'); not announcing until the final phase dies.");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ReportDeath:391", Number2,
                        $"HitState.ReportDeath: returns (line 391) - inputs (boss={boss}, key={key}, user={user}, " +
                        $"id={id}, prefab={prefab})");
                }

                return;
            }
        }

        if (!Handled.Add(key))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.ReportDeath:395", Number2,
                    $"HitState.ReportDeath: returns (line 395) - inputs (boss={boss}, key={key}, user={user}, " +
                    $"id={id}, prefab={prefab})");
            }

            return;
        }

        HandledOrder.Enqueue(key);
        while (HandledOrder.Count > MaxHandledRemembered)
        {
            Handled.Remove(HandledOrder.Dequeue());
        }

        string hoverName = string.Empty;
        try
        {
            hoverName = boss.GetHoverName() ?? string.Empty;
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillTracker.404: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        hoverName = BossCatalog.StripTags(hoverName);

        RelayDiagnostics.Info("Boss death detected. Prefab='" + prefab + "', name='" + hoverName + "'.");

        BossInfo info;
        BossCatalog.TryGet(prefab, out info);

        // The in-game chat line needs no webhook: it is the same kind of shout as a player's death.
        if (BossConfig.GameChatEnabled != null && BossConfig.GameChatEnabled.Value &&
            ValheimDiscordRelayPlugin.CaptureService != null)
        {
            string shoutName = info != null ? info.DisplayName :
                hoverName.Length > 0 ? hoverName : BossCatalog.CleanPrefabName(prefab);
            string shout = BossShoutQuotes.Pick(BossCatalog.CapitalizeFirst(shoutName));
            RelayDiagnostics.Info("[Boss] Game chat message: '" + shout + "'.");
            ValheimDiscordRelayPlugin.CaptureService.ScheduleGameChatShout(shout);
        }

        // Start the video first: whether one is coming decides whether the announcement waits for it. This client's own
        // clip is always started; with Video Source = Last Attacker it is the fallback that is dropped once the last
        // attacker's game has taken the video over.
        ClientCaptureService capture = ValheimDiscordRelayPlugin.CaptureService;
        bool ownVideo = capture != null &&
                        capture.BeginBossVideo(
                            info != null ? info.DisplayName : hoverName.Length > 0 ? hoverName : prefab,
                            info != null ? info.AvatarUrl : null,
                            key);

        bool remoteVideo = TryRequestRemoteVideo(key, prefab, hoverName, ownVideo);
        bool videoComing = ownVideo || remoteVideo;

        if (!videoComing)
        {
            AnnounceDeath(key, user, id, prefab, hoverName);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ReportDeath:435", Number2,
                        $"HitState.ReportDeath: returns (line 435) - inputs (boss={boss}, key={key}, user={user}, " +
                        $"id={id}, prefab={prefab})");
                }

                return;
            }
        }

        Deferred[key] = new DeferredDeath
        {
            User = user,
            Id = id,
            Prefab = prefab,
            HoverName = hoverName,
            Deadline = Time.unscaledTime + DeferredDeathTimeoutSeconds
        };

        RelayDiagnostics.Info("Boss announcement is held until the boss video is ready (at most " +
                              (int)DeferredDeathTimeoutSeconds + " s).");
    }

    private static void SendDamage(PendingBoss pending)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.SendDamage", Number2, $"HitState.SendDamage(pending={pending})");
        }

        if (pending == null || pending.Damage.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.SendDamage:455", Number2,
                    $"HitState.SendDamage: returns (line 455) - inputs (pending={pending})");
            }

            return;
        }

        var package = new ZPackage();
        package.Write(RelayProtocol.ProtocolVersion);
        package.Write(pending.User);
        package.Write(pending.Id);
        package.Write(pending.Prefab ?? string.Empty);
        package.Write(pending.Damage.Count);

        foreach (KeyValuePair<string, float> entry in pending.Damage)
        {
            package.Write(entry.Key);
            package.Write(entry.Value);
        }

        SendToServer(RelayProtocol.BossDamageRpcName, package);
    }

    private static void SendDeath(long user, long id, string prefab, string hoverName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.SendDeath", Number2,
                $"HitState.SendDeath(user={user}, id={id}, prefab={prefab}, hoverName={hoverName})");
        }

        var package = new ZPackage();
        package.Write(RelayProtocol.ProtocolVersion);
        package.Write(user);
        package.Write(id);
        package.Write(prefab ?? string.Empty);
        package.Write(hoverName ?? string.Empty);

        SendToServer(RelayProtocol.BossDeathRpcName, package);
    }

    private static void SendToServer(string rpcName, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.SendToServer", Number2,
                $"HitState.SendToServer(rpcName={rpcName}, package={package})");
        }

        try
        {
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.SendToServer:492", Number2,
                        $"HitState.SendToServer: returns (line 492) - inputs (rpcName={rpcName}, package={package})");
                }

                return;
            }

            ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
            if (serverPeer == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.SendToServer:496", Number2,
                        $"HitState.SendToServer: returns (line 496) - inputs (rpcName={rpcName}, package={package})");
                }

                return;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(
                serverPeer.m_uid,
                rpcName, package);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillTracker.504: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not send boss report to the server.", ex);
        }
    }
}
