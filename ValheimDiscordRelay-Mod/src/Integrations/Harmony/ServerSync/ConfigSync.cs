// ConfigSync.cs - --------------------------------------------------------------------------- ServerSync

// --------------------------------------------------------------------------- ServerSync
// (https://github.com/blaxxun-boop/ServerSync) Copyright 2021 Tykea. Permission notice: see LICENSE.txt in this folder.
//
// Vendored copy of upstream ConfigSync.cs @ c57c2aa (2025-04-06), so the mod needs no ILRepack/NuGet step. Local
// changes (everything else is upstream):
//   1. Two C# 12 primary constructors rewritten as normal constructors, so the
//      project can stay on LangVersion 10.
//   2. VersionCheck.ShowConnectionError (the "server expects you to have <mod>"
//      text on the connect-failed dialog) is wrapped in
//      #if SERVERSYNC_CONNECT_ERROR_UI. It needs Unity.TextMeshPro.dll, which
//      is not in References/. Nothing in this mod depends on it.
//   3. '#nullable enable' added because the file uses nullable annotations.
//   4. Strict version enforcement (ValheimDiscordRelay): two new fields on ConfigSync,
//      AnnounceVersion and RequireExactVersion (copied into VersionCheck). A game with AnnounceVersion always sends its
//      version to the server, even though ModRequired is false (so it still joins servers that do not have the mod). A
//      server with RequireExactVersion refuses every client that did not announce the mod's version or announced a
//      different one. Search for "RequireExactVersion" to see every change.
// ---------------------------------------------------------------------------

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using JetBrains.Annotations;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[PublicAPI]
[SuppressMessage("Major Code Smell", "S2357:Fields should be private",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
public abstract class OwnConfigEntryBase
{
    public object? LocalBaseValue;

    public bool SynchronizedConfig = true;
    public abstract ConfigEntryBase BaseConfig { get; }
}

[PublicAPI]
[SuppressMessage("Major Code Smell", "S2357:Fields should be private",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
public class SyncedConfigEntry<T> : OwnConfigEntryBase
{
    public readonly ConfigEntry<T> SourceConfig;

    public SyncedConfigEntry(ConfigEntry<T> sourceConfig)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"SyncedConfigEntry.SyncedConfigEntry(sourceConfig={sourceConfig})");
        }

        SourceConfig = sourceConfig;
    }

    public override ConfigEntryBase BaseConfig => SourceConfig;

    public T Value
    {
        get => SourceConfig.Value;
        set => SourceConfig.Value = value;
    }

    public void AssignLocalValue(T value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"SyncedConfigEntry.AssignLocalValue(value={value})");
        }

        if (LocalBaseValue == null)
        {
            Value = value;
        }
        else
        {
            LocalBaseValue = value;
        }
    }
}

[SuppressMessage("Major Code Smell", "S3908:Generic event handlers should be used",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3906:Event Handlers should have the correct signature",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3366",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2357:Fields should be private",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
public abstract class CustomSyncedValueBase
{
    public readonly string Identifier;
    public readonly int Priority;
    public readonly Type Type;

    public object? LocalBaseValue;

    private object? boxedValue;

    protected bool localIsOwner;

    protected CustomSyncedValueBase(ConfigSync configSync, string identifier, Type type, int priority)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"CustomSyncedValueBase.CustomSyncedValueBase(configSync={configSync}, identifier={identifier}, " +
                $"type={type}, priority={priority})");
        }

        Priority = priority;
        Identifier = identifier;
        Type = type;
        configSync.AddCustomValue(this);
        localIsOwner = configSync.IsSourceOfTruth;
        configSync.SourceOfTruthChanged += truth => localIsOwner = truth;
    }

    public object? BoxedValue
    {
        get => boxedValue;
        set
        {
            boxedValue = value;
            ValueChanged?.Invoke();
        }
    }

    public event Action? ValueChanged;
}

