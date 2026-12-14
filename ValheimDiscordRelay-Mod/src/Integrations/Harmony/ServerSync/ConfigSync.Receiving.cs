// ConfigSync.Receiving.cs - Config Sync

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S2696:Instance members should not write to \"static\" fields",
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
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public partial class ConfigSync
{
    private const int Number60 = 60;

    private void RPC_FromServerConfigSync(ZRpc rpc, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.RPC_FromServerConfigSync(rpc={rpc}, package={package})");
        }

        lockedConfigChanged += serverLockedSettingChanged;
        IsSourceOfTruth = false;

        if (HandleConfigSyncRPC(0, package, false))
        {
            InitialSyncDone = true;
        }
    }

    private void RPC_FromOtherClientConfigSync(long sender, ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.RPC_FromOtherClientConfigSync(sender={sender}, package={package})");
        }

        HandleConfigSyncRPC(sender, package, true);
    }

    private bool HandleConfigSyncRPC(long sender, ZPackage package, bool clientUpdate)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ConfigSync.HandleConfigSyncRPC(sender={sender}, package={package}, clientUpdate={clientUpdate})");
        }

        try
        {
            if (isServer && IsLocked && SnatchCurrentlyHandlingRPC.currentRpc?.GetSocket()?.GetHostName() is { } client)
            {
                MethodInfo? listContainsId = AccessTools.DeclaredMethod(typeof(ZNet), "ListContainsId");
                var adminList =
                    (SyncedList)AccessTools.DeclaredField(typeof(ZNet), "m_adminList").GetValue(ZNet.instance);
                bool exempt = listContainsId is null
                    ? adminList.Contains(client)
                    : (bool)listContainsId.Invoke(ZNet.instance, new object[] { adminList, client });
                if (!exempt)
                {
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Verbose(
                                $"ConfigSync.HandleConfigSyncRPC: returns false (line 65) - inputs (sender={sender}, " +
                                $"package={package}, clientUpdate={clientUpdate})");
                        }

                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Verbose(
                                    $"ConfigSync.HandleConfigSyncRPC: returns false (line 69) - inputs " +
                                    $"(sender={sender}, package={package}, clientUpdate={clientUpdate})");
                            }

                            return false;
                        }
                    }
                }
            }

            cacheExpirations.RemoveAll(kv =>
            {
                if (kv.Key < DateTimeOffset.Now.Ticks)
                {
                    configValueCache.Remove(kv.Value);
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Verbose(
                                $"ConfigSync.HandleConfigSyncRPC: returns true (line 83) - inputs (sender={sender}, " +
                                $"package={package}, clientUpdate={clientUpdate})");
                        }

                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Verbose(
                                    $"ConfigSync.HandleConfigSyncRPC: returns true (line 87) - inputs " +
                                    $"(sender={sender}, package={package}, clientUpdate={clientUpdate})");
                            }

                            return true;
                        }
                    }
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.HandleConfigSyncRPC: returns false (line 95) - inputs (sender={sender}, " +
                            $"package={package}, clientUpdate={clientUpdate})");
                    }

                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Verbose(
                                $"ConfigSync.HandleConfigSyncRPC: returns false (line 99) - inputs (sender={sender}, " +
                                $"package={package}, clientUpdate={clientUpdate})");
                        }

                        return false;
                    }
                }
            });

            byte packageFlags = package.ReadByte();

            if ((packageFlags & FRAGMENTED_CONFIG) != 0)
            {
                long uniqueIdentifier = package.ReadLong();
                string cacheKey = sender.ToString() + uniqueIdentifier;
                if (!configValueCache.TryGetValue(cacheKey, out SortedDictionary<int, byte[]> dataFragments))
                {
                    dataFragments = new SortedDictionary<int, byte[]>();
                    configValueCache[cacheKey] = dataFragments;
                    cacheExpirations.Add(new KeyValuePair<long, string>(DateTimeOffset.Now.AddSeconds(Number60).Ticks,
                        cacheKey));
                }

                int fragment = package.ReadInt();
                int fragments = package.ReadInt();

                dataFragments.Add(fragment, package.ReadByteArray());

                if (dataFragments.Count < fragments)
                {
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Verbose(
                                $"ConfigSync.HandleConfigSyncRPC: returns false (line 128) - inputs " +
                                $"(sender={sender}, " +
                                $"package={package}, clientUpdate={clientUpdate})");
                        }

                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Verbose(
                                    $"ConfigSync.HandleConfigSyncRPC: returns false (line 132) - inputs " +
                                    $"(sender={sender}, package={package}, clientUpdate={clientUpdate})");
                            }

                            return false;
                        }
                    }
                }

                configValueCache.Remove(cacheKey);

                package = new ZPackage(dataFragments.Values.SelectMany(a => a).ToArray());
                packageFlags = package.ReadByte();
            }

            ProcessingServerUpdate = true;

            if ((packageFlags & COMPRESSED_CONFIG) != 0)
            {
                byte[] data = package.ReadByteArray();

                MemoryStream input = new(data);
                MemoryStream output = new();
                using (DeflateStream deflateStream = new(input, CompressionMode.Decompress))
                {
                    deflateStream.CopyTo(output);
                }

                package = new ZPackage(output.ToArray());
                packageFlags = package.ReadByte();
            }

            if ((packageFlags & PARTIAL_CONFIGS) == 0)
            {
                resetConfigsFromServer();
            }

            ParsedConfigs configs = ReadConfigsFromPackage(package);

            ConfigFile? configFile = null;
            bool originalSaveOnConfigSet = false;
            foreach (KeyValuePair<OwnConfigEntryBase, object?> configKv in configs.configValues)
            {
                if (!isServer && configKv.Key.LocalBaseValue == null)
                {
                    configKv.Key.LocalBaseValue = configKv.Key.BaseConfig.BoxedValue;
                }

                if (configFile is null)
                {
                    configFile = configKv.Key.BaseConfig.ConfigFile;
                    originalSaveOnConfigSet = configFile.SaveOnConfigSet;
                    configFile.SaveOnConfigSet = false;
                }

                configKv.Key.BaseConfig.BoxedValue = configKv.Value;
            }

            if (configFile is not null)
            {
                configFile.SaveOnConfigSet = originalSaveOnConfigSet;
                configFile.Save();
            }

            foreach (KeyValuePair<CustomSyncedValueBase, object?> configKv in configs.customValues)
            {
                if (!isServer)
                {
                    configKv.Key.LocalBaseValue ??= configKv.Key.BoxedValue;
                }

                configKv.Key.BoxedValue = configKv.Value;
            }

            Debug.Log(
                $"Received {configs.configValues.Count} configs and {configs.customValues.Count} custom values " +
                $"from {(isServer || clientUpdate ? $"client {sender}" : "the server")} for " +
                $"mod {DisplayName ?? Name}");

            if (!isServer)
            {
                serverLockedSettingChanged(); // Re-evaluate for intial locking
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ConfigSync.HandleConfigSyncRPC: returns true (line 215) - inputs (sender={sender}, " +
                        $"package={package}, clientUpdate={clientUpdate})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.HandleConfigSyncRPC: returns true (line 219) - inputs (sender={sender}, " +
                            $"package={package}, clientUpdate={clientUpdate})");
                    }

                    return true;
                }
            }
        }
        finally
        {
            ProcessingServerUpdate = false;
        }
    }

    private ParsedConfigs ReadConfigsFromPackage(ZPackage package)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ParsedConfigs.ReadConfigsFromPackage(package={package})");
        }

        ParsedConfigs configs = new();
        var configMap = allConfigs.Where(c => c.SynchronizedConfig)
            .ToDictionary(c => c.BaseConfig.Definition.Section + "_" + c.BaseConfig.Definition.Key, c => c);

        var customValueMap = allCustomValues.ToDictionary(c => c.Identifier, c => c);

        int valueCount = package.ReadInt();
        for (int i = 0; i < valueCount; ++i)
        {
            string groupName = package.ReadString();
            string configName = package.ReadString();
            string typeName = package.ReadString();

            var type = Type.GetType(typeName);
            if (typeName == "" || type != null)
            {
                object? value;
                try
                {
                    value = typeName == "" ? null : ReadValueWithTypeFromZPackage(package, type!);
                }
                catch (InvalidDeserializationTypeException e)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose($"ConfigSync.Receiving.198: caught {e.GetType().FullName}: {e.Message}");
                    }

                    Debug.LogWarning(
                        $"Got unexpected struct internal type {e.received} for field {e.field} struct {typeName} " +
                        $"for {configName} in section {groupName} for mod {DisplayName ?? Name}, " +
                        $"expecting {e.expected}");
                    continue;
                }

                if (groupName == "Internal")
                {
                    if (configName == "serverversion")
                    {
                        if (value?.ToString() != CurrentVersion)
                        {
                            Debug.LogWarning(
                                $"Received server version is not equal: server version " +
                                $"= {value?.ToString() ?? "null"}; local version = {CurrentVersion ?? "unknown"}");
                        }
                    }
                    else if (configName == "lockexempt")
                    {
                        if (value is bool exempt)
                        {
                            lockExempt = exempt;
                        }
                    }
                    else if (customValueMap.TryGetValue(configName, out CustomSyncedValueBase config))
                    {
                        if ((typeName == "" &&
                             (!config.Type.IsValueType || Nullable.GetUnderlyingType(config.Type) != null)) ||
                            GetZPackageTypeString(config.Type) == typeName)
                        {
                            configs.customValues[config] = value;
                        }
                        else
                        {
                            Debug.LogWarning(
                                $"Got unexpected type {typeName} for internal value {configName} for " +
                                $"mod {DisplayName ?? Name}, expecting {config.Type.AssemblyQualifiedName}");
                        }
                    }
                    else
                    {
                        // nothing else to do for this case
                    }
                }
                else if (configMap.TryGetValue(groupName + "_" + configName, out OwnConfigEntryBase config))
                {
                    Type expectedType = configType(config.BaseConfig);
                    if ((typeName == "" &&
                         (!expectedType.IsValueType || Nullable.GetUnderlyingType(expectedType) != null)) ||
                        GetZPackageTypeString(expectedType) == typeName)
                    {
                        configs.configValues[config] = value;
                    }
                    else
                    {
                        Debug.LogWarning(
                            $"Got unexpected type {typeName} for {configName} in section {groupName} for " +
                            $"mod {DisplayName ?? Name}, expecting {expectedType.AssemblyQualifiedName}");
                    }
                }
                else
                {
                    Debug.LogWarning(
                        $"Received unknown config entry {configName} in section {groupName} for " +
                        $"mod {DisplayName ?? Name}. This may happen if client and server versions of the mod do " +
                        $"not match.");
                }
            }
            else
            {
                Debug.LogWarning($"Got invalid type {typeName}, abort reading of received configs");
                {
                    var readConfigsFromPackage = new ParsedConfigs();
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ParsedConfigs.ReadConfigsFromPackage: returns {readConfigsFromPackage} (line 336)");
                    }

                    {
                        ParsedConfigs readConfigsFromPackageValue = readConfigsFromPackage;
                        if (RuleLog.IsOn())
                        {
                            ModLog.Verbose(
                                $"ConfigSync.ReadConfigsFromPackage: returns {readConfigsFromPackageValue} (line 339)");
                        }

                        return readConfigsFromPackageValue;
                    }
                }
            }
        }

        {
            ParsedConfigs readConfigsFromPackageResult = configs;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"ParsedConfigs.ReadConfigsFromPackage: returns {readConfigsFromPackageResult} (line 349)");
            }

            {
                ParsedConfigs readConfigsFromPackage2 = readConfigsFromPackageResult;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose($"ConfigSync.ReadConfigsFromPackage: returns {readConfigsFromPackage2} (line 352)");
                }

                return readConfigsFromPackage2;
            }
        }
    }

    private class ParsedConfigs
    {
        public readonly Dictionary<OwnConfigEntryBase, object?> configValues = new();
        public readonly Dictionary<CustomSyncedValueBase, object?> customValues = new();
    }
}
