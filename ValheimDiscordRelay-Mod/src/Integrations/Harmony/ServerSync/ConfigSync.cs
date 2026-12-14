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
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using JetBrains.Annotations;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[PublicAPI]
public abstract class OwnConfigEntryBase
{
    public object? LocalBaseValue;

    public bool SynchronizedConfig = true;
    public abstract ConfigEntryBase BaseConfig { get; }
}

[PublicAPI]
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

internal class ConfigurationManagerAttributes
{
    [UsedImplicitly] public bool? ReadOnly = false;
}

[PublicAPI]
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

    public SyncedConfigEntry<T> AddConfigEntry<T>(ConfigEntry<T> configEntry)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.AddConfigEntry(configEntry={configEntry})");
        }

        if (configData(configEntry) is not SyncedConfigEntry<T> syncedEntry)
        {
            syncedEntry = new SyncedConfigEntry<T>(configEntry);
            AccessTools.DeclaredField(typeof(ConfigDescription), "<Tags>k__BackingField").SetValue(
                configEntry.Description,
                new object[] { new ConfigurationManagerAttributes() }
                    .Concat(configEntry.Description.Tags ?? Array.Empty<object>()).Concat(new[] { syncedEntry })
                    .ToArray());
            configEntry.SettingChanged += (_, _) =>
            {
                if (!ProcessingServerUpdate && syncedEntry.SynchronizedConfig)
                {
                    Broadcast(ZRoutedRpc.Everybody, configEntry);
                }
            };
            allConfigs.Add(syncedEntry);
        }

        {
            SyncedConfigEntry<T> addConfigEntry = syncedEntry;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.AddConfigEntry: returns {addConfigEntry} (line 304)");
            }

            {
                SyncedConfigEntry<T> addConfigEntryResult = addConfigEntry;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.AddConfigEntry: returns {addConfigEntryResult} (line 307)");
                }

                return addConfigEntryResult;
            }
        }
    }

    public SyncedConfigEntry<T> AddLockingConfigEntry<T>(ConfigEntry<T> lockingConfig) where T : IConvertible
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.AddLockingConfigEntry(lockingConfig={lockingConfig})");
        }

        if (lockedConfig != null)
        {
            throw new Exception("Cannot initialize locking ConfigEntry twice");
        }

        lockedConfig = AddConfigEntry(lockingConfig);
        lockingConfig.SettingChanged += (_, _) => lockedConfigChanged?.Invoke();

        {
            var addLockingConfigEntry = (SyncedConfigEntry<T>)lockedConfig;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.AddLockingConfigEntry: returns {addLockingConfigEntry} (line 330)");
            }

            {
                SyncedConfigEntry<T> addLockingConfigEntryResult = addLockingConfigEntry;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ConfigSync.AddLockingConfigEntry: returns {addLockingConfigEntryResult} (line 333)");
                }

                return addLockingConfigEntryResult;
            }
        }
    }

    internal void AddCustomValue(CustomSyncedValueBase customValue)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.AddCustomValue(customValue={customValue})");
        }

        if (allCustomValues.Select(v => v.Identifier).Concat(new[] { "serverversion" })
            .Contains(customValue.Identifier))
        {
            throw new Exception(
                "Cannot have multiple settings with the same name or with a reserved name (serverversion)");
        }

        allCustomValues.Add(customValue);
        allCustomValues = new HashSet<CustomSyncedValueBase>(allCustomValues.OrderByDescending(v => v.Priority));
        customValue.ValueChanged += () =>
        {
            if (!ProcessingServerUpdate)
            {
                Broadcast(ZRoutedRpc.Everybody, customValue);
            }
        };
    }

    private static bool isWritableConfig(OwnConfigEntryBase config)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ResetConfigsOnShutdown.isWritableConfig(config={config})");
        }

        if (configSyncs.FirstOrDefault(cs => cs.allConfigs.Contains(config)) is not { } configSync)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ResetConfigsOnShutdown.isWritableConfig: returns true (line 375) - inputs (config={config})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.isWritableConfig: returns true (line 378) - inputs (config={config})");
                    }

                    return true;
                }
            }
        }

        {
            bool isWritableConfigResult = configSync.IsSourceOfTruth || !config.SynchronizedConfig ||
                                          config.LocalBaseValue == null || (!configSync.IsLocked &&
                                                                            (config != configSync.lockedConfig ||
                                                                             lockExempt));
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ResetConfigsOnShutdown.isWritableConfig: returns {isWritableConfigResult} (line 389)");
            }

            {
                bool isWritableConfigValue = isWritableConfigResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.isWritableConfig: returns {isWritableConfigValue} (line 392)");
                }

                return isWritableConfigValue;
            }
        }
    }

    private void serverLockedSettingChanged()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.serverLockedSettingChanged: sync '{Name}'");
        }

        foreach (OwnConfigEntryBase configEntryBase in allConfigs)
        {
            configAttribute<ConfigurationManagerAttributes>(configEntryBase.BaseConfig).ReadOnly =
                !isWritableConfig(configEntryBase);
        }
    }

    private void resetConfigsFromServer()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.resetConfigsFromServer: sync '{Name}'");
        }

        ConfigFile? configFile = null;
        bool originalSaveOnConfigSet = false;
        foreach (OwnConfigEntryBase config in allConfigs.Where(config => config.LocalBaseValue != null))
        {
            if (configFile is null)
            {
                configFile = config.BaseConfig.ConfigFile;
                originalSaveOnConfigSet = configFile.SaveOnConfigSet;
                configFile.SaveOnConfigSet = false;
            }

            config.BaseConfig.BoxedValue = config.LocalBaseValue;
            config.LocalBaseValue = null;
        }

        if (configFile is not null)
        {
            configFile.SaveOnConfigSet = originalSaveOnConfigSet;
        }

        foreach (CustomSyncedValueBase config in allCustomValues.Where(config => config.LocalBaseValue != null))
        {
            config.BoxedValue = config.LocalBaseValue;
            config.LocalBaseValue = null;
        }

        lockedConfigChanged -= serverLockedSettingChanged;
        serverLockedSettingChanged();
    }

    private void Broadcast(long target, params ConfigEntryBase[] configs)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PackageEntry.Broadcast(target={target})");
        }

        if (!IsLocked || isServer)
        {
            ZPackage package = ConfigsToPackage(configs);
            ZNet.instance?.StartCoroutine(sendZPackage(target, package));
        }
    }

    private void Broadcast(long target, params CustomSyncedValueBase[] customValues)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PackageEntry.Broadcast(target={target})");
        }

        if (!IsLocked || isServer)
        {
            ZPackage package = ConfigsToPackage(customValues: customValues);
            ZNet.instance?.StartCoroutine(sendZPackage(target, package));
        }
    }

    private static OwnConfigEntryBase? configData(ConfigEntryBase config)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PackageEntry.configData(config={config})");
        }

        {
            OwnConfigEntryBase? configDataResult =
                config.Description.Tags?.OfType<OwnConfigEntryBase>().SingleOrDefault();
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"PackageEntry.configData: returns {configDataResult} (line 487)");
            }

            {
                OwnConfigEntryBase? configDataValue = configDataResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.configData: returns {configDataValue} (line 490)");
                }

                return configDataValue;
            }
        }
    }

    public static SyncedConfigEntry<T>? ConfigData<T>(ConfigEntry<T> config)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PackageEntry.ConfigData(config={config})");
        }

        {
            SyncedConfigEntry<T>? configDataResult =
                config.Description.Tags?.OfType<SyncedConfigEntry<T>>().SingleOrDefault();
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"PackageEntry.ConfigData: returns {configDataResult} (line 506)");
            }

            {
                SyncedConfigEntry<T>? configDataValue = configDataResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.ConfigData: returns {configDataValue} (line 509)");
                }

                return configDataValue;
            }
        }
    }

    private static T configAttribute<T>(ConfigEntryBase config)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PackageEntry.configAttribute(config={config})");
        }

        {
            T configAttributeResult = config.Description.Tags.OfType<T>().First();
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"PackageEntry.configAttribute: returns {configAttributeResult} (line 524)");
            }

            {
                T configAttributeValue = configAttributeResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.configAttribute: returns {configAttributeValue} (line 527)");
                }

                return configAttributeValue;
            }
        }
    }

    private static Type configType(ConfigEntryBase config)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.configType(config={config})");
        }

        {
            Type configTypeResult = configType(config.SettingType);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.configType: returns {configTypeResult} (line 534)");
            }

            return configTypeResult;
        }
    }

    private static Type configType(Type type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.configType(type={type})");
        }

        {
            Type configTypeResult = type.IsEnum ? Enum.GetUnderlyingType(type) : type;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.configType: returns {configTypeResult} (line 540)");
            }

            return configTypeResult;
        }
    }

    [HarmonyPatch(typeof(ZRpc), "HandlePackage")]
    private static class SnatchCurrentlyHandlingRPC
    {
        public static ZRpc? currentRpc;

        [HarmonyPrefix]
        private static void Prefix(ZRpc __instance)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("SnatchCurrentlyHandlingRPC.Prefix", 2d,
                    $"SnatchCurrentlyHandlingRPC.Prefix(__instance={__instance})");
            }

            currentRpc = __instance;
        }
    }

    [HarmonyPatch(typeof(ZNet), "Awake")]
    internal static class RegisterRPCPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ZNet __instance)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RegisterRPCPatch.Postfix", 2d, $"RegisterRPCPatch.Postfix(__instance={__instance})");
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
                                ModLog.Every("RegisterRPCPatch.SendAdmin", 2d,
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
        [HarmonyPostfix]
        private static void Postfix(ZNet __instance, ZNetPeer peer)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RegisterClientRPCPatch.Postfix", 2d,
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
        [HarmonyPostfix]
        private static void Postfix()
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ResetConfigsOnShutdown.Postfix", 2d,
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
        [HarmonyPrefix]
        private static bool Prefix(ConfigEntryBase __instance, ref string __result)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PreventSavingServerInfo.Prefix", 2d,
                    $"PreventSavingServerInfo.Prefix(__instance={__instance}, __result={__result})");
            }

            if (configData(__instance) is not { } data || isWritableConfig(data))
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventSavingServerInfo.Prefix:514", 2d,
                            $"PreventSavingServerInfo.Prefix: returns true (line 715) - inputs " +
                            $"(__instance={__instance}, __result={__result})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("PreventSavingServerInfo.Prefix:719", 2d,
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
                    ModLog.Every("PreventSavingServerInfo.Prefix:518", 2d,
                        $"PreventSavingServerInfo.Prefix: returns false (line 728) - inputs " +
                        $"(__instance={__instance}, __result={__result})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventSavingServerInfo.Prefix:732", 2d,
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
        [HarmonyPrefix]
        private static bool Prefix(ConfigEntryBase __instance, string value)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PreventConfigRereadChangingValues.Prefix", 2d,
                    $"PreventConfigRereadChangingValues.Prefix(__instance={__instance}, value={value})");
            }

            if (configData(__instance) is not { } data || data.LocalBaseValue == null)
            {
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventConfigRereadChangingValues.Prefix:531", 2d,
                            $"PreventConfigRereadChangingValues.Prefix: returns true (line 755) - inputs " +
                            $"(__instance={__instance}, value={value})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("PreventConfigRereadChangingValues.Prefix:759", 2d,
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
                    ModLog.Every("PreventConfigRereadChangingValues.Prefix:542", 2d,
                        $"PreventConfigRereadChangingValues.Prefix: returns false (line 783) - inputs " +
                        $"(__instance={__instance}, value={value})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("PreventConfigRereadChangingValues.Prefix:787", 2d,
                            $"PreventConfigRereadChangingValues.Prefix: returns false (line 787) - inputs " +
                            $"(__instance={__instance}, value={value})");
                    }

                    return false;
                }
            }
        }
    }
}

