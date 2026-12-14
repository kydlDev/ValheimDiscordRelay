// AdminConfig.cs - All [Admin] settings, bound once into these fields by Init(). Both plugins (server and ...

using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;

namespace ValheimDiscordRelay.Configuration;

/// <summary>
///     All [Admin] settings, bound once into these fields by Init(). Both plugins (server and client) end up here
///     through SharedConfig.InitAll(), because the settings are read on both sides: the server posts chat /
///     notifications / boss / report messages, and each player's game uploads screenshots and videos. Both plugins live
///     in the same assembly, so the guard below makes sure everything is bound exactly once (ServerSync allows only one
///     locking entry). Both settings are "Server - ..." settings: synced from the server and admin-controlled. [Admin]
///     has no Enabled switch of its own: it is not a feature, it only controls the other features.
/// </summary>
[SuppressMessage("Major Code Smell", "S2223:Non-constant static fields should not be visible",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class AdminConfig
{
    internal const string Section = "Admin";

    internal static ConfigEntry<bool> LockConfiguration;
    internal static ConfigEntry<bool> RequireSameVersion;
    internal static ConfigEntry<bool> LogSuccessfulSends;
}
