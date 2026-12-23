// BossKillTracker.Part3.cs - more members of BossKillTracker (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;
using ValheimDiscordRelay.Shared.Capture;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

internal static partial class BossKillTracker
{
    private static void ReportDeath(Character boss, string key, long user, long id, string prefab)
    {
        // Multi-phase bosses (Kall Fimbulbringer) die once per phase; only the final phase is a real kill. The damage
        // already dealt in this phase is still sent to the server and merged into the final announcement.
        bool phase = BossCatalog.IsIntermediatePhase(prefab);
        bool first = Remember(key);
        if (first && phase)
        {
            RelayDiagnostics.Info("Boss phase ended (prefab '" + prefab +
                                  "'); not announcing until the final phase dies.");
        }

        if (first && !phase)
        {
            string hoverName = BossCatalog.StripTags(HoverNameOf(boss));
            RelayDiagnostics.Info("Boss death detected. Prefab='" + prefab + "', name='" + hoverName + "'.");
            BossInfo info;
            BossCatalog.TryGet(prefab, out info);
            ShoutDeath(info, hoverName, prefab);
            AnnounceOrDefer(new DeferredDeath { User = user, Id = id, Prefab = prefab, HoverName = hoverName }, key,
                info);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ReportDeath", LogSeconds,
                $"HitState.ReportDeath: boss={boss}, key={key}, prefab={prefab}: first={first}, phase={phase}");
        }
    }

    /// <summary>Expected outcome: true the first time a death key is seen (the oldest keys are forgotten).</summary>
    private static bool Remember(string key)
    {
        bool first = Handled.Add(key);
        if (first)
        {
            HandledOrder.Enqueue(key);
            while (HandledOrder.Count > MaxHandledRemembered)
            {
                Handled.Remove(HandledOrder.Dequeue());
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.Remember", LogSeconds, $"HitState.Remember: key={key}: returns {first}");
        }

        return first;
    }

    /// <summary>
    ///     Expected outcome: the name the game shows; empty when the dying boss cannot be asked any more.
    /// </summary>
    private static string HoverNameOf(Character boss)
    {
        string hoverName;
        try
        {
            hoverName = boss.GetHoverName() ?? string.Empty;
        }
        catch (Exception caught)
        {
            RuleLog.Verbose($"BossKillTracker.HoverNameOf: caught {caught.GetType().FullName}: {caught.Message}");
            hoverName = string.Empty;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.HoverNameOf", LogSeconds, $"HitState.HoverNameOf: returns {hoverName}");
        }

        return hoverName;
    }

    /// <summary>The in-game chat line needs no webhook: it is the same kind of shout as a player's death.</summary>
    private static void ShoutDeath(BossInfo info, string hoverName, string prefab)
    {
        bool wanted = BossConfig.GameChatEnabled != null && BossConfig.GameChatEnabled.Value &&
                      ValheimDiscordRelayPlugin.CaptureService != null;
        if (wanted)
        {
            string shoutName = DisplayNameOf(info, hoverName, BossCatalog.CleanPrefabName(prefab));
            string shout = BossShoutQuotes.Pick(BossCatalog.CapitalizeFirst(shoutName));
            RelayDiagnostics.Info("[Boss] Game chat message: '" + shout + "'.");
            ValheimDiscordRelayPlugin.CaptureService.ScheduleGameChatShout(shout);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ShoutDeath", LogSeconds,
                $"HitState.ShoutDeath: prefab={prefab}: shouted={wanted}");
        }
    }

    /// <summary>
    ///     Starts the video first: whether one is coming decides whether the announcement waits for it. This client's
    ///     own clip is always started; with Video Source = Last Attacker it is the fallback that is dropped once the
    ///     last attacker's game has taken the video over.
    /// </summary>
    private static void AnnounceOrDefer(DeferredDeath death, string key, BossInfo info)
    {
        ClientCaptureService capture = ValheimDiscordRelayPlugin.CaptureService;
        bool ownVideo = capture != null && capture.BeginBossVideo(DisplayNameOf(info, death.HoverName, death.Prefab),
            info != null ? info.AvatarUrl : null, key);
        bool remoteVideo = TryRequestRemoteVideo(key, death.Prefab, death.HoverName, ownVideo);
        bool videoComing = ownVideo || remoteVideo;
        if (videoComing)
        {
            death.Deadline = Time.unscaledTime + DeferredDeathTimeoutSeconds;
            Deferred[key] = death;
            RelayDiagnostics.Info("Boss announcement is held until the boss video is ready (at most " +
                                  (int)DeferredDeathTimeoutSeconds + " s).");
        }
        else
        {
            AnnounceDeath(key, death.User, death.Id, death.Prefab, death.HoverName);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.AnnounceOrDefer", LogSeconds,
                $"HitState.AnnounceOrDefer: key={key}: own video={ownVideo}, remote video={remoteVideo}");
        }
    }

    private static void SendDamage(PendingBoss pending)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.SendDamage", LogSeconds, $"HitState.SendDamage(pending={pending})");
        }

        if (pending == null || pending.Damage.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.SendDamage:455", LogSeconds,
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
            ModLog.Every("HitState.SendDeath", LogSeconds,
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
            ModLog.Every("HitState.SendToServer", LogSeconds,
                $"HitState.SendToServer(rpcName={rpcName}, package={package})");
        }

        try
        {
            if (ZNet.instance == null || ZRoutedRpc.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.SendToServer:492", LogSeconds,
                        $"HitState.SendToServer: returns (line 492) - inputs (rpcName={rpcName}, package={package})");
                }

                return;
            }

            ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
            if (serverPeer == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.SendToServer:496", LogSeconds,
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

    /// <summary>
    ///     Expected outcome: the catalog name of the boss, else the name the game shows, else the fallback.
    /// </summary>
    internal static string DisplayNameOf(BossInfo info, string hoverName, string fallback)
    {
        string shown;
        if (info != null)
        {
            shown = info.DisplayName;
        }
        else if (hoverName.Length > 0)
        {
            shown = hoverName;
        }
        else
        {
            shown = fallback;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"BossKillTracker.DisplayNameOf: returns '{shown}' (catalog entry: {info != null})");
        }

        return shown;
    }
}