[PublicAPI]
[HarmonyPatch]
public class VersionCheck
{
    private static readonly HashSet<VersionCheck> versionChecks = new();
    private static readonly Dictionary<string, string> notProcessedNames = new();

    public string Name;

    private string? displayName;

    public string DisplayName
    {
        get => displayName ?? Name;
        set => displayName = value;
    }

    private string? currentVersion;

    public string CurrentVersion
    {
        get => currentVersion ?? "0.0.0";
        set => currentVersion = value;
    }

    private string? minimumRequiredVersion;

    public string MinimumRequiredVersion
    {
        get => minimumRequiredVersion ?? (ModRequired ? CurrentVersion : "0.0.0");
        set => minimumRequiredVersion = value;
    }

    public bool ModRequired = true;

    // ValheimDiscordRelay: see ConfigSync.AnnounceVersion / ConfigSync.RequireExactVersion.
    public bool AnnounceVersion;
    public bool RequireExactVersion;

    private string? ReceivedCurrentVersion;

    private string? ReceivedMinimumRequiredVersion;

    // Tracks which clients have passed the version check (only for servers).
    private readonly List<ZRpc> ValidatedClients = new();

    // ValheimDiscordRelay: the version each client announced (only for servers), so a refusal is logged with the right
    // version.
    private readonly Dictionary<ZRpc, string> ClientVersions = new();

