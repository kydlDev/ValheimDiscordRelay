// VersionCheck.cs - Version Check

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using JetBrains.Annotations;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Integrations.Harmony.ServerSync;

[PublicAPI]
[HarmonyPatch]
[SuppressMessage("Major Code Smell", "S3366",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S2357:Fields should be private",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
public partial class VersionCheck
{
    private const double Number2Double = 2d;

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
                    ModLog.Every("VersionCheck.ErrorClient:689", Number2Double,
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
                ModLog.Every("VersionCheck.ErrorClient:692", Number2Double,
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
            ModLog.Every("VersionCheck.ErrorServer", Number2Double, $"VersionCheck.ErrorServer(rpc={rpc})");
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
                ModLog.Every("VersionCheck.ErrorServer:704", Number2Double,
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
            ModLog.Every("VersionCheck.Error", Number2Double, $"VersionCheck.Error(rpc={rpc})");
        }

        {
            string errorResult = rpc == null ? ErrorClient() : ErrorServer(rpc);
            if (RuleLog.IsOn())
            {
                ModLog.Every("VersionCheck.Error:1083", Number2Double,
                    $"VersionCheck.Error: returns {errorResult} (line 1083)");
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

#if SERVERSYNC_CONNECT_ERROR_UI
#endif
}
