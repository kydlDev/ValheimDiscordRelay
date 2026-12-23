// PatchInstaller.cs - Applies the mod's Harmony patches (patching lives in Integrations/Harmony)

using KydlCore.Common;
using KydlCore.Integrations.Harmony;

namespace ValheimDiscordRelay.Integrations.Harmony;

/// <summary>Applies the mod's Harmony patches (patching lives in Integrations/Harmony).</summary>
internal static class PatchInstaller
{
    private const string ReportWindowPart = "a part of the weekly report window does not work";

    /// <summary>Applies the patches the mod cannot work without: the server side and the player's game.</summary>
    /// <param name="harmony">The Harmony instance of this mod.</param>
    internal static void ApplyRequired(HarmonyLib.Harmony harmony)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PatchInstaller.ApplyRequired(harmony={harmony})");
        }

        // server side
        harmony.PatchAll(typeof(GameStartPatch));
        harmony.PatchAll(typeof(GameShutdownPatch));
        harmony.PatchAll(typeof(GameLogoutPatch));
        harmony.PatchAll(typeof(ZNetDisconnectPatch));
        harmony.PatchAll(typeof(ZNetShutdownPatch));
        harmony.PatchAll(typeof(AdminSettingsRegistrationPatch));
        harmony.PatchAll(typeof(ZNetAwakePatch));

        // player's game
        harmony.PatchAll(typeof(ChatSendTextPatch));
        harmony.PatchAll(typeof(PlayerDamagePatch));
        harmony.PatchAll(typeof(PlayerDeathStatePatch));
        harmony.PatchAll(typeof(PlayerOnDeathPatch));
        harmony.PatchAll(typeof(GameCameraDeathPatch));
        harmony.PatchAll(typeof(GameSessionShutdownPatch));
        harmony.PatchAll(typeof(BossDamagePatch));
        harmony.PatchAll(typeof(BossOnDeathPatch));
        harmony.PatchAll(typeof(BossVideoRpcRegistrationPatch));
        harmony.PatchAll(typeof(ReportDamagePatch));
        harmony.PatchAll(typeof(ReportCharacterDeathPatch));
    }

    /// <summary>
    ///     Applies the patches of the weekly report window one at a time: they only matter while the window is open, so
    ///     none of them may stop the plugin loading. One that cannot be applied (a game update renamed its target) is
    ///     logged and skipped.
    /// </summary>
    /// <param name="harmony">The Harmony instance of this mod.</param>
    internal static void ApplyOptional(HarmonyLib.Harmony harmony)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"PatchInstaller.ApplyOptional(harmony={harmony})");
        }

        KyPatches.Apply(harmony, typeof(ReportWindowRpcRegistrationPatch), ReportWindowPart);
        KyPatches.Apply(harmony, typeof(ReportWindowBlockControllerPatch), ReportWindowPart);
        KyPatches.Apply(harmony, typeof(ReportWindowBlockPlayerPatch), ReportWindowPart);
        KyPatches.Apply(harmony, typeof(ReportWindowCursorPatch), ReportWindowPart);
        KyPatches.Apply(harmony, typeof(ReportWindowEscapePatch), ReportWindowPart);
        KyPatches.Apply(harmony, typeof(ReportWindowScrollPatch), ReportWindowPart);
    }
}