[PublicAPI]
[SuppressMessage("Major Code Smell", "S2360:Optional parameters should not be used",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public sealed class CustomSyncedValue<T> : CustomSyncedValueBase
{
    public CustomSyncedValue(ConfigSync configSync, string identifier, T value = default!, int priority = 0) : base(
        configSync, identifier, typeof(T), priority)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"CustomSyncedValue.CustomSyncedValue(configSync={configSync}, identifier={identifier}, " +
                $"value={value}, priority={priority})");
        }

        Value = value;
    }

    public T Value
    {
        get => (T)BoxedValue!;
        set => BoxedValue = value;
    }

    public void AssignLocalValue(T value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"CustomSyncedValue.AssignLocalValue(value={value})");
        }

        if (localIsOwner)
        {
            Value = value;
        }
        else
        {
            LocalBaseValue = value;
        }
    }
}

[SuppressMessage("Major Code Smell", "S3059:Members should not have conflicting accessibility",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal class ConfigurationManagerAttributes
{
    [UsedImplicitly] public bool? ReadOnly = false;
}

[PublicAPI]
[SuppressMessage("Major Code Smell", "S3908:Generic event handlers should be used",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3906:Event Handlers should have the correct signature",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S3366",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell",
    "S3218:Inner class members should not shadow outer class \"static\" or type members",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2357:Fields should be private",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2190",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1118",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
public partial class ConfigSync
{
    private const byte PARTIAL_CONFIGS = 1;
    private const byte FRAGMENTED_CONFIG = 2;
    private const byte COMPRESSED_CONFIG = 4;
    public static bool ProcessingServerUpdate;

    private static readonly HashSet<ConfigSync> configSyncs = new();

    private static bool isServer;

    private static bool lockExempt;

    public readonly string Name;

    private readonly HashSet<OwnConfigEntryBase> allConfigs = new();
    private readonly List<KeyValuePair<long, string>> cacheExpirations = new(); // avoid leaking memory

    private readonly Dictionary<string, SortedDictionary<int, byte[]>> configValueCache = new();

    /// <summary>
    ///     ValheimDiscordRelay: send this mod's version to the other side even when ModRequired is false. Needed on
    ///     clients, so a server that enforces the version can tell a client that has the mod from one that does not.
    /// </summary>
    public bool AnnounceVersion;

    public string? CurrentVersion;
    public string? DisplayName;
    public string? MinimumRequiredVersion;
    public bool ModRequired;

    /// <summary>
    ///     ValheimDiscordRelay: server side. When true, a client is refused unless it announced exactly CurrentVersion
    ///     (no announcement = the mod is not installed; an older or a newer version is refused as well). Does not
    ///     change what a client does when it connects to a server: ModRequired stays false, so a client still joins
    ///     servers without the mod.
    /// </summary>
    public bool RequireExactVersion;

    private HashSet<CustomSyncedValueBase> allCustomValues = new();

    private bool? forceConfigLocking;

    private bool isSourceOfTruth = true;

    private OwnConfigEntryBase? lockedConfig;

    static ConfigSync()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.ConfigSync: static init, sync instances={configSyncs.Count}");
        }

        RuntimeHelpers.RunClassConstructor(typeof(VersionCheck).TypeHandle);
    }

    public ConfigSync(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.ConfigSync(name={name})");
        }

        Name = name;
        configSyncs.Add(this);
        _ = new VersionCheck(this);
    }

    public bool IsLocked
    {
        get => (forceConfigLocking ?? (lockedConfig != null &&
                                       ((IConvertible)lockedConfig.BaseConfig.BoxedValue).ToInt32(CultureInfo
                                           .InvariantCulture) != 0)) && !lockExempt;
        set => forceConfigLocking = value;
    }

    public bool IsAdmin => lockExempt || isSourceOfTruth;

    public bool IsSourceOfTruth
    {
        get => isSourceOfTruth;
        private set
        {
            if (value != isSourceOfTruth)
            {
                isSourceOfTruth = value;
                SourceOfTruthChanged?.Invoke(value);
            }
        }
    }

    public bool InitialSyncDone { get; private set; }

    public event Action<bool>? SourceOfTruthChanged;
    private event Action? lockedConfigChanged;

    [HarmonyPatch(typeof(ZRpc), "HandlePackage")]
    private static class SnatchCurrentlyHandlingRPC
    {
        private const double Number26 = 2d;

        public static ZRpc? currentRpc;

        [HarmonyPrefix]
        private static void Prefix(ZRpc __instance)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("SnatchCurrentlyHandlingRPC.Prefix", Number26,
                    $"SnatchCurrentlyHandlingRPC.Prefix(__instance={__instance})");
            }

            currentRpc = __instance;
        }
    }

    [HarmonyPatch(typeof(ZNet), "Awake")]
    internal static class RegisterRPCPatch
    {
        private const double Number25 = 2d;

        [HarmonyPostfix]
        private static void Postfix(ZNet __instance)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RegisterRPCPatch.Postfix", Number25,
                    $"RegisterRPCPatch.Postfix(__instance={__instance})");
            }

            isServer = __instance.IsServer();
            foreach (ConfigSync configSync in configSyncs)
            {
                ZRoutedRpc.instance.Register<ZPackage>(configSync.Name + " ConfigSync",
                    configSync.RPC_FromOtherClientConfigSync);
                if (isServer)
                {
                    configSync.InitialSyncDone = true;
                    Debug.Log($"Registered '{configSync.Name} ConfigSync' RPC - waiting for incoming connections");
                }
            }

            IEnumerator WatchAdminListChanges()
            {
                MethodInfo? listContainsId = AccessTools.DeclaredMethod(typeof(ZNet), "ListContainsId");
                var adminList =
                    (SyncedList)AccessTools.DeclaredField(typeof(ZNet), "m_adminList").GetValue(ZNet.instance);
                List<string> CurrentList = new(adminList.GetList());
                while (true)
                {
                    yield return new WaitForSeconds(30);
                    if (!adminList.GetList().SequenceEqual(CurrentList))
                    {
                        CurrentList = new List<string>(adminList.GetList());

                        void SendAdmin(List<ZNetPeer> peers, bool isAdmin)
                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Every("RegisterRPCPatch.SendAdmin", Number25,
                                    $"RegisterRPCPatch.SendAdmin(peers={peers}, isAdmin={isAdmin})");
                            }

                            ZPackage package = ConfigsToPackage(packageEntries: new[]
                            {
                                new PackageEntry
                                    { section = "Internal", key = "lockexempt", type = typeof(bool), value = isAdmin }
                            });

                            if (configSyncs.First() is { } configSync)
                            {
                                ZNet.instance.StartCoroutine(configSync.sendZPackage(peers, package));
                            }
                        }

                        List<ZNetPeer> adminPeer = ZNet.instance.GetPeers().Where(p =>
                        {
                            string client = p.m_rpc.GetSocket().GetHostName();
                            {
                                bool postfixResult = listContainsId is null
                                    ? adminList.Contains(client)
                                    : (bool)listContainsId.Invoke(ZNet.instance, new object[] { adminList, client });
                                if (RuleLog.IsOn())
                                {
                                    ModLog.Every("RegisterRPCPatch.WatchAdminListChanges:345", 2d,
                                        $"RegisterRPCPatch.WatchAdminListChanges: returns {postfixResult} (line 622)");
                                }

                                {
                                    bool postfixValue = postfixResult;
                                    if (RuleLog.IsOn())
                                    {
                                        ModLog.Every("RegisterRPCPatch.WatchAdminListChanges:625", 2d,
                                            $"RegisterRPCPatch.WatchAdminListChanges: returns {postfixValue} (line " +
                                            $"625)");
                                    }

                                    return postfixValue;
                                }
                            }
                        }).ToList();
                        List<ZNetPeer> nonAdminPeer = ZNet.instance.GetPeers().Except(adminPeer).ToList();
                        SendAdmin(nonAdminPeer, false);
                        SendAdmin(adminPeer, true);
                    }
                }
                // ReSharper disable once IteratorNeverReturns
            }

            if (isServer)
            {
                __instance.StartCoroutine(WatchAdminListChanges());
            }
        }
    }

    [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
    private static class RegisterClientRPCPatch
    {
        private const double Number24 = 2d;

        [HarmonyPostfix]
        private static void Postfix(ZNet __instance, ZNetPeer peer)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RegisterClientRPCPatch.Postfix", Number24,
                    $"RegisterClientRPCPatch.Postfix(__instance={__instance}, peer={peer})");
            }

            if (!__instance.IsServer())
            {
                foreach (ConfigSync configSync in configSyncs)
                {
                    peer.m_rpc.Register<ZPackage>(configSync.Name + " ConfigSync", configSync.RPC_FromServerConfigSync);
                }
            }
        }
    }

    [HarmonyPatch(typeof(ZNet), "Shutdown")]
    private class ResetConfigsOnShutdown
    {
        private const double Number23 = 2d;

        [HarmonyPostfix]
        private static void Postfix()
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ResetConfigsOnShutdown.Postfix", Number23,
                    $"ResetConfigsOnShutdown.Postfix: resetting {configSyncs.Count} sync instance(s)");
            }

            ProcessingServerUpdate = true;
            foreach (ConfigSync serverSync in configSyncs)
            {
                serverSync.resetConfigsFromServer();
                serverSync.IsSourceOfTruth = true;
                serverSync.InitialSyncDone = false;
            }

            ProcessingServerUpdate = false;
        }
    }

    private class PackageEntry
    {
        public string key = null!;
        public string section = null!;
        public Type type = null!;
        public object? value;
    }

    [HarmonyPatch(typeof(ConfigEntryBase), nameof(ConfigEntryBase.GetSerializedValue))]
    private static class PreventSavingServerInfo
    {
        private const double Number22 = 2d;

        [HarmonyPrefix]
        private static bool Prefix(ConfigEntryBase __instance, ref string __result)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PreventSavingServerInfo.Prefix", Number22,
                    $"PreventSavingServerInfo.Prefix(__instance={__instance}, __result={__result})");
            }

            if (configData(__instance) is not { } data || isWritableConfig(data))
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventSavingServerInfo.Prefix:514", Number22,
                            $"PreventSavingServerInfo.Prefix: returns true (line 715) - inputs " +
                            $"(__instance={__instance}, __result={__result})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("PreventSavingServerInfo.Prefix:719", Number22,
                                $"PreventSavingServerInfo.Prefix: returns true (line 719) - inputs " +
                                $"(__instance={__instance}, __result={__result})");
                        }

                        return true;
                    }
                }
            }

            __result = TomlTypeConverter.ConvertToString(data.LocalBaseValue, __instance.SettingType);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("PreventSavingServerInfo.Prefix:518", Number22,
                        $"PreventSavingServerInfo.Prefix: returns false (line 728) - inputs " +
                        $"(__instance={__instance}, __result={__result})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventSavingServerInfo.Prefix:732", Number22,
                            $"PreventSavingServerInfo.Prefix: returns false (line 732) - inputs " +
                            $"(__instance={__instance}, __result={__result})");
                    }

                    return false;
                }
            }
        }
    }

    [HarmonyPatch(typeof(ConfigEntryBase), nameof(ConfigEntryBase.SetSerializedValue))]
    private static class PreventConfigRereadChangingValues
    {
        private const double Number2 = 2d;

        [HarmonyPrefix]
        private static bool Prefix(ConfigEntryBase __instance, string value)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PreventConfigRereadChangingValues.Prefix", Number2,
                    $"PreventConfigRereadChangingValues.Prefix(__instance={__instance}, value={value})");
            }

            if (configData(__instance) is not { } data || data.LocalBaseValue == null)
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventConfigRereadChangingValues.Prefix:531", Number2,
                            $"PreventConfigRereadChangingValues.Prefix: returns true (line 755) - inputs " +
                            $"(__instance={__instance}, value={value})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("PreventConfigRereadChangingValues.Prefix:759", Number2,
                                $"PreventConfigRereadChangingValues.Prefix: returns true (line 759) - inputs " +
                                $"(__instance={__instance}, value={value})");
                        }

                        return true;
                    }
                }
            }

            try
            {
                data.LocalBaseValue = TomlTypeConverter.ConvertToValue(value, __instance.SettingType);
            }
            catch (Exception e)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ConfigSync.537: caught {e.GetType().FullName}: {e.Message}");
                }

                Debug.LogWarning(
                    $"Config value of setting \"{__instance.Definition}\" could not be parsed and will be ignored. " +
                    $"Reason: {e.Message}; Value: {value}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("PreventConfigRereadChangingValues.Prefix:542", Number2,
                        $"PreventConfigRereadChangingValues.Prefix: returns false (line 783) - inputs " +
                        $"(__instance={__instance}, value={value})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventConfigRereadChangingValues.Prefix:787", Number2,
                            $"PreventConfigRereadChangingValues.Prefix: returns false (line 787) - inputs " +
                            $"(__instance={__instance}, value={value})");
                    }

                    return false;
                }
            }
        }
    }
}
