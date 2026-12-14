using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Server;

/// <summary>
///     Tag of an entry that only the server uses (a private webhook URL, a server notification switch): it is shown in
///     the KY hub only to whoever may change it (the host, single player, or an admin of the server). Read by name by
///     the hub's Settings page (member `Browsable`).
/// </summary>
internal sealed class AdminOnlyTag
{
    public bool? Browsable => AdminSettingsChannel.CanEdit;
}

/// <summary>
///     Binds the settings that only the server uses. They are never synced to players (ServerSync would send them to
///     everybody); see <see cref="AdminSettingsChannel" />.
/// </summary>
internal static class AdminOnly
{
    internal static ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, string description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"AdminOnly.Bind(section={section}, key={key}, defaultValue={defaultValue}, " +
                $"description={description})");
        }

        {
            ConfigEntry<T> bind = Bind(section, key, defaultValue, new ConfigDescription(description));
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"AdminOnly.Bind: returns {bind} (line 41)");
            }

            {
                ConfigEntry<T> bindResult = bind;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"AdminOnly.Bind: returns {bindResult} (line 44)");
                }

                return bindResult;
            }
        }
    }

    internal static ConfigEntry<T> Bind<T>(string section, string key, T defaultValue, ConfigDescription description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"AdminOnly.Bind(section={section}, key={key}, defaultValue={defaultValue}, " +
                $"description={description})");
        }

        var tagged = new ConfigDescription(description.Description, description.AcceptableValues, new AdminOnlyTag());
        ConfigEntry<T> entry = ModSettings.File.Bind(section, key, defaultValue, tagged);
        AdminSettingsChannel.Track(entry);
        {
            ConfigEntry<T> bind = entry;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"AdminOnly.Bind: returns {bind} (line 64)");
            }

            {
                ConfigEntry<T> bindResult = bind;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"AdminOnly.Bind: returns {bindResult} (line 67)");
                }

                return bindResult;
            }
        }
    }
}

/// <summary>
///     Lets an admin see and change, from the game, the settings that only the server uses. They are NOT synced to
///     everybody (a private webhook URL must not reach ordinary players): the server sends them only to players on its
///     adminlist.txt, and accepts a change only from such a player. On the host / in single player the entries are
///     simply edited in place. Three routed RPCs: Get (admin game -> server), Values (server -> admin game), Set (admin
///     game -> server).
/// </summary>
internal static class AdminSettingsChannel
{
    internal const string GetRpc = "ValheimDiscordRelay.AdminSettingsGet.v1";
    internal const string SetRpc = "ValheimDiscordRelay.AdminSettingsSet.v1";
    internal const string ValuesRpc = "ValheimDiscordRelay.AdminSettingsValues.v1";

    private const int ProtocolVersion = 1;
    private const int MaxEntries = 64;
    private const int MaxValueChars = 2048;

    private static readonly List<ConfigEntryBase> Entries = new();

    private static readonly HashSet<ConfigEntryBase>
        Dirty = new(); // changed outside this channel, waiting for the main thread

    private static ZRoutedRpc _registeredRpc;
    private static bool _subscribed;
    private static bool _applying;
    private static bool _asked;

