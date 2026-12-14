// ConfigSync.Serialization.cs - Config Sync

#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[SuppressMessage("Major Code Smell", "S3871",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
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
[SuppressMessage("Major Code Smell", "S126",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
public partial class ConfigSync
{
    private static ZPackage ConfigsToPackage(IEnumerable<ConfigEntryBase>? configs = null,
        IEnumerable<CustomSyncedValueBase>? customValues = null, IEnumerable<PackageEntry>? packageEntries = null,
        bool partial = true)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ConfigSync.ConfigsToPackage", Number2,
                $"ConfigSync.ConfigsToPackage(configs={configs}, customValues={customValues}, " +
                $"packageEntries={packageEntries}, partial={partial})");
        }

        List<ConfigEntryBase> configList = configs?.Where(config => configData(config)!.SynchronizedConfig).ToList() ??
                                           new List<ConfigEntryBase>();
        List<CustomSyncedValueBase> customValueList = customValues?.ToList() ?? new List<CustomSyncedValueBase>();
        ZPackage package = new();
        package.Write(partial ? PARTIAL_CONFIGS : (byte)0);
        package.Write(configList.Count + customValueList.Count + (packageEntries?.Count() ?? 0));
        foreach (PackageEntry packageEntry in packageEntries ?? Array.Empty<PackageEntry>())
        {
            AddEntryToPackage(package, packageEntry);
        }

        foreach (CustomSyncedValueBase customValue in customValueList)
        {
            AddEntryToPackage(package,
                new PackageEntry
                {
                    section = "Internal",
                    key = customValue.Identifier,
                    type = customValue.Type,
                    value = customValue.BoxedValue
                });
        }

        foreach (ConfigEntryBase config in configList)
        {
            AddEntryToPackage(package,
                new PackageEntry
                {
                    section = config.Definition.Section,
                    key = config.Definition.Key,
                    type = configType(config),
                    value = config.BoxedValue
                });
        }

        {
            ZPackage configsToPackage = package;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ConfigSync.ConfigsToPackage:48", Number2,
                    $"ConfigSync.ConfigsToPackage: returns {configsToPackage} (line 70)");
            }

            return configsToPackage;
        }
    }

    private static void AddEntryToPackage(ZPackage package, PackageEntry entry)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ConfigSync.AddEntryToPackage", Number2,
                $"ConfigSync.AddEntryToPackage(package={package}, entry={entry})");
        }

        package.Write(entry.section);
        package.Write(entry.key);
        package.Write(entry.value == null ? "" : GetZPackageTypeString(entry.type));
        AddValueToZPackage(package, entry.value);
    }

    private static string GetZPackageTypeString(Type type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.GetZPackageTypeString(type={type})");
        }

        {
            string getZPackageTypeString = type.AssemblyQualifiedName!;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigSync.GetZPackageTypeString: returns {getZPackageTypeString} (line 94)");
            }

            return getZPackageTypeString;
        }
    }

    private static void AddValueToZPackage(ZPackage package, object? value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ConfigSync.AddValueToZPackage", Number2,
                $"ConfigSync.AddValueToZPackage(package={package}, value={value})");
        }

        Type? type = value?.GetType();
        if (value is Enum)
        {
            value = ((IConvertible)value).ToType(Enum.GetUnderlyingType(value.GetType()), CultureInfo.InvariantCulture);
        }
        else if (value is ICollection collection)
        {
            package.Write(collection.Count);
            foreach (object item in collection)
            {
                AddValueToZPackage(package, item);
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ConfigSync.AddValueToZPackage:77", Number2,
                        $"ConfigSync.AddValueToZPackage: returns (line 122) - inputs (package={package}, " +
                        $"value={value})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.AddValueToZPackage: returns (line 126) - inputs (package={package}, " +
                            $"value={value})");
                    }

                    return;
                }
            }
        }
        else if (type is { IsValueType: true, IsPrimitive: false })
        {
            FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            package.Write(fields.Length);
            foreach (FieldInfo field in fields)
            {
                package.Write(GetZPackageTypeString(field.FieldType));
                AddValueToZPackage(package, field.GetValue(value));
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ConfigSync.AddValueToZPackage:88", Number2,
                        $"ConfigSync.AddValueToZPackage: returns (line 143) - inputs (package={package}, " +
                        $"value={value})");
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.AddValueToZPackage: returns (line 147) - inputs (package={package}, " +
                            $"value={value})");
                    }

                    return;
                }
            }
        }

        ZRpc.Serialize(new[] { value }, ref package);
    }

    private static object ReadValueWithTypeFromZPackage(ZPackage package, Type type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigSync.ReadValueWithTypeFromZPackage(package={package}, type={type})");
        }

        if (type is { IsValueType: true, IsPrimitive: false, IsEnum: false })
        {
            FieldInfo[] fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            int fieldCount = package.ReadInt();
            if (fieldCount != fields.Length)
            {
                throw new InvalidDeserializationTypeException
                {
                    received = $"(field count: {fieldCount})",
                    expected = $"(field count: {fields.Length})"
                };
            }

            object value = FormatterServices.GetUninitializedObject(type);
            foreach (FieldInfo field in fields)
            {
                string typeName = package.ReadString();
                if (typeName != GetZPackageTypeString(field.FieldType))
                {
                    throw new InvalidDeserializationTypeException
                    {
                        received = typeName,
                        expected = GetZPackageTypeString(field.FieldType),
                        field = field.Name
                    };
                }

                field.SetValue(value, ReadValueWithTypeFromZPackage(package, field.FieldType));
            }

            {
                object readValueWithTypeFromZPackage = value;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackage} (line " +
                        $"116)");
                }

                {
                    object readValueWithTypeFromZPackage3 = readValueWithTypeFromZPackage;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackage3} " +
                            $"(line 200)");
                    }

                    return readValueWithTypeFromZPackage3;
                }
            }
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Dictionary<,>))
        {
            int entriesCount = package.ReadInt();
            var dict = (IDictionary)Activator.CreateInstance(type);
            Type kvType = typeof(KeyValuePair<,>).MakeGenericType(type.GenericTypeArguments);
            FieldInfo keyField = kvType.GetField("key", BindingFlags.NonPublic | BindingFlags.Instance)!;
            FieldInfo valueField = kvType.GetField("value", BindingFlags.NonPublic | BindingFlags.Instance)!;
            for (int i = 0; i < entriesCount; ++i)
            {
                object kv = ReadValueWithTypeFromZPackage(package, kvType);
                dict.Add(keyField.GetValue(kv), valueField.GetValue(kv));
            }

            {
                IDictionary readValueWithTypeFromZPackageResult = dict;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackageResult} " +
                        $"(line 130)");
                }

                {
                    IDictionary readValueWithTypeFromZPackage4 = readValueWithTypeFromZPackageResult;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackage4} " +
                            $"(line 226)");
                    }

                    return readValueWithTypeFromZPackage4;
                }
            }
        }

        if (type != typeof(List<string>) && type.IsGenericType &&
            typeof(ICollection<>).MakeGenericType(type.GenericTypeArguments[0]) is { } collectionType &&
            collectionType.IsAssignableFrom(type))
        {
            int entriesCount = package.ReadInt();
            object list = Activator.CreateInstance(type);
            MethodInfo adder = collectionType.GetMethod("Add")!;
            for (int i = 0; i < entriesCount; ++i)
            {
                adder.Invoke(list, new[] { ReadValueWithTypeFromZPackage(package, type.GenericTypeArguments[0]) });
            }

            {
                object readValueWithTypeFromZPackageValue = list;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackageValue} " +
                        $"(line 141)");
                }

                {
                    object readValueWithTypeFromZPackage5 = readValueWithTypeFromZPackageValue;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackage5} " +
                            $"(line 251)");
                    }

                    return readValueWithTypeFromZPackage5;
                }
            }
        }

        var param = (ParameterInfo)FormatterServices.GetUninitializedObject(typeof(ParameterInfo));
        AccessTools.DeclaredField(typeof(ParameterInfo), "ClassImpl").SetValue(param, type);
        List<object> data = new();
        ZRpc.Deserialize(new[] { null, param }, package, ref data);
        {
            object readValueWithTypeFromZPackage2 = data.First();
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackage2} (line 264)");
            }

            {
                object readValueWithTypeFromZPackage6 = readValueWithTypeFromZPackage2;
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"ConfigSync.ReadValueWithTypeFromZPackage: returns {readValueWithTypeFromZPackage6} (line " +
                        $"267)");
                }

                return readValueWithTypeFromZPackage6;
            }
        }
    }

    private class InvalidDeserializationTypeException : Exception
    {
        public string expected = null!;
        public string field = "";
        public string received = null!;
    }
}
