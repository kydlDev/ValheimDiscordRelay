// AdminSettingsChannel.Part2.cs - more members of AdminSettingsChannel (class split: no class over 500 lines)

using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Server;

internal static partial class AdminSettingsChannel
{
    private const double LogSeconds = 2d;

    private static void PushToAdmins()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AdminSettingsChannel.PushToAdmins", LogSeconds,
                $"AdminSettingsChannel.PushToAdmins: " +
                $"peers={(ZNet.instance != null ? ZNet.instance.GetPeers().Count : -1)}");
        }

        foreach (ZNetPeer peer in ZNet.instance.GetPeers())
        {
            if (peer == null || peer.m_uid == 0L || !IsAdminPeer(peer))
            {
                continue;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, ValuesRpc, Pack(Entries));
        }
    }

    // The same adminlist.txt test ServerSync uses for its own admin flag.
    private static bool IsAdminPeer(ZNetPeer peer)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AdminSettingsChannel.IsAdminPeer", LogSeconds, $"AdminSettingsChannel.IsAdminPeer(peer=" +
                                                                         $"{peer})");
        }

        try
        {
            ZNet znet = ZNet.instance;
            object list = AccessTools.Field(typeof(ZNet), "m_adminList").GetValue(znet);
            string host = peer.m_rpc.GetSocket().GetHostName();
            MethodInfo contains = AccessTools.Method(typeof(ZNet), "ListContainsId");
            if (contains != null)
            {
                bool isAdminPeer = (bool)contains.Invoke(znet, new[] { list, host });
                if (RuleLog.IsOn())
                {
                    ModLog.Every("AdminSettingsChannel.IsAdminPeer:249", LogSeconds,
                        $"AdminSettingsChannel.IsAdminPeer: returns {isAdminPeer} (line 453)");
                }

                {
                    bool isAdminPeerValue = isAdminPeer;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"AdminSettingsChannel.IsAdminPeer: returns {isAdminPeerValue} (line 456)");
                    }

                    return isAdminPeerValue;
                }
            }

            {
                bool isAdminPeerResult =
                    (bool)AccessTools.Method(list.GetType(), "Contains").Invoke(list, new object[] { host });
                if (RuleLog.IsOn())
                {
                    ModLog.Every("AdminSettingsChannel.IsAdminPeer:250", LogSeconds,
                        $"AdminSettingsChannel.IsAdminPeer: returns {isAdminPeerResult} (line 465)");
                }

                {
                    bool isAdminPeer2 = isAdminPeerResult;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"AdminSettingsChannel.IsAdminPeer: returns {isAdminPeer2} (line 468)");
                    }

                    return isAdminPeer2;
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"AdminSettingsChannel.249: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("AdminSettingsChannel.IsAdminPeer:254", LogSeconds,
                        $"AdminSettingsChannel.IsAdminPeer: returns false (line 482) - inputs (peer={peer})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"AdminSettingsChannel.IsAdminPeer: returns false (line 485) - inputs (peer={peer})");
                    }

                    return false;
                }
            }
        }
    }

    // ---- admin's game
    // ----------------------------------------------------------------------------------------------------
    private static void OnValues(long sender, ZPackage package)
    {
        try
        {
            if (IsServer || sender != ServerUid() || package.ReadInt() != ProtocolVersion)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"AdminSettingsChannel.OnValues: returns (line 501) - inputs (sender={sender}, " +
                        $"package={package})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"AdminSettingsChannel.OnValues: returns (line 505) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            Apply(package, "from the server");
        }
        catch (Exception ex)
        {
            ModLog.Error("AdminSettingsChannel: could not read the server's values. " + ex);
        }
    }

    // ---- both
    // ------------------------------------------------------------------------------------------------------------
    private static int Apply(ZPackage package, string source)
    {
        int count = package.ReadInt();
        if (count < 0 || count > MaxEntries)
        {
            ModLog.Warn("AdminSettingsChannel: bad entry count " + count + " " + source);
            return 0;
        }

        int applied = 0;
        _applying = true;
        try
        {
            for (int i = 0; i < count; i++)
            {
                string id = package.ReadString();
                string value = package.ReadString();
                ConfigEntryBase entry = Entries.Find(e => Id(e) == id);
                if (entry == null || value == null || value.Length > MaxValueChars)
                {
                    continue;
                }

                if (entry.GetSerializedValue() == value)
                {
                    continue;
                }

                entry.SetSerializedValue(value);
                applied++;
            }
        }
        finally
        {
            _applying = false;
        }

        ModLog.Verbose("AdminSettingsChannel: " + applied + " setting(s) changed " + source);
        return applied;
    }
}
