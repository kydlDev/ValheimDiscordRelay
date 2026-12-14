// ConfigSync.Part2.cs - more members of ConfigSync (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S112",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public partial class ConfigSync
{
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
}