    /// <summary>
    ///     May this game see and change the server-only settings? The host, single player and an admin of the server
    ///     may (ServerSync's own admin state).
    /// </summary>
    internal static bool CanEdit
    {
        get
        {
            try
            {
                return SyncedConfig.Sync.IsAdmin;
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"AdminSettingsChannel.68: caught {caught.GetType().FullName}: {caught.Message}");
                }

                return false;
            }
        }
    }

    private static bool IsServer => ZNet.instance != null && ZNet.instance.IsServer();

    /// <summary>The uid of the server this game is connected to (0 when there is none).</summary>
    private static long ServerUid()
    {
        ZNetPeer peer = ZNet.instance == null ? null : ZNet.instance.GetServerPeer();
        {
            long serverUid = peer == null ? 0L : peer.m_uid;
            if (RuleLog.IsOn())
            {
                ModLog.Every("AdminSettingsChannel.ServerUid:77", 2d,
                    $"AdminSettingsChannel.ServerUid: returns {serverUid} (line 134)");
            }

            {
                long serverUidResult = serverUid;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"AdminSettingsChannel.ServerUid: returns {serverUidResult} (line 137)");
                }

                return serverUidResult;
            }
        }
    }

    internal static void Track(ConfigEntryBase entry)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"AdminSettingsChannel.Track(entry={entry})");
        }

        Entries.Add(entry);
        if (!_subscribed)
        {
            _subscribed = true;
            ModSettings.File.SettingChanged += OnSettingChanged;
        }
    }

    // May come from the config file watcher thread: only note it, the main thread (Tick) sends.
    private static void OnSettingChanged(object sender, SettingChangedEventArgs e)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"AdminSettingsChannel.OnSettingChanged(sender={sender}, e={e})");
        }

        if (_applying || !Entries.Contains(e.ChangedSetting))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"AdminSettingsChannel.OnSettingChanged: returns (line 169) - inputs (sender={sender}, e={e})");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"AdminSettingsChannel.OnSettingChanged: returns (line 172) - inputs (sender={sender}, e={e})");
                }

                return;
            }
        }

        lock (Dirty)
        {
            Dirty.Add(e.ChangedSetting);
        }
    }

    /// <summary>
    ///     Called when a world / connection starts (Game.Start): registers the three RPCs of this connection and asks
    ///     again.
    /// </summary>
    internal static void Register()
    {
        ZRoutedRpc rpc = ZRoutedRpc.instance;
        _asked = false;
        if (rpc == null || rpc == _registeredRpc)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("AdminSettingsChannel.Register:109", 2d,
                    $"AdminSettingsChannel.Register: returns (line 194) - when rpc == null || rpc == _registeredRpc: " +
                    $"rpc={rpc}, _registeredRpc={_registeredRpc}");
            }

            return;
        }

        _registeredRpc = rpc;
        rpc.Register<ZPackage>(GetRpc, OnGet);
        rpc.Register<ZPackage>(SetRpc, OnSet);
        rpc.Register<ZPackage>(ValuesRpc, OnValues);
        ModLog.Verbose("AdminSettingsChannel: registered, " + Entries.Count + " server-only setting(s)");
    }

    /// <summary>
    ///     Main thread, every frame: sends what changed and, on an admin's game, asks the server for the values once.
    /// </summary>
    internal static void Tick()
    {
        try
        {
            if (_registeredRpc == null || ZRoutedRpc.instance != _registeredRpc || ZNet.instance == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("AdminSettingsChannel.Tick:124", 2d,
                        $"AdminSettingsChannel.Tick: returns (line 220) - when _registeredRpc == null || " +
                        $"ZRoutedRpc.instance != _registeredRpc || ZNet.instance: " +
                        $"_registeredRpc={_registeredRpc}, ZRoutedRpc.instance={ZRoutedRpc.instance}, " +
                        $"ZNet.instance={ZNet.instance}");
                }

                return;
            }

            List<ConfigEntryBase> changed = TakeDirty();
            if (IsServer)
            {
                if (changed.Count > 0)
                {
                    PushToAdmins();
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("AdminSettingsChannel.Tick:131", 2d,
                            $"AdminSettingsChannel.Tick: returns (line 241) - when IsServer: IsServer={IsServer}");
                    }

                    return;
                }
            }

            if (!_asked && CanEdit && !ZNet.instance.IsDedicated())
            {
                _asked = true;
                long server = ServerUid();
                if (server != 0L)
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(server, GetRpc, Header());
                }

                ModLog.Verbose($"AdminSettingsChannel: asked the server (peer {server}) for the server-only settings");
            }

            if (changed.Count > 0 && CanEdit)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ServerUid(), SetRpc, Pack(changed));
            }
        }
        catch (Exception ex)
        {
            ModLog.Error("AdminSettingsChannel: tick failed. " + ex);
        }
    }

    private static List<ConfigEntryBase> TakeDirty()
    {
        lock (Dirty)
        {
            var list = new List<ConfigEntryBase>(Dirty);
            Dirty.Clear();
            {
                List<ConfigEntryBase> takeDirty = list;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("AdminSettingsChannel.TakeDirty:158", 2d,
                        $"AdminSettingsChannel.TakeDirty: returns {takeDirty} (line 282)");
                }

                {
                    List<ConfigEntryBase> takeDirtyResult = takeDirty;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"AdminSettingsChannel.TakeDirty: returns {takeDirtyResult} (line 285)");
                    }

                    return takeDirtyResult;
                }
            }
        }
    }

    private static ZPackage Header()
    {
        var p = new ZPackage();
        p.Write(ProtocolVersion);
        {
            ZPackage header = p;
            if (RuleLog.IsOn())
            {
                ModLog.Every("AdminSettingsChannel.Header:167", 2d,
                    $"AdminSettingsChannel.Header: returns {header} (line 299)");
            }

            {
                ZPackage headerResult = header;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"AdminSettingsChannel.Header: returns {headerResult} (line 302)");
                }

                return headerResult;
            }
        }
    }

    private static ZPackage Pack(IList<ConfigEntryBase> entries)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AdminSettingsChannel.Pack", 2d, $"AdminSettingsChannel.Pack(entries={entries})");
        }

        ZPackage p = Header();
        p.Write(entries.Count);
        foreach (ConfigEntryBase e in entries)
        {
            p.Write(Id(e));
            p.Write(e.GetSerializedValue());
        }

        {
            ZPackage pack = p;
            if (RuleLog.IsOn())
            {
                ModLog.Every("AdminSettingsChannel.Pack:180", 2d,
                    $"AdminSettingsChannel.Pack: returns {pack} (line 326)");
            }

            {
                ZPackage packResult = pack;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"AdminSettingsChannel.Pack: returns {packResult} (line 329)");
                }

                return packResult;
            }
        }
    }

    private static string Id(ConfigEntryBase e)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"AdminSettingsChannel.Id(e={e})");
        }

        {
            string idResult = e.Definition.Section + "/" + e.Definition.Key;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"AdminSettingsChannel.Id: returns {idResult} (line 336)");
            }

            return idResult;
        }
    }

    // ---- server side
    // -----------------------------------------------------------------------------------------------------
    private static void OnGet(long sender, ZPackage package)
    {
        try
        {
            if (!IsServer || !AcceptsFrom(sender, package))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"AdminSettingsChannel.OnGet: returns (line 350) - inputs (sender={sender}, " +
                        $"package={package})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"AdminSettingsChannel.OnGet: returns (line 354) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            ZRoutedRpc.instance.InvokeRoutedRPC(sender, ValuesRpc, Pack(Entries));
        }
        catch (Exception ex)
        {
            ModLog.Error("AdminSettingsChannel: could not answer a request. " + ex);
        }
    }

    private static void OnSet(long sender, ZPackage package)
    {
        try
        {
            if (!IsServer || !AcceptsFrom(sender, package))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"AdminSettingsChannel.OnSet: returns (line 374) - inputs (sender={sender}, " +
                        $"package={package})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"AdminSettingsChannel.OnSet: returns (line 378) - inputs (sender={sender}, " +
                            $"package={package})");
                    }

                    return;
                }
            }

            int applied = Apply(package, "from admin " + sender);
            if (applied > 0)
            {
                PushToAdmins();
            }
        }
        catch (Exception ex)
        {
            ModLog.Error("AdminSettingsChannel: could not apply a change. " + ex);
        }
    }

    private static bool AcceptsFrom(long sender, ZPackage package)
    {
        ZNetPeer peer = ZNet.instance.GetPeer(sender);
        if (peer == null || !IsAdminPeer(peer))
        {
            ModLog.Warn("AdminSettingsChannel: refused a request from " + sender + " (not on the adminlist).");
            return false;
        }

        {
            bool acceptsFrom = package.ReadInt() == ProtocolVersion;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"AdminSettingsChannel.AcceptsFrom: returns {acceptsFrom} (line 406)");
            }

            {
                bool acceptsFromResult = acceptsFrom;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"AdminSettingsChannel.AcceptsFrom: returns {acceptsFromResult} (line 409)");
                }

                return acceptsFromResult;
            }
        }
    }

    private static void PushToAdmins()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AdminSettingsChannel.PushToAdmins", 2d,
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
            ModLog.Every("AdminSettingsChannel.IsAdminPeer", 2d, $"AdminSettingsChannel.IsAdminPeer(peer={peer})");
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
                    ModLog.Every("AdminSettingsChannel.IsAdminPeer:249", 2d,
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
                    ModLog.Every("AdminSettingsChannel.IsAdminPeer:250", 2d,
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
                    ModLog.Every("AdminSettingsChannel.IsAdminPeer:254", 2d,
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