    // Optional backing field to use ConfigSync values (will override other fields).
    private ConfigSync? ConfigSync;

    private static void PatchServerSync()
    {
        int alreadyPatched = PatchProcessor.GetPatchInfo(AccessTools.DeclaredMethod(typeof(ZNet), "Awake"))?.Postfixes
            .Count(p => p.PatchMethod.DeclaringType == typeof(ConfigSync.RegisterRPCPatch)) ?? 0;
        if (alreadyPatched > 0)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"VersionCheck.PatchServerSync: returns (line 856) - the ServerSync patch is already applied " +
                        $"({alreadyPatched} postfix(es))");
                }

                return;
            }
        }

        HarmonyLib.Harmony harmony = new("org.bepinex.helpers.ServerSync");
        foreach (Type type in typeof(ConfigSync).GetNestedTypes(BindingFlags.NonPublic)
                     .Concat(new[] { typeof(VersionCheck) }).Where(t => t.IsClass))
        {
            harmony.PatchAll(type);
        }
    }

    static VersionCheck()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.VersionCheck: static init, version checks={versionChecks.Count}");
        }

        typeof(ThreadingHelper).GetMethod("StartSyncInvoke")!.Invoke(ThreadingHelper.Instance,
            new object[] { (Action)PatchServerSync });
    }

    public VersionCheck(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.VersionCheck(name={name})");
        }

        Name = name;
        ModRequired = true;
        versionChecks.Add(this);
    }

    public VersionCheck(ConfigSync configSync)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.VersionCheck(configSync={configSync})");
        }

        ConfigSync = configSync;
        Name = ConfigSync.Name;
        versionChecks.Add(this);
    }

    public void Initialize()
    {
        ReceivedCurrentVersion = null;
        ReceivedMinimumRequiredVersion = null;
        if (ConfigSync == null)
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"VersionCheck.Initialize: returns (line 917) - when ConfigSync == null: " +
                        $"ConfigSync={ConfigSync}");
                }

                return;
            }
        }

        Name = ConfigSync.Name;
        DisplayName = ConfigSync.DisplayName!;
        CurrentVersion = ConfigSync.CurrentVersion!;
        MinimumRequiredVersion = ConfigSync.MinimumRequiredVersion!;
        ModRequired = ConfigSync.ModRequired;
        AnnounceVersion = ConfigSync.AnnounceVersion;
        RequireExactVersion = ConfigSync.RequireExactVersion;
    }

    /// <summary>
    ///     ValheimDiscordRelay: for a server that has RequireExactVersion on, the announced version must be exactly
    ///     ours (compared as text, so a malformed version can never throw here). Otherwise the normal minimum-version
    ///     rule.
    /// </summary>
    private bool IsClientAccepted(ZRpc? rpc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.IsClientAccepted(rpc={rpc})");
        }

        if (RequireExactVersion)
        {
            {
                bool isClientAccepted = rpc != null && ClientVersions.TryGetValue(rpc, out string? announced) &&
                                        string.Equals(announced, CurrentVersion, StringComparison.Ordinal);
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.IsClientAccepted: returns {isClientAccepted} (line 953)");
                }

                {
                    bool isClientAcceptedResult = isClientAccepted;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"VersionCheck.IsClientAccepted: returns {isClientAcceptedResult} (line 956)");
                    }

                    return isClientAcceptedResult;
                }
            }
        }

        {
            bool isVersionOk = IsVersionOk();
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"VersionCheck.IsClientAccepted: returns {isVersionOk} (line 964)");
            }

            {
                bool isClientAcceptedValue = isVersionOk;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.IsClientAccepted: returns {isClientAcceptedValue} (line 967)");
                }

                return isClientAcceptedValue;
            }
        }
    }

    [SuppressMessage("ReSharper", "RedundantNameQualifier")]
    private bool IsVersionOk()
    {
        if (ReceivedMinimumRequiredVersion == null || ReceivedCurrentVersion == null)
        {
            {
                bool isVersionOk = !ModRequired;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.IsVersionOk: returns {isVersionOk} (line 980)");
                }

                {
                    bool isVersionOkValue = isVersionOk;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"VersionCheck.IsVersionOk: returns {isVersionOkValue} (line 983)");
                    }

                    return isVersionOkValue;
                }
            }
        }

        bool myVersionOk = new System.Version(CurrentVersion) >= new System.Version(ReceivedMinimumRequiredVersion);
        bool otherVersionOk = new System.Version(ReceivedCurrentVersion) >= new System.Version(MinimumRequiredVersion);
        {
            bool isVersionOkResult = myVersionOk && otherVersionOk;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"VersionCheck.IsVersionOk: returns {isVersionOkResult} (line 993)");
            }

            {
                bool isVersionOk2 = isVersionOkResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.IsVersionOk: returns {isVersionOk2} (line 996)");
                }

                return isVersionOk2;
            }
        }
    }

    [SuppressMessage("ReSharper", "RedundantNameQualifier")]
    private string ErrorClient()
    {
        if (ReceivedMinimumRequiredVersion == null)
        {
            {
                string errorClient = $"{DisplayName} is not installed on the server.";
                if (RuleLog.IsOn())
                {
                    ModLog.Every("VersionCheck.ErrorClient:689", 2d,
                        $"VersionCheck.ErrorClient: returns {errorClient} (line 1010)");
                }

                {
                    string errorClientValue = errorClient;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose($"VersionCheck.ErrorClient: returns {errorClientValue} (line 1013)");
                    }

                    return errorClientValue;
                }
            }
        }

        bool myVersionOk = new System.Version(CurrentVersion) >= new System.Version(ReceivedMinimumRequiredVersion);
        {
            string errorClientResult = myVersionOk
                ? $"{DisplayName} may not be higher than version {ReceivedCurrentVersion}. You have " +
                  $"version {CurrentVersion}."
                : $"{DisplayName} needs to be at least version {ReceivedMinimumRequiredVersion}. You have " +
                  $"version {CurrentVersion}.";
            if (RuleLog.IsOn())
            {
                ModLog.Every("VersionCheck.ErrorClient:692", 2d,
                    $"VersionCheck.ErrorClient: returns {errorClientResult} (line 1027)");
            }

            {
                string errorClient2 = errorClientResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.ErrorClient: returns {errorClient2} (line 1030)");
                }

                return errorClient2;
            }
        }
    }

    private string ErrorServer(ZRpc rpc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("VersionCheck.ErrorServer", 2d, $"VersionCheck.ErrorServer(rpc={rpc})");
        }

        if (RequireExactVersion)
        {
            string found = !ClientVersions.TryGetValue(rpc, out string? announced)
                ? "has not installed it (or runs a build without the version check)"
                : $"has version {announced}";
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"VersionCheck.ErrorServer: returns the disconnect text, client {found}, required " +
                    $"version {CurrentVersion}");
            }

            return
                $"Disconnect: The client ({rpc.GetSocket().GetHostName()}) {found}; this server " +
                $"requires {DisplayName} version {CurrentVersion} exactly.";
        }

        {
            string errorServer =
                $"Disconnect: The client ({rpc.GetSocket().GetHostName()}) doesn't have the correct {DisplayName} " +
                $"version {MinimumRequiredVersion}";
            if (RuleLog.IsOn())
            {
                ModLog.Every("VersionCheck.ErrorServer:704", 2d,
                    $"VersionCheck.ErrorServer: returns {errorServer} (line 1065)");
            }

            {
                string errorServerResult = errorServer;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.ErrorServer: returns {errorServerResult} (line 1068)");
                }

                return errorServerResult;
            }
        }
    }

    private string Error(ZRpc? rpc = null)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("VersionCheck.Error", 2d, $"VersionCheck.Error(rpc={rpc})");
        }

        {
            string errorResult = rpc == null ? ErrorClient() : ErrorServer(rpc);
            if (RuleLog.IsOn())
            {
                ModLog.Every("VersionCheck.Error:1083", 2d, $"VersionCheck.Error: returns {errorResult} (line 1083)");
            }

            {
                string errorValue = errorResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"VersionCheck.Error: returns {errorValue} (line 1086)");
                }

                return errorValue;
            }
        }
    }

    private static VersionCheck[] GetFailedClient()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.GetFailedClient: checking {versionChecks.Count} version check(s)");
        }

        return versionChecks.Where(check => !check.IsVersionOk()).ToArray();
    }

    private static VersionCheck[] GetFailedServer(ZRpc rpc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.GetFailedServer(rpc={rpc})");
        }

        return versionChecks.Where(check =>
            (check.ModRequired || check.RequireExactVersion) && !check.ValidatedClients.Contains(rpc)).ToArray();
    }

    private static void Logout()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.Logout: Game present={Game.instance != null}");
        }

        Game.instance?.Logout();
        AccessTools.DeclaredField(typeof(ZNet), "m_connectionStatus")
            .SetValue(null, ZNet.ConnectionStatus.ErrorVersion);
    }

    private static void DisconnectClient(ZRpc rpc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.DisconnectClient(rpc={rpc})");
        }

        rpc.Invoke("Error", (int)ZNet.ConnectionStatus.ErrorVersion);
    }

    private static void CheckVersion(ZRpc rpc, ZPackage pkg)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"VersionCheck.CheckVersion(rpc={rpc}, pkg={pkg})");
        }

        CheckVersion(rpc, pkg, null);
    }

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

