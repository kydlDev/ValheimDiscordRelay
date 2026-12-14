// ModTestHooks.cs - KydlCore D-084: hooks for DrakesTestLab suites ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using KydlCore.Common;
using KydlCore.Features.Hub.Contracts;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Presentation.Hub;
using ValheimDiscordRelay.Shared.Capture;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Testing.TestHooks;

/// <summary>
///     KydlCore D-084: hooks for DrakesTestLab suites (tests/TestLab/suites/ValheimDiscordRelay). A hook is a static
///     method with [TestHook("name")]; DrakesTestLab finds it by the attribute's NAME (the mod does not reference
///     DrakesTestLab). Hook names carry the mod id.
/// </summary>
[SuppressMessage("Major Code Smell", "S3358:Ternary operators should not be nested",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S2971",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1200:Classes should not be coupled to too many other classes",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class ModTestHooks
{
    private const int Number15000 = 15000;
    private const int Number1500 = 1500;
    private const double Number0p75 = 0.75d;
    private const double Number0p1 = 0.1d;

    /// <summary>The game's own record of the last hit on a character (read by the death message builder).</summary>
    private static readonly AccessTools.FieldRef<Character, HitData> LastHit =
        AccessTools.FieldRefAccess<Character, HitData>("m_lastHit");

    /// <summary>
    ///     Every test starts here (MIGRATION_DECISIONS C26): the player on the open arena spot 70 m from the lab start,
    ///     facing +z, god mode on.
    /// </summary>
    [TestHook("valheimdiscordrelay.arena")]
    private static string Arena()
    {
        return TestArena.MovePlayer();
    }

    /// <summary>
    ///     Is the feature running (FeatureRegistry state after its Enable switches)? ids: chat, screenshots, clips,
    ///     playerdeaths, bossdeath, servernotifications, playernotifications, weeklyreport.
    /// </summary>
    [TestHook("valheimdiscordrelay.featureRunning")]
    private static bool FeatureRunning(string id)
    {
        return ModInstaller.Current != null && ModInstaller.Current.Features.IsRunning(id);
    }

    /// <summary>Is this tab (settings, screenshots) registered in the KY hub right now?</summary>
    [TestHook("valheimdiscordrelay.tabRegistered")]
    private static bool TabRegistered(string id)
    {
        return KyHub.HasTab(ValheimDiscordRelayPlugin.ModGuid, id);
    }

    /// <summary>All Startup_* / World_* checks of InGameTests: "PASS: ..." or "FAIL: ...".</summary>
    [TestHook("valheimdiscordrelay.selftest")]
    private static string SelfTest()
    {
        return TestLabSupport.RunInGameTests(typeof(InGameTests));
    }

    /// <summary>
    ///     How many entries the mod's one config file holds (the KY hub shows all of them on the Settings tab).
    /// </summary>
    [TestHook("valheimdiscordrelay.configEntries")]
    private static int ConfigEntries()
    {
        PluginInfo info;
        if (!Chainloader.PluginInfos.TryGetValue(ValheimDiscordRelayPlugin.ModGuid, out info) || info.Instance == null)
        {
            return -1;
        }

        return info.Instance.Config.Keys.Count();
    }

    /// <summary>
    ///     Starts a screenshot of the given kind (0 normal, 1 without HUD, 2 without HUD and player) exactly like its
    ///     key or F6 button; 1 when started.
    /// </summary>
    [TestHook("valheimdiscordrelay.screenshot")]
    private static int Screenshot(int mode)
    {
        if (ValheimDiscordRelayPlugin.CaptureService == null)
        {
            return 0;
        }

        return ValheimDiscordRelayPlugin.CaptureService.RequestScreenshot((ScreenshotMode)mode, 0f) ? 1 : 0;
    }

    /// <summary>
    ///     Presses the F6 hub's screenshot button of the given kind (same code as a click): the hub closes and the
    ///     screenshot follows.
    /// </summary>
    [TestHook("valheimdiscordrelay.hubButton")]
    private static int HubButton(int mode)
    {
        if (ValheimDiscordRelayPlugin.CaptureService == null)
        {
            return 0;
        }

        ScreenshotHubPage.Press(ValheimDiscordRelayPlugin.CaptureService, (ScreenshotMode)mode);
        return 1;
    }

    /// <summary>How many screenshot buttons the F6 hub page shows right now.</summary>
    [TestHook("valheimdiscordrelay.hubButtons")]
    private static int HubButtons()
    {
        return ValheimDiscordRelayPlugin.CaptureService == null
            ? -1
            : ScreenshotHubPage.VisibleButtonCount(ValheimDiscordRelayPlugin.CaptureService);
    }

    /// <summary>
    ///     Switches one kind of screenshot (0 normal, 1 without HUD, 2 without HUD and player) on (1) or off (0) in
    ///     this game, like the player's own config switch.
    /// </summary>
    [TestHook("valheimdiscordrelay.setKindEnabled")]
    private static int SetKindEnabled(int mode, int on)
    {
        ConfigEntry<bool> entry = mode == 1 ? ClientConfig.ScreenshotHudHiddenEnabled
            : mode == 2 ? ClientConfig.ScreenshotHudPlayerHiddenEnabled
            : ClientConfig.ScreenshotNormalEnabled;
        entry.Value = on != 0;
        return entry.Value ? 1 : 0;
    }

    /// <summary>1 when this kind of screenshot can be taken now (on, and a webhook exists for it).</summary>
    [TestHook("valheimdiscordrelay.kindActive")]
    private static int KindActive(int mode)
    {
        return ClientConfig.ScreenshotKindActive((ScreenshotMode)mode) ? 1 : 0;
    }

    /// <summary>The webhook URL a screenshot of this kind would go to (own webhook, else the global one).</summary>
    [TestHook("valheimdiscordrelay.webhookFor")]
    private static string WebhookFor(int mode)
    {
        return ClientConfig.ScreenshotWebhookFor((ScreenshotMode)mode);
    }

    /// <summary>1 while a screenshot is running, 0 when none is.</summary>
    [TestHook("valheimdiscordrelay.screenshotRunning")]
    private static int ScreenshotRunning()
    {
        return ValheimDiscordRelayPlugin.CaptureService != null &&
               ValheimDiscordRelayPlugin.CaptureService.ScreenshotRunning
            ? 1
            : 0;
    }

    /// <summary>1 while the HUD is hidden (Ctrl+F3 state), 0 when it is shown.</summary>
    [TestHook("valheimdiscordrelay.hudHidden")]
    private static int HudHidden()
    {
        return Hud.IsUserHidden() ? 1 : 0;
    }

    /// <summary>How many enabled renderers the local player's character has (0 while the player is hidden).</summary>
    [TestHook("valheimdiscordrelay.playerRenderers")]
    private static int PlayerRenderers()
    {
        if (Player.m_localPlayer == null)
        {
            return -1;
        }

        int count = 0;
        foreach (Renderer renderer in Player.m_localPlayer.GetComponentsInChildren<Renderer>(false))
        {
            if (renderer.enabled)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>1 when [General] EnableMod is on (the default), 0 when off, -1 when the setting is not bound.</summary>
    [TestHook("valheimdiscordrelay.enabled")]
    private static int Enabled()
    {
        return ModSettings.EnableMod == null ? -1 : ModSettings.EnableMod.Value ? 1 : 0;
    }

    // ---- live Discord checks (suite test discord-live): the webhook comes from the environment variable
    // VDR_TEST_WEBHOOK (never from a file in git)

    /// <summary>The test webhook from the environment, or null (the live test is then skipped).</summary>
    private static string LiveWebhook()
    {
        string url = Environment.GetEnvironmentVariable("VDR_TEST_WEBHOOK");
        return string.IsNullOrWhiteSpace(url) ? null : url.Trim();
    }

    /// <summary>
    ///     Starts a clip exactly like its hotkey; 1 when it is being recorded, 0 when not (Clips off or no webhook).
    /// </summary>
    [TestHook("valheimdiscordrelay.clip")]
    private static int Clip()
    {
        if (ValheimDiscordRelayPlugin.CaptureService == null)
        {
            return 0;
        }

        return ValheimDiscordRelayPlugin.CaptureService.RequestClip() ? 1 : 0;
    }

    /// <summary>1 while a clip is being recorded, encoded or sent, else 0.</summary>
    [TestHook("valheimdiscordrelay.clipBusy")]
    private static int ClipBusy()
    {
        if (ValheimDiscordRelayPlugin.CaptureService == null)
        {
            return 0;
        }

        return ValheimDiscordRelayPlugin.CaptureService.ClipBusy ? 1 : 0;
    }

    /// <summary>
    ///     For the video planned last: 1 when it plays in real time (within 10 % of its footage), 0 when not, -1 when
    ///     no video was planned yet.
    /// </summary>
    [TestHook("valheimdiscordrelay.videoPlaysInRealTime")]
    private static int VideoPlaysInRealTime()
    {
        PlaybackReport? report = ClientCaptureService.LastPlaybackReport;
        if (!report.HasValue)
        {
            return -1;
        }

        return report.Value.PlaysInRealTime(Number0p1) ? 1 : 0;
    }

    /// <summary>
    ///     For the video planned last: 1 when at least 75 % of the configured frame rate was really captured, 0 when
    ///     not, -1 when no video was planned yet.
    /// </summary>
    [TestHook("valheimdiscordrelay.videoCaptureRateOk")]
    private static int VideoCaptureRateOk()
    {
        PlaybackReport? report = ClientCaptureService.LastPlaybackReport;
        if (!report.HasValue)
        {
            return -1;
        }

        return report.Value.CapturedAtLeast(Number0p75) ? 1 : 0;
    }

    /// <summary>
    ///     The capture-rate line of the video planned last ("162 frames over 7.98 s = 20.2 fps (target 30 fps)"), or
    ///     "none".
    /// </summary>
    [TestHook("valheimdiscordrelay.videoCaptureRate")]
    private static string VideoCaptureRate()
    {
        PlaybackReport? report = ClientCaptureService.LastPlaybackReport;
        return report.HasValue ? report.Value.Rate.ToString() : "none";
    }

    /// <summary>
    ///     Sends one chat line to the live test webhook through the real WebhookWorker (the server's sender), under the
    ///     given player name. A name with "discord" in it is refused by Discord with HTTP 400 and must arrive anyway
    ///     under the neutral name. Returns "ok sent" or "ok skipped (...)" when no webhook is set.
    /// </summary>
    [TestHook("valheimdiscordrelay.liveChat")]
    private static string LiveChat(string name)
    {
        string url = LiveWebhook();
        if (url == null)
        {
            return "ok skipped (VDR_TEST_WEBHOOK is not set)";
        }

        var worker = new WebhookWorker();
        worker.Start();
        worker.Enqueue(url, name, "[VDR test] chat line from player '" + name + "'");
        Thread.Sleep(Number1500);
        worker.Stop(Number15000); // keeps sending what is queued, for at most 15 seconds
        return "ok sent";
    }

    /// <summary>
    ///     Uploads a tiny WebP as a clip to the live test webhook with the real clip sender code. Returns "ok", "ok
    ///     skipped (...)" when no webhook is set, or the error text.
    /// </summary>
    [TestHook("valheimdiscordrelay.liveClip")]
    private static string LiveClip()
    {
        string url = LiveWebhook();
        if (url == null)
        {
            return "ok skipped (VDR_TEST_WEBHOOK is not set)";
        }

        try
        {
            byte[] webp = Convert.FromBase64String("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");
            ClientCaptureService.SendClipFile(url, "vdr-test.webp", webp, "[VDR test] clip upload");
            return "ok";
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ModTestHooks.194: caught {ex.GetType().FullName}: {ex.Message}");
            }

            return "error: " + ex.Message;
        }
    }

    /// <summary>
    ///     Builds the death message for a hit of this type through the real DeathMessageBuilder.GetDeathMessage and
    ///     checks it is one of the quotes of the matching list. kind: Tree, Cart, Boat, Structure, Stalagmite,
    ///     DrawBridge, Turret, Catapult, Impact, Swimming, AshlandsSea. Returns "PASS: text" or "FAIL: reason".
    /// </summary>
    [TestHook("valheimdiscordrelay.deathQuote")]
    private static string DeathQuote(string kind)
    {
        HitData.HitType type;
        switch (kind)
        {
            case "Tree":
                type = HitData.HitType.Tree;
                break;
            case "Cart":
                type = HitData.HitType.Cart;
                break;
            case "Boat":
                type = HitData.HitType.Boat;
                break;
            case "Structure":
                type = HitData.HitType.Structural;
                break;
            case "Stalagmite":
                type = HitData.HitType.Stalagtite;
                break;
            case "DrawBridge":
                type = HitData.HitType.DrawBridge;
                break;
            case "Turret":
                type = HitData.HitType.Turret;
                break;
            case "Catapult":
                type = HitData.HitType.Catapult;
                break;
            case "Impact":
                type = HitData.HitType.Impact;
                break;
            case "Swimming":
                type = HitData.HitType.Drowning;
                break;
            case "AshlandsSea":
                type = HitData.HitType.AshlandsOcean;
                break;
            default:
                return "FAIL: unknown kind " + kind;
        }

        var quoteKind = (DeathQuoteKind)Enum.Parse(typeof(DeathQuoteKind), kind);
        // The builder reads the live player's Character.m_lastHit first (final at a real death). Here the player is
        // alive and may still carry an old hit from an earlier test (2026-11-14: a Fall hit left by the
        // ComfortMagicBubbles suite in the same session made every Tree quote fail), so that hit is set aside while the
        // quote is built and put back afterwards.
        Player player = Player.m_localPlayer;
        HitData kept = player != null ? LastHit(player) : null;
        if (player != null)
        {
            LastHit(player) = null;
        }

        DeathMessage message;
        try
        {
            message = DeathMessageBuilder.GetDeathMessage(new HitData { m_hitType = type }, "Tester", null);
        }
        finally
        {
            if (player != null)
            {
                LastHit(player) = kept;
            }
        }

        ModLog.Verbose("[Test] deathQuote " + kind + ": the player's own last hit (" +
                       (kept == null ? "none" : kept.m_hitType.ToString()) + ") was set aside while building it");
        if (message == null || string.IsNullOrEmpty(message.Game))
        {
            return "FAIL: no message for " + type;
        }

        if (message.Game.Contains("{"))
        {
            return "FAIL: unfilled placeholder: " + message.Game;
        }

        foreach (string quote in DeathQuoteLists.For(quoteKind).Quotes)
        {
            if (quote.Replace("{Player.name}", "Tester") == message.Game)
            {
                // The quote text is only logged: a quote may contain a word like "failed", which the test step's
                // notContains FAIL would read as a failure.
                ModLog.Info("[Test] deathQuote " + kind + ": " + message.Game);
                return "PASS: the " + kind + " message comes from its list";
            }
        }

        return "FAIL: not from the " + kind + " list (live last hit overrides?): " + message.Game;
    }
}
