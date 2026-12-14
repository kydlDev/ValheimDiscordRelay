// ConfigSync.LoginBuffer.cs - Config Sync

#nullable enable

using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[SuppressMessage("Major Code Smell", "S3902:\"Assembly.GetExecutingAssembly\" should not be called",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S3218:Inner class members should not shadow outer class \"static\" or type members",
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
public partial class ConfigSync
{
    [HarmonyPatch(typeof(ZNet), "RPC_PeerInfo")]
    private class SendConfigsAfterLogin
    {
        private const double Number22 = 2d;

        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        private static void Prefix(ref Dictionary<Assembly, BufferingSocket>? __state, ZNet __instance, ZRpc rpc)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BufferingSocket.Prefix", Number22,
                    $"BufferingSocket.Prefix(__state={__state}, __instance={__instance}, rpc={rpc})");
            }

            if (__instance.IsServer())
            {
                BufferingSocket bufferingSocket = new(rpc.GetSocket());
                AccessTools.DeclaredField(typeof(ZRpc), "m_socket").SetValue(rpc, bufferingSocket);
                // Don't replace on steam sockets, RPC_PeerInfo does peer.m_socket as ZSteamSocket - which will cause a
                // nullref when replaced
                if (AccessTools.DeclaredMethod(typeof(ZNet), "GetPeer", new[] { typeof(ZRpc) })
                        .Invoke(__instance, new object[] { rpc }) is ZNetPeer peer &&
                    ZNet.m_onlineBackend != OnlineBackendType.Steamworks)
                {
                    FieldInfo field = AccessTools.DeclaredField(typeof(ZNetPeer), "m_socket");
                    if (field.GetValue(peer) is ZPlayFabSocket playFabSocket)
                    {
                        typeof(ZPlayFabSocket).GetField("m_remotePlayerId")
                            .SetValue(bufferingSocket, playFabSocket.m_remotePlayerId);
                    }

                    field.SetValue(peer, bufferingSocket);
                }

                __state ??= new Dictionary<Assembly, BufferingSocket>();
                __state[Assembly.GetExecutingAssembly()] = bufferingSocket;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(Dictionary<Assembly, BufferingSocket> __state, ZNet __instance, ZRpc rpc)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BufferingSocket.Postfix", Number22,
                    $"BufferingSocket.Postfix(__state={__state}, __instance={__instance}, rpc={rpc})");
            }

            if (!__instance.IsServer())
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("BufferingSocket.Postfix:123", Number22,
                            $"BufferingSocket.Postfix: returns (line 68) - inputs (__state={__state}, " +
                            $"__instance={__instance}, rpc={rpc})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("SendConfigsAfterLogin.Postfix:72", Number22,
                                $"SendConfigsAfterLogin.Postfix: returns (line 72) - inputs (__state={__state}, " +
                                $"__instance={__instance}, rpc={rpc})");
                        }

                        return;
                    }
                }
            }

            void SendBufferedData()
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"BufferingSocket.SendBufferedData: rpc={rpc}, buffering " +
                        $"socket={rpc.GetSocket() is BufferingSocket}");
                }

                if (rpc.GetSocket() is BufferingSocket bufferingSocket)
                {
                    AccessTools.DeclaredField(typeof(ZRpc), "m_socket").SetValue(rpc, bufferingSocket.Original);
                    if (AccessTools.DeclaredMethod(typeof(ZNet), "GetPeer", new[] { typeof(ZRpc) })
                            .Invoke(__instance, new object[] { rpc }) is ZNetPeer peer)
                    {
                        AccessTools.DeclaredField(typeof(ZNetPeer), "m_socket")
                            .SetValue(peer, bufferingSocket.Original);
                    }
                }

                bufferingSocket = __state[Assembly.GetExecutingAssembly()];
                bufferingSocket.finished = true;

                for (int i = 0; i < bufferingSocket.Package.Count; ++i)
                {
                    if (i == bufferingSocket.versionMatchQueued)
                    {
                        bufferingSocket.Original.VersionMatch();
                    }

                    bufferingSocket.Original.Send(bufferingSocket.Package[i]);
                }

                if (bufferingSocket.Package.Count == bufferingSocket.versionMatchQueued)
                {
                    bufferingSocket.Original.VersionMatch();
                }
            }

            if (AccessTools.DeclaredMethod(typeof(ZNet), "GetPeer", new[] { typeof(ZRpc) })
                    .Invoke(__instance, new object[] { rpc }) is not ZNetPeer peer)
            {
                SendBufferedData();
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("BufferingSocket.Postfix:158", Number22,
                            $"BufferingSocket.Postfix: returns (line 123) - inputs (__state={__state}, " +
                            $"__instance={__instance}, rpc={rpc})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("SendConfigsAfterLogin.Postfix:127", Number22,
                                $"SendConfigsAfterLogin.Postfix: returns (line 127) - inputs (__state={__state}, " +
                                $"__instance={__instance}, rpc={rpc})");
                        }

                        return;
                    }
                }
            }

            IEnumerator sendAsync()
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"BufferingSocket.sendAsync: syncs={configSyncs.Count}, rpc={rpc}");
                }

                foreach (ConfigSync configSync in configSyncs)
                {
                    List<PackageEntry> entries = new();
                    if (configSync.CurrentVersion != null)
                    {
                        entries.Add(new PackageEntry
                        {
                            section = "Internal",
                            key = "serverversion",
                            type = typeof(string),
                            value = configSync.CurrentVersion
                        });
                    }

                    MethodInfo? listContainsId = AccessTools.DeclaredMethod(typeof(ZNet), "ListContainsId");
                    var adminList = (SyncedList)AccessTools.DeclaredField(typeof(ZNet), "m_adminList")
                        .GetValue(ZNet.instance);
                    entries.Add(new PackageEntry
                    {
                        section = "Internal",
                        key = "lockexempt",
                        type = typeof(bool),
                        value = listContainsId is null
                            ? adminList.Contains(rpc.GetSocket().GetHostName())
                            : listContainsId.Invoke(ZNet.instance,
                                new object[] { adminList, rpc.GetSocket().GetHostName() })
                    });

                    ZPackage package = ConfigsToPackage(configSync.allConfigs.Select(c => c.BaseConfig),
                        configSync.allCustomValues, entries, false);

                    yield return __instance.StartCoroutine(
                        configSync.sendZPackage(new List<ZNetPeer> { peer }, package));
                }

                SendBufferedData();
            }

            __instance.StartCoroutine(sendAsync());
        }

        private class BufferingSocket : ZPlayFabSocket, ISocket
        {
            private const double Number2 = 2d;

            public readonly ISocket Original;
            public readonly List<ZPackage> Package = new();

            public volatile bool finished;
            public volatile int versionMatchQueued = -1;

            public BufferingSocket(ISocket original)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"BufferingSocket.BufferingSocket(original={original})");
                }

                Original = original;
            }

            public new bool IsConnected()
            {
                {
                    bool isConnected = Original.IsConnected();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.IsConnected: returns {isConnected} (line 200)");
                    }

                    return isConnected;
                }
            }

            public new ZPackage Recv()
            {
                {
                    ZPackage recv = Original.Recv();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.Recv: returns {recv} (line 206)");
                    }

                    return recv;
                }
            }

            public new int GetSendQueueSize()
            {
                {
                    int sendQueueSize = Original.GetSendQueueSize();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.GetSendQueueSize: returns {sendQueueSize} (line 212)");
                    }

                    return sendQueueSize;
                }
            }

            public new int GetCurrentSendRate()
            {
                {
                    int currentSendRate = Original.GetCurrentSendRate();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.GetCurrentSendRate: returns {currentSendRate} (line 218)");
                    }

                    return currentSendRate;
                }
            }

            public new bool IsHost()
            {
                {
                    bool isHost = Original.IsHost();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.IsHost: returns {isHost} (line 224)");
                    }

                    return isHost;
                }
            }

            public new void Dispose()
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BufferingSocket.Dispose", Number2, $"BufferingSocket.Dispose: original={Original}");
                }

                Original.Dispose();
            }

            public new bool GotNewData()
            {
                {
                    bool gotNewData = Original.GotNewData();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.GotNewData: returns {gotNewData} (line 236)");
                    }

                    return gotNewData;
                }
            }

            public new void Close()
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BufferingSocket.Close", Number2, $"BufferingSocket.Close: original={Original}");
                }

                Original.Close();
            }

            public new string GetEndPointString()
            {
                {
                    string endPointString = Original.GetEndPointString();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.GetEndPointString: returns {endPointString} (line 248)");
                    }

                    return endPointString;
                }
            }

            public new void GetAndResetStats(out int totalSent, out int totalRecv)
            {
                Original.GetAndResetStats(out totalSent, out totalRecv);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BufferingSocket.GetAndResetStats", Number2,
                        $"BufferingSocket.GetAndResetStats: totalSent={totalSent}, totalRecv={totalRecv}");
                }
            }

            public new void GetConnectionQuality(out float localQuality, out float remoteQuality, out int ping,
                out float outByteSec, out float inByteSec)
            {
                Original.GetConnectionQuality(out localQuality, out remoteQuality, out ping, out outByteSec,
                    out inByteSec);
            }

            public new ISocket Accept()
            {
                {
                    ISocket accept = Original.Accept();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.Accept: returns {accept} (line 267)");
                    }

                    return accept;
                }
            }

            public new int GetHostPort()
            {
                {
                    int hostPort = Original.GetHostPort();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.GetHostPort: returns {hostPort} (line 273)");
                    }

                    return hostPort;
                }
            }

            public new bool Flush()
            {
                {
                    bool flush = Original.Flush();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"BufferingSocket.Flush: returns {flush} (line 279)");
                    }

                    return flush;
                }
            }

            public new string GetHostName()
            {
                {
                    string hostName = Original.GetHostName();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("BufferingSocket.GetHostName:285", Number2,
                            $"BufferingSocket.GetHostName: returns {hostName} (line 285)");
                    }

                    return hostName;
                }
            }

            public new void VersionMatch()
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BufferingSocket.VersionMatch", Number2,
                        $"BufferingSocket.VersionMatch: finished={finished}, queued={versionMatchQueued}");
                }

                if (finished)
                {
                    Original.VersionMatch();
                }
                else
                {
                    versionMatchQueued = Package.Count;
                }
            }

            public new void Send(ZPackage pkg)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BufferingSocket.Send", Number2, $"BufferingSocket.Send(pkg={pkg})");
                }

                int oldPos = pkg.GetPos();
                pkg.SetPos(0);
                int methodHash = pkg.ReadInt();
                if ((methodHash == "PeerInfo".GetStableHashCode() || methodHash == "RoutedRPC".GetStableHashCode() ||
                     methodHash == "ZDOData".GetStableHashCode()) && !finished)
                {
                    ZPackage newPkg = new(pkg.GetArray());
                    newPkg.SetPos(oldPos);
                    Package.Add(newPkg); // the original ZPackage gets reused, create a new one
                }
                else
                {
                    pkg.SetPos(oldPos);
                    Original.Send(pkg);
                }
            }
        }
    }
}
