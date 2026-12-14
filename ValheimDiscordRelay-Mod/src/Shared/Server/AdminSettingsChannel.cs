// AdminSettingsChannel.cs - Tag of an entry that only the server uses (a private webhook URL, a server ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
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
    internal bool? Browsable => AdminSettingsChannel.CanEdit;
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
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class AdminSettingsChannel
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
                ModLog.Every("AdminSettingsChannel.ServerUid:77", Number2,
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
                ModLog.Every("AdminSettingsChannel.Register:109", Number2,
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
                    ModLog.Every("AdminSettingsChannel.Tick:124", Number2,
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
                        ModLog.Every("AdminSettingsChannel.Tick:131", Number2,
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
                    ModLog.Every("AdminSettingsChannel.TakeDirty:158", Number2,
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
                ModLog.Every("AdminSettingsChannel.Header:167", Number2,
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
            ModLog.Every("AdminSettingsChannel.Pack", Number2, $"AdminSettingsChannel.Pack(entries={entries})");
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
                ModLog.Every("AdminSettingsChannel.Pack:180", Number2,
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
}
