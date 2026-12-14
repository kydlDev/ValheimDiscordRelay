// ConfigSync.Distribution.cs - Config Sync

#nullable enable

using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Linq;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using CompressionLevel = System.IO.Compression.CompressionLevel;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

public partial class ConfigSync
{
    private const double Number2 = 2d;

    private static long packageCounter;

    private IEnumerator<bool> distributeConfigToPeers(ZNetPeer peer, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.distributeConfigToPeers(peer={peer}, package={package})");
        }

        if (ZRoutedRpc.instance is not { } rpc)
        {
            yield break;
        }

        const int packageSliceSize = 250000;
        const int maximumSendQueueSize = 20000;

        IEnumerable<bool> waitForQueue()
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ConfigSync.waitForQueue", Number2,
                    $"ConfigSync.waitForQueue: send queue {peer.m_socket.GetSendQueueSize()} " +
                    $"(limit {maximumSendQueueSize})");
            }

            float timeout = Time.time + 30;
            while (peer.m_socket.GetSendQueueSize() > maximumSendQueueSize)
            {
                if (Time.time > timeout)
                {
                    Debug.Log($"Disconnecting {peer.m_uid} after 30 seconds config sending timeout");
                    peer.m_rpc.Invoke("Error", ZNet.ConnectionStatus.ErrorConnectFailed);
                    ZNet.instance.Disconnect(peer);
                    yield break;
                }

                yield return false;
            }
        }

        void SendPackage(ZPackage pkg)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.SendPackage(pkg={pkg})");
            }

            string method = Name + " ConfigSync";
            if (isServer)
            {
                peer.m_rpc.Invoke(method, pkg);
            }
            else
            {
                rpc.InvokeRoutedRPC(peer.m_server ? 0 : peer.m_uid, method, pkg);
            }
        }

        if (package.GetArray() is { LongLength: > packageSliceSize } data)
        {
            int fragments = (int)(1 + (data.LongLength - 1) / packageSliceSize);
            long packageIdentifier = ++packageCounter;
            for (int fragment = 0; fragment < fragments; ++fragment)
            {
                foreach (bool wait in waitForQueue())
                {
                    yield return wait;
                }

                if (!peer.m_socket.IsConnected())
                {
                    yield break;
                }

                ZPackage fragmentedPackage = new();
                fragmentedPackage.Write(FRAGMENTED_CONFIG);
                fragmentedPackage.Write(packageIdentifier);
                fragmentedPackage.Write(fragment);
                fragmentedPackage.Write(fragments);
                fragmentedPackage.Write(data.Skip(packageSliceSize * fragment).Take(packageSliceSize).ToArray());
                SendPackage(fragmentedPackage);

                if (fragment != fragments - 1)
                {
                    yield return true;
                }
            }
        }
        else
        {
            foreach (bool wait in waitForQueue())
            {
                yield return wait;
            }

            SendPackage(package);
        }
    }

    private IEnumerator sendZPackage(long target, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.sendZPackage(target={target}, package={package})");
        }

        if (!ZNet.instance)
        {
            {
                IEnumerator<object> sendZPackageResult = Enumerable.Empty<object>().GetEnumerator();
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.sendZPackage: returns {sendZPackageResult} (line 131)");
                }

                {
                    IEnumerator<object> sendZPackage2 = sendZPackageResult;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"ConfigSync.sendZPackage: returns {sendZPackage2} (line 134)");
                    }

                    return sendZPackage2;
                }
            }
        }

        var peers = (List<ZNetPeer>)AccessTools.DeclaredField(typeof(ZRoutedRpc), "m_peers")
            .GetValue(ZRoutedRpc.instance);
        if (target != ZRoutedRpc.Everybody)
        {
            peers = peers.Where(p => p.m_uid == target).ToList();
        }

        {
            IEnumerator sendZPackageValue = sendZPackage(peers, package);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.sendZPackage: returns {sendZPackageValue} (line 149)");
            }

            {
                IEnumerator sendZPackage3 = sendZPackageValue;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.sendZPackage: returns {sendZPackage3} (line 152)");
                }

                return sendZPackage3;
            }
        }
    }

    private IEnumerator sendZPackage(List<ZNetPeer> peers, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.sendZPackage(peers={peers}, package={package})");
        }

        if (!ZNet.instance)
        {
            yield break;
        }

        const int compressMinSize = 10000;

        if (package.GetArray() is { LongLength: > compressMinSize } rawData)
        {
            ZPackage compressedPackage = new();
            compressedPackage.Write(COMPRESSED_CONFIG);
            MemoryStream output = new();
            using (DeflateStream deflateStream = new(output, CompressionLevel.Optimal))
            {
                deflateStream.Write(rawData, 0, rawData.Length);
            }

            compressedPackage.Write(output.ToArray());
            package = compressedPackage;
        }

        var writers = peers.Where(peer => peer.IsReady()).Select(p => distributeConfigToPeers(p, package)).ToList();
        writers.RemoveAll(writer => !writer.MoveNext());
        while (writers.Count > 0)
        {
            yield return null;
            writers.RemoveAll(writer => !writer.MoveNext());
        }
    }
}