#if SERVERSYNC_CONNECT_ERROR_UI
    [HarmonyPatch(typeof(FejdStartup), "ShowConnectError"), HarmonyPostfix]
    private static void ShowConnectionError(FejdStartup __instance)
    {
        if (RuleLog.IsOn()) ModLog.Verbose($"VersionCheck.ShowConnectionError(__instance={__instance})");
        if (!__instance.m_connectionFailedPanel.activeSelf ||
            ZNet.GetConnectionStatus() != ZNet.ConnectionStatus.ErrorVersion)
        {
            { if (RuleLog.IsOn()) ModLog.Verbose($"VersionCheck.ShowConnectionError: returns (line 1328) - inputs " +
                $"(__instance={__instance})"); return; }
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
            panel.sizeDelta = panel.sizeDelta with { x = 675 };
            __instance.m_connectionFailedError.ForceMeshUpdate();
            float newHeight = __instance.m_connectionFailedError.renderedHeight + 105;
            RectTransform button = panel.transform.Find("ButtonOk").GetComponent<RectTransform>();
            button.anchoredPosition =
 new Vector2(button.anchoredPosition.x, button.anchoredPosition.y - (newHeight - panel.sizeDelta.y) / 2);
            panel.sizeDelta = panel.sizeDelta with { y = newHeight };
        }
    }
#endif
}
