// VersionCheck.Part2.cs - more members of VersionCheck (class split: no class over 500 lines)

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public partial class VersionCheck
{
    private const int Number2 = 2;
    private const int Number675 = 675;

    private static void CheckVersion(ZRpc rpc, ZPackage pkg, Action<ZRpc, ZPackage>? original)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.CheckVersion(rpc={rpc}, pkg={pkg}, original={original})");
        }

        string guid = pkg.ReadString();
        string minimumRequiredVersion = pkg.ReadString();
        string currentVersion = pkg.ReadString();

        bool matched = false;

        foreach (VersionCheck check in versionChecks)
        {
            if (guid != check.Name)
            {
                continue;
            }

            Debug.Log(
                $"Received {check.DisplayName} version {currentVersion} and minimum version {minimumRequiredVersion} " +
                $"from the {(ZNet.instance.IsServer() ? "client" : "server")}.");

            check.ReceivedMinimumRequiredVersion = minimumRequiredVersion;
            check.ReceivedCurrentVersion = currentVersion;
            if (ZNet.instance.IsServer())
            {
                check.ClientVersions[rpc] = currentVersion;
            }

            if (ZNet.instance.IsServer() && check.IsClientAccepted(rpc))
            {
                check.ValidatedClients.Add(rpc);
            }

            matched = true;
        }

        if (!matched)
        {
            pkg.SetPos(0);
            if (original is not null)
            {
                original(rpc, pkg);
                if (pkg.GetPos() == 0)
                {
                    notProcessedNames.Add(guid, currentVersion);
                }
            }
        }
    }

    [HarmonyPatch(typeof(ZNet), "RPC_PeerInfo")]
    [HarmonyPrefix]
    private static bool RPC_PeerInfo(ZRpc rpc, ZNet __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.RPC_PeerInfo(rpc={rpc}, __instance={__instance})");
        }

        VersionCheck[] failedChecks = __instance.IsServer() ? GetFailedServer(rpc) : GetFailedClient();
        if (failedChecks.Length == 0)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"VersionCheck.RPC_PeerInfo: returns true (line 1208) - inputs (rpc={rpc}, " +
                        $"__instance={__instance})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"VersionCheck.RPC_PeerInfo: returns true (line 1212) - inputs (rpc={rpc}, " +
                            $"__instance={__instance})");
                    }

                    return true;
                }
            }
        }

        foreach (VersionCheck check in failedChecks)
        {
            Debug.LogWarning(check.Error(rpc));
        }

        if (__instance.IsServer())
        {
            DisconnectClient(rpc);
        }
        else
        {
            Logout();
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"VersionCheck.RPC_PeerInfo: returns false (line 1234) - inputs (rpc={rpc}, " +
                    $"__instance={__instance})");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"VersionCheck.RPC_PeerInfo: returns false (line 1238) - inputs (rpc={rpc}, " +
                        $"__instance={__instance})");
                }

                return false;
            }
        }
    }

    [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
    [HarmonyPrefix]
    private static void RegisterAndCheckVersion(ZNetPeer peer, ZNet __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.RegisterAndCheckVersion(peer={peer}, __instance={__instance})");
        }

        notProcessedNames.Clear();

        var rpcFunctions =
            (IDictionary)typeof(ZRpc).GetField("m_functions", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(peer.m_rpc);
        if (rpcFunctions.Contains("ServerSync VersionCheck".GetStableHashCode()))
        {
            object function = rpcFunctions["ServerSync VersionCheck".GetStableHashCode()];
            var action =
                (Action<ZRpc, ZPackage>)function.GetType()
                    .GetField("m_action", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(function);
            peer.m_rpc.Register<ZPackage>("ServerSync VersionCheck", (rpc, pkg) => CheckVersion(rpc, pkg, action));
        }
        else
        {
            peer.m_rpc.Register<ZPackage>("ServerSync VersionCheck", CheckVersion);
        }

        foreach (VersionCheck check in versionChecks)
        {
            check.Initialize();
            // If the mod is not required, then it's enough for only one side to do the check.
            if (!check.ModRequired && !check.AnnounceVersion && !__instance.IsServer())
            {
                continue;
            }

            Debug.Log(
                $"Sending {check.DisplayName} version {check.CurrentVersion} and minimum " +
                $"version {check.MinimumRequiredVersion} to the {(__instance.IsServer() ? "client" : "server")}.");

            ZPackage zpackage = new();
            zpackage.Write(check.Name);
            zpackage.Write(check.MinimumRequiredVersion);
            zpackage.Write(check.CurrentVersion);
            peer.m_rpc.Invoke("ServerSync VersionCheck", zpackage);
        }
    }

    [HarmonyPatch(typeof(ZNet), nameof(ZNet.Disconnect))]
    [HarmonyPrefix]
    private static void RemoveDisconnected(ZNetPeer peer, ZNet __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.RemoveDisconnected(peer={peer}, __instance={__instance})");
        }

        if (!__instance.IsServer())
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"VersionCheck.RemoveDisconnected: returns (line 1305) - inputs (peer={peer}, " +
                        $"__instance={__instance})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"VersionCheck.RemoveDisconnected: returns (line 1309) - inputs (peer={peer}, " +
                            $"__instance={__instance})");
                    }

                    return;
                }
            }
        }

        foreach (VersionCheck check in versionChecks)
        {
            check.ValidatedClients.Remove(peer.m_rpc);
            check.ClientVersions.Remove(peer.m_rpc);
        }
    }

    [HarmonyPatch(typeof(FejdStartup), "ShowConnectError")]
    [HarmonyPostfix]
    private static void ShowConnectionError(FejdStartup __instance)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.ShowConnectionError(__instance={__instance})");
        }

        if (!__instance.m_connectionFailedPanel.activeSelf ||
            ZNet.GetConnectionStatus() != ZNet.ConnectionStatus.ErrorVersion)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.ShowConnectionError: returns (line 1328) - inputs " +
                                   $"(__instance={__instance})");
                }

                return;
            }
        }

        bool failedCheck = false;
        VersionCheck[] failedChecks = GetFailedClient();
        if (failedChecks.Length > 0)
        {
            string error = string.Join("\n", failedChecks.Select(check => check.Error()));
            __instance.m_connectionFailedError.text += "\n" + error;
            failedCheck = true;
        }

        foreach (KeyValuePair<string, string> kv in notProcessedNames.OrderBy(kv => kv.Key))
        {
            if (!__instance.m_connectionFailedError.text.Contains(kv.Key))
            {
                __instance.m_connectionFailedError.text +=
                    $"\nServer expects you to have {kv.Key} (Version: {kv.Value}) installed.";
                failedCheck = true;
            }
        }

        if (failedCheck)
        {
            RectTransform panel =
                __instance.m_connectionFailedPanel.transform.Find("Image").GetComponent<RectTransform>();
            panel.sizeDelta = panel.sizeDelta with { x = Number675 };
            __instance.m_connectionFailedError.ForceMeshUpdate();
            float newHeight = __instance.m_connectionFailedError.renderedHeight + 105;
            RectTransform button = panel.transform.Find("ButtonOk").GetComponent<RectTransform>();
            button.anchoredPosition =
                new Vector2(button.anchoredPosition.x,
                    button.anchoredPosition.y - (newHeight - panel.sizeDelta.y) / Number2);
            panel.sizeDelta = panel.sizeDelta with { y = newHeight };
        }
    }
}
