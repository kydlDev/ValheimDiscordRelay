// AdminSettingsChannel.Part2.cs - more members of AdminSettingsChannel (class split: no class over 500 lines)

using System;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;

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
            if (peer == null || peer.m_uid == 0L || !KyAdmin.IsAdmin(peer.m_uid))
            {
                continue;
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, ValuesRpc, Pack(Entries));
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
                        $"AdminSettingsChannel.OnValues: returns - inputs (sender={sender}, package={package})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"AdminSettingsChannel.OnValues: returns - inputs (sender={sender}, package={package})");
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
