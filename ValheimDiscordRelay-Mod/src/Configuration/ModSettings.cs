// ModSettings.cs - The ONE config of the mod (PROJECT_RULES 11), bound once by into ONE file,

using System.Diagnostics.CodeAnalysis;
using BepInEx.Configuration;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared.Server;

namespace ValheimDiscordRelay.Configuration;

/// <summary>
///     The ONE config of the mod (PROJECT_RULES 11), bound once by <see cref="Bind" /> into ONE file,
///     com.kydldev.ValheimDiscordRelay.cfg. [General] EnableMod switches the whole mod, [DebugLog] Enable adds detail
///     lines to the log, every feature section has its own Enable. Key naming: "Server - ..." entries belong to the
///     server admin. Most are synced (bound through <see cref="SyncedConfig" />): every player receives the server's
///     value and only an admin can change it. The ones only the server uses (private webhook URLs, notification
///     switches) are plain entries, never sent to ordinary players; AdminSettingsChannel hands them to admins only.
///     "Client - ..." entries are each player's own. Every entry shows in the KY hub (F6) on this mod's Settings tab;
///     the fields live in the per-feature config classes (ClientConfig, ServerConfig, ClipConfig, BossConfig,
///     PlayerNotificationConfig, ReportConfig, AdminConfig) that the rest of the code reads.
/// </summary>
internal static partial class ModSettings
{
    private const int Number120 = 120;
    private const int Number4 = 4;
    private const int Number30 = 30;
    private const float Number6 = 6f;
    private const int Number1000 = 1000;
    private const int Number250 = 250;
    private const int Number100 = 100;
    private const int Number1800 = 1800;

    /// <summary>The config file of the plugin (every entry below is bound into it).</summary>
    internal static ConfigFile File { get; set; }

    internal static ConfigEntry<bool> EnableMod { get; set; }
    internal static ConfigEntry<bool> DebugLog { get; set; }

    private static bool _bound;

    /// <summary>
    ///     Is the mod switched on ([General] EnableMod)? Off = inert: nothing is relayed, recorded, uploaded or
    ///     reported.
    /// </summary>
    internal static bool On => EnableMod == null || EnableMod.Value;

    internal static bool Verbose => DebugLog != null && DebugLog.Value;

    /// <summary>The situation the mod's own keys act in (screenshots, clip, report window).</summary>
    private const string KeySituation = "playing";

    /// <summary>
    ///     Binds every entry, once, in the order the sections appear in the file and on the Settings tab.
    /// </summary>
    internal static void Bind(ConfigFile c)
    {
        if (_bound)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ModSettings.Bind: returns (line 40) - inputs (c={c})");
            }

            return;
        }

        _bound = true;
        File = c;

        EnableMod = c.Bind("General", "Enable Mod",
            ConfigMigration.Old(c, "General", "Enable mod", "General", "EnableAll"),
            ConfigOrder.First(
                "Master switch. Off = the mod does nothing in this game: no chat relay, screenshots, clips, death or " +
                "boss videos, notifications or weekly report, and no version check."));
        AdminConfig.LockConfiguration = SyncedConfig.BindLock("General", "Server - Lock Configuration", true,
            "When true, only players listed in the server's adminlist.txt can change the synced settings from their " +
            "game; everyone else's edits are ignored. Set to false to let ANY connected player change them (and " +
            "have the server save it).");
        AdminConfig.RequireSameVersion = AdminOnly.Bind("General", "Server - Require Same Version", true,
            new ConfigDescription(
                "A player with another version of this mod than the server is ALWAYS refused (this cannot be switched " +
                "off). " +
                "When true, the server also refuses players without the mod. They see Valheim's " +
                "\"Incompatible version\" message; " +
                "the server log says who was refused and why. Applies to a dedicated server and to a world hosted " +
                "from the game's menu. " +
                "Players who have the mod can still join other servers that do not have it. Set to false to let " +
                "everybody in " +
                "(only players with a matching version then relay chat, deaths, kills and so on)."));
        AdminConfig.LogSuccessfulSends = SyncedConfig.Bind("General", "Server - Log Successful Sends", false,
            "Log every successful Discord webhook delivery, from every category: chat, server notifications, player " +
            "notifications, boss deaths and the weekly report (logged by the server), " +
            "and screenshot / death video / boss video uploads (logged in the log of the game that uploaded them).");

        DebugLog = c.Bind("DebugLog", "Enable", false,
            "Also write DEBUG lines (what was captured, queued, sent or skipped, and why) to the BepInEx log.");

        BindChat(c);
        BindScreenshots(c);
        BindClips(c);
        BindPlayerDeaths(c);
        BindBossDeath(c);
        BindServerNotifications(c);
        BindPlayerNotifications(c);
        BindWeeklyReport(c);
        DeclareKeyContexts();

        EnableMod.SettingChanged += (s, e) => ModLog.Info("Config: EnableMod = " + EnableMod.Value +
                                                          (EnableMod.Value ? ", the mod is on" : ", the mod is inert"));
    }

    /// <summary>
    ///     The mod reads its own shortcut settings (screenshots, clip, report window); this tells KydlCore where they act, so
    ///     the key conflict window does not warn about a key of another mod that only acts in a different situation.
    /// </summary>
    private static void DeclareKeyContexts()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.DeclareKeyContexts: five keys act in '{KeySituation}'");
        }

        KyKey.DeclareContext(ClientConfig.ScreenshotKey, KeySituation);
        KyKey.DeclareContext(ClientConfig.ScreenshotHudHiddenKey, KeySituation);
        KyKey.DeclareContext(ClientConfig.ScreenshotHudPlayerHiddenKey, KeySituation);
        KyKey.DeclareContext(ClipConfig.Key, KeySituation);
        KyKey.DeclareContext(ReportConfig.WindowKey, KeySituation);
    }

    // ---- [Chat]
    // --------------------------------------------------------------------------------------------------------------
    private static void BindChat(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindChat(c={c})");
        }

        ServerConfig.Enabled = SyncedConfig.Bind("General", "Enable Chat",
            ConfigMigration.Old(c, "General", "Enable Chat", "Chat", "Enable"),
            "Enable the Valheim chat -> Discord relay. Synced from the server. When off, nothing is posted to the " +
            "chat webhooks.");
        ServerConfig.WebhookUrl = AdminOnly.Bind("Chat", "Server - Webhook URL", "",
            "Fallback Discord webhook URL. Used only when the specific Normal/Shout webhook is empty. Server-side " +
            "only: players never receive it.");
        ServerConfig.NormalWebhookUrl = AdminOnly.Bind("Chat", "Server - Normal Webhook URL", "",
            "Discord webhook URL for normal chat. Server-side only: players never receive it.");
        ServerConfig.ShoutWebhookUrl = AdminOnly.Bind("Chat", "Server - Shout Webhook URL", "",
            "Discord webhook URL for shouts. Server-side only: players never receive it.");
        ServerConfig.MaxMessageLength = SyncedConfig.Bind("Chat", "Server - Max Message Length", Number1800,
            new ConfigDescription(
                "Maximum message text sent to Discord. Discord content is additionally wrapped in an ANSI code block.",
                new AcceptableValueRange<int>(100, 1900)));
        ServerConfig.NameDisplay = SyncedConfig.Bind("Chat", "Server - Name Display", NameDisplayMode.NameOnly,
            "Discord webhook username format. NameOnly = Bjorn. NameWithNumber = Bjorn [1], Bjorn [2] for duplicate " +
            "character names. NameWithIdSuffix = Bjorn [5678], using only the last 4 digits of the platform ID.");
        ServerConfig.ShoutAnsi = SyncedConfig.Bind("Chat", "Server - Shout Prefix", "\u001b[2;31m",
            "ANSI escape sequence placed before a shout.");
        ServerConfig.NormalAnsi = SyncedConfig.Bind("Chat", "Server - Normal Prefix", "\u001b[2;36m",
            "ANSI escape sequence placed before normal chat.");
        ServerConfig.QueueLimit = SyncedConfig.Bind("Chat", "Server - Queue Limit", Number100, new ConfigDescription(
            "Maximum queued Discord messages. Oldest messages are discarded if the queue is full. The weekly " +
            "report's messages are not counted and never discarded.",
            new AcceptableValueRange<int>(10, 1000)));
        ServerConfig.SendIntervalMs = SyncedConfig.Bind("Chat", "Server - Minimum Send Interval Ms", Number250,
            new ConfigDescription(
                "Minimum delay between webhook requests. This is intentionally paced to avoid webhook rate-limit " +
                "bursts.",
                new AcceptableValueRange<int>(50, 5000)));
        ClientConfig.ChatEnabled = c.Bind("Chat", "Client - Enabled", true,
            "Send the chat you type in this game to the server so it can be relayed to Discord. Turn off to keep " +
            "your own chat out of Discord. " +
            "(The server must also have [Chat] Enable on.)");
        ClientConfig.ChatMaxMessageLength = c.Bind("Chat", "Client - Max Message Length", Number1000,
            new ConfigDescription(
                "Maximum characters sent by the client. The server applies its own limit too.",
                new AcceptableValueRange<int>(1, 1000)));
    }

    // ---- [Screenshots]
    // -------------------------------------------------------------------------------------------------------
    private static void BindScreenshots(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindScreenshots(c={c})");
        }

        ClientConfig.ScreenshotServerEnabled = SyncedConfig.Bind("General", "Enable Screenshots",
            ConfigMigration.Old(c, "General", "Enable Screenshots", "Screenshots", "Enable"),
            "Allow manual screenshots to be sent to Discord. Synced from the server: turn off to disable the feature " +
            "for every player. " +
            "Only admins can change it while [General] Server - Lock Configuration is on.");
        ClientConfig.ScreenshotWebhookUrl = SyncedConfig.Bind("Screenshots", "Server - Webhook URL", "",
            "GLOBAL screenshot webhook: the normal screenshots go here, and so do the screenshots without HUD (and " +
            "without HUD and player) whose own webhook below is empty. Discord webhook URL used by clients for " +
            "manual screenshots. Set by the server admin: the server's value is sent to every " +
            "player, and only admins can change it while [General] Server - Lock Configuration is on. Players' games " +
            "receive this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the " +
            "webhook in Discord if it leaks.");
        ClientConfig.ScreenshotHudHiddenWebhookUrl = SyncedConfig.Bind("Screenshots", "Server - HUD Hidden Webhook URL",
            "",
            "Discord webhook URL for the screenshots WITHOUT HUD. Empty = they go to [Screenshots] Server - Webhook " +
            "URL. Synced like the global one: players' games receive it, so anyone who joins can read it. " +
            "Only admins can change it while [General] Server - Lock Configuration is on.");
        ClientConfig.ScreenshotHudPlayerHiddenWebhookUrl = SyncedConfig.Bind("Screenshots",
            "Server - HUD And Player Hidden Webhook URL", "",
            "Discord webhook URL for the screenshots WITHOUT HUD and WITHOUT the player's character. Empty = they go " +
            "to [Screenshots] Server - Webhook URL. Synced like the global one: players' games receive it, so " +
            "anyone who joins can read it. " +
            "Only admins can change it while [General] Server - Lock Configuration is on.");
        ClientConfig.ScreenshotNormalEnabled = c.Bind("Screenshots", "Client - Normal Enabled", true,
            "Allow the normal screenshot (HUD on) in this game. Off = its key does nothing and its button in the F6 " +
            "hub is hidden. [Screenshots] Client - Enabled switches all three kinds.");
        ClientConfig.ScreenshotHudHiddenEnabled = c.Bind("Screenshots", "Client - HUD Hidden Enabled", true,
            "Allow the screenshot without HUD in this game. Off = its key does nothing and its button in the F6 hub " +
            "is hidden.");
        ClientConfig.ScreenshotHudPlayerHiddenEnabled = c.Bind("Screenshots", "Client - HUD And Player Hidden Enabled",
            true,
            "Allow the screenshot without HUD and without your character in this game. Off = its key does nothing " +
            "and its button in the F6 hub is hidden.");
        ClientConfig.ScreenshotEnabled = c.Bind("Screenshots", "Client - Enabled", true,
            "Allow screenshots in this game: off = none of the three kinds works. Turn off if you never want to send " +
            "screenshots. " +
            "(The server must also have [Screenshots] Enable on.)");
        ClientConfig.ScreenshotKey = c.Bind("Screenshots", "Client - Key", new KeyboardShortcut(KeyCode.PageUp),
            "Key that captures the current rendered Valheim screen and sends it to Discord. Set to None to disable " +
            "the hotkey.");
        ClientConfig.ScreenshotHudHiddenKey = c.Bind("Screenshots", "Client - HUD Hidden Key",
            new KeyboardShortcut(KeyCode.P),
            "Key that hides the whole HUD (like Ctrl+F3), takes a screenshot and shows the HUD again. Does nothing " +
            "while you type in the chat, the console or a text box. Set to None to disable.");
        ClientConfig.ScreenshotHudPlayerHiddenKey = c.Bind("Screenshots", "Client - HUD And Player Hidden Key",
            new KeyboardShortcut(KeyCode.P, KeyCode.LeftAlt),
            "Key that hides the HUD and your own character, takes a screenshot and brings both back. Does nothing " +
            "while you type in the chat, the console or a text box. Set to None to disable.");
        ClientConfig.ScreenshotPad = KyPadCombo.Bind(c, "Screenshots", "Client - Pad",
            "JoyLTrigger+JoyLBumper+JoyDPadUp",
            "Gamepad combo (hold LT + LB, press D-pad up): takes a screenshot and sends it to Discord (same as " +
            "Client - Key). None = off.");
        ClientConfig.ScreenshotHudPad = KyPadCombo.Bind(c, "Screenshots", "Client - HUD Hidden Pad",
            "JoyLTrigger+JoyLBumper+JoyDPadRight",
            "Gamepad combo (hold LT + LB, press D-pad right): screenshot with the HUD hidden (same as Client - HUD " +
            "Hidden Key). None = off.");
        ClientConfig.ScreenshotBarePad = KyPadCombo.Bind(c, "Screenshots", "Client - HUD And Player Hidden Pad",
            "JoyLTrigger+JoyLBumper+JoyDPadLeft",
            "Gamepad combo (hold LT + LB, press D-pad left): screenshot with the HUD and your character hidden (same " +
            "as the matching key). None = off.");
        ClientConfig.IncludeScreenshotPlayerName = c.Bind("Screenshots", "Client - Include Player Name", true,
            "Use the local Valheim character name as the Discord webhook username for manual screenshots.");
    }

    // ---- [Clips]
    // -------------------------------------------------------------------------------------------------------------
    private static void BindClips(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindClips(c={c})");
        }

        ClipConfig.ServerEnabled = SyncedConfig.Bind("General", "Enable Clips",
            ConfigMigration.Old(c, "General", "Enable Clips", "Clips", "Enable"),
            "Allow clips to be sent to Discord. Synced from the server: turn off to disable the feature for every " +
            "player. " +
            "Only admins can change it while [General] Server - Lock Configuration is on.");
        ClipConfig.WebhookUrl = SyncedConfig.Bind("Clips", "Server - Webhook URL", "",
            "Discord webhook URL used by clients for clips. Set by the server admin: the server's value is sent to " +
            "every player, " +
            "and only admins can change it while [General] Server - Lock Configuration is on. Players' games receive " +
            "this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the webhook " +
            "in Discord if it leaks.");
        ClipConfig.ClientEnabled = c.Bind("Clips", "Client - Enabled", true,
            "Allow the clip hotkey in this game. Turn off if you never want to send clips. " +
            "(The server must also have [Clips] Enable on.)");
        ClipConfig.Pad = KyPadCombo.Bind(c, "Clips", "Client - Pad", "JoyLTrigger+JoyLBumper+JoyDPadDown",
            "Gamepad combo (hold LT + LB, press D-pad down): saves a clip and sends it to Discord (same as Client - " +
            "Key). None = off.");
        ClipConfig.Key = c.Bind("Clips", "Client - Key", new KeyboardShortcut(KeyCode.PageDown),
            "Key, or two keys pressed together, that save a clip and send it to Discord. " +
            "Examples: PageDown, or F9 + LeftControl (hold both; the order you press them in does not matter). " +
            "Other keys held at the same time are ignored. Set to None to disable the hotkey.");
        ClipConfig.IncludePlayerName = c.Bind("Clips", "Client - Include Player Name", true,
            "Add a line with your character name to the message that carries the clip, so the others can see who " +
            "saved it. " +
            "Discord always shows \"" + ClipConfig.SenderName + "\" as the sender.");
        ClipConfig.PreDuration = c.Bind("Clips", "Client - Pre Duration", Number4, new ConfigDescription(
            "Seconds of footage before the key press that go into the clip. Allowed range is 2 to 4 (the frame " +
            "buffer keeps about 4 seconds).",
            new AcceptableValueRange<int>(2, 4)));
        ClipConfig.PostDuration = c.Bind("Clips", "Client - Post Duration", Number4, new ConfigDescription(
            "Seconds of footage after the key press that go into the clip. Allowed range is 2 to 4. The clip is sent " +
            "once this time has passed.",
            new AcceptableValueRange<int>(2, 4)));
    }

    // ---- [Player Deaths]
    // -----------------------------------------------------------------------------------------------------
    private static void BindPlayerDeaths(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindPlayerDeaths(c={c})");
        }

        ClientConfig.DeathServerEnabled = SyncedConfig.Bind("General", "Enable Player Deaths",
            ConfigMigration.Old(c, "General", "Enable Player Deaths", "Player Deaths", "Enable"),
            "Enable player death messages (in-game shout and Discord message, with a video when videos are on). " +
            "Synced from the server: " +
            "turn off to disable the feature for every player. Only admins can change it while [General] Server - " +
            "Lock Configuration is on.");
        ClientConfig.DeathVideoWebhookUrl = SyncedConfig.Bind("Player Deaths", "Server - Webhook URL", "",
            "Discord webhook URL used by clients for death videos and death messages. Set by the server admin: the " +
            "server's value is sent " +
            "to every player, and only admins can change it while [General] Server - Lock Configuration is on. " +
            "Players' games receive this URL, so anyone who joins can read it: use a dedicated webhook/channel " +
            "and delete the webhook in Discord if it leaks.");
        ClientConfig.DeathEnabled = c.Bind("Player Deaths", "Client - Enabled", true,
            "Announce this player's deaths: the in-game death shout and the Discord death message. Turn off to keep " +
            "your deaths out of chat and Discord. " +
            "(The server must also have [Player Deaths] Enable on.)");
        ClientConfig.DeathVideoEnabled = c.Bind("Player Deaths", "Client - Video Enabled", true,
            "Create a short WebP video around the local player's death. Turn off to send only the death message, " +
            "with no video. " +
            "This also keeps the rolling frame buffer that boss death videos can reuse (see [Boss Death]).");
        ClientConfig.DeathVideoFps = c.Bind("Player Deaths", "Client - Video FPS", Number30, new ConfigDescription(
            "Frames per second for death videos.",
            new AcceptableValueList<int>(20, 30)));
        ClientConfig.DeathVideoResolution = c.Bind("Player Deaths", "Client - Video Resolution", "960x540",
            new ConfigDescription(
                "Death video resolution.",
                new AcceptableValueList<string>("480x270", "640x360", "960x540")));
        ClientConfig.DeathVideoPreDuration = c.Bind("Player Deaths", "Client - Video Pre Duration", Number4,
            new ConfigDescription(
                "Seconds captured before death. Allowed range is 2 to 4.",
                new AcceptableValueRange<int>(2, 4)));
        ClientConfig.DeathVideoPostDuration = c.Bind("Player Deaths", "Client - Video Post Duration", Number4,
            new ConfigDescription(
                "Seconds captured after death. Allowed range is 2 to 4.",
                new AcceptableValueRange<int>(2, 4)));
        ClientConfig.DeathCameraEnabled = c.Bind("Player Deaths", "Client - Death Camera", true,
            "After you die, smoothly lift the camera up and look down at your body, so the death video ends on a " +
            "cinematic shot. " +
            "It also moves your own view for those few seconds. Only used while a death video is being recorded.");
        ClientConfig.DeathCameraHeight = c.Bind("Player Deaths", "Client - Death Camera Height", Number6,
            new ConfigDescription(
                "How many metres the death camera rises above where it was when you died. It stops short of ceilings " +
                "and other obstacles.",
                new AcceptableValueRange<float>(1f, 15f)));
        ClientConfig.DeathCameraLookAtKiller = c.Bind("Player Deaths", "Client - Death Camera Look At Killer", true,
            "While rising, turn the camera from your body towards whatever killed you, as far as it can without " +
            "losing your body from view. " +
            "Has no effect for deaths without a killer (falling, drowning, ...).");
    }

    // ---- [Boss Death]
    // --------------------------------------------------------------------------------------------------------
    private static void BindBossDeath(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindBossDeath(c={c})");
        }

        BossConfig.Enabled = SyncedConfig.Bind("General", "Enable Boss Death",
            ConfigMigration.Old(c, "General", "Enable Boss Death", "Boss Death", "Enable"),
            "Announce boss deaths in Discord (embed) and, optionally, with a short video. Synced from the server: " +
            "turn off to disable the feature for every player.");
        BossConfig.WebhookUrl = SyncedConfig.Bind("Boss Death", "Server - Webhook URL", "",
            "Discord webhook URL for boss death announcements. The server posts the embed to it; the player whose " +
            "game " +
            "owns the boss when it dies uploads the video to it. Set by the server admin: the server's value is sent " +
            "to every player, " +
            "and only admins can change it while [General] Server - Lock Configuration is on. Players' games receive " +
            "this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the webhook " +
            "in Discord if it leaks.");
        BossConfig.WebhookUsername = SyncedConfig.Bind("Boss Death", "Server - Webhook Username",
            "Boss Death Announcement!",
            "Name shown as the sender of the embed and of the video. Synced from the server; only admins can change " +
            "it while [General] Server - Lock Configuration is on.");
        BossConfig.VideoSource = SyncedConfig.Bind("Boss Death", "Server - Video Source", BossConfig.VideoSourceOwner,
            new ConfigDescription(
                "Whose game records the boss death video. \"Boss Owner\" (default): the player whose game owns the " +
                "boss when it dies. " +
                "\"Last Attacker\": the player who landed the last hit, who is almost certainly facing the boss. " +
                "NOTE for admins: with \"Last Attacker\" the video is recorded by that player's own game, so THEIR " +
                "client settings apply: " +
                "[Player Deaths] Client - Video FPS and Client - Video Resolution (and [Player Deaths] Client - " +
                "Video Enabled must be on), plus their own " +
                "[Boss Death] Client - Enabled, Client - Video Enabled and Client - Video Pre/Post Duration. Your " +
                "settings and the boss owner's settings are not used. " +
                "If the last attacker cannot record (mod missing, video off, busy, no reply), the boss owner's video " +
                "is used instead. " +
                "Synced from the server; only admins can change it while [General] Server - Lock Configuration is on.",
                new AcceptableValueList<string>(BossConfig.VideoSourceOwner, BossConfig.VideoSourceLastAttacker)));
        BossConfig.ClientEnabled = c.Bind("Boss Death", "Client - Enabled", true,
            "Take part in boss death announcements from this game: measure the damage you deal to bosses and record " +
            "the boss death video when asked. " +
            "Turn off to opt out completely. (The server must also have [Boss Death] Enable on.)");
        BossConfig.GameChatEnabled = c.Bind("Boss Death", "Client - Game Chat Message", true,
            "Say the boss death in the in-game chat (a shout everybody on the server sees), even when no Discord " +
            "webhook is set. " +
            "Only the game that owns the boss when it dies sends it. Turn off to keep boss deaths out of the game " +
            "chat.");
        BossConfig.VideoEnabled = c.Bind("Boss Death", "Client - Video Enabled", true,
            "Upload a short video of the moment the boss died. Turn off to post only the \"has fallen\" message, " +
            "with no video. Only the client that records it (see Server - Video Source) needs this on.");
        BossConfig.VideoFps = c.Bind("Boss Death", "Client - Video FPS", Number30, new ConfigDescription(
            "Frames per second for the boss death video. Only used when [Player Deaths] Client - Video Enabled is " +
            "off; otherwise the boss video reuses the death video frames and its FPS.",
            new AcceptableValueList<int>(20, 30)));
        BossConfig.VideoResolution = c.Bind("Boss Death", "Client - Video Resolution", "960x540", new ConfigDescription(
            "Boss death video resolution. Only used when [Player Deaths] Client - Video Enabled is off; otherwise " +
            "the boss video reuses the death video frames and its resolution.",
            new AcceptableValueList<string>("480x270", "640x360", "960x540")));
        BossConfig.VideoPreDuration = c.Bind("Boss Death", "Client - Video Pre Duration", Number4,
            new ConfigDescription(
                "Seconds captured before the boss dies. Allowed range is 2 to 4.",
                new AcceptableValueRange<int>(2, 4)));
        BossConfig.VideoPostDuration = c.Bind("Boss Death", "Client - Video Post Duration", Number4,
            new ConfigDescription(
                "Seconds captured after the boss dies. Allowed range is 2 to 4.",
                new AcceptableValueRange<int>(2, 4)));
    }

    // ---- [Server Notifications]
    // ----------------------------------------------------------------------------------------------
    private static void BindServerNotifications(ConfigFile c)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ModSettings.BindServerNotifications(c={c})");
        }

        ServerConfig.ServerNotificationsEnabled = AdminOnly.Bind("General", "Enable Server Notifications",
            ConfigMigration.Old(c, "General", "Enable Server Notifications", "Server Notifications", "Enable"),
            "Enable server up/down/restart notifications in a dedicated Discord channel/webhook. (Player join/leave " +
            "messages have their own [Player Notifications] section.)");
        ServerConfig.ServerNotificationsWebhookUrl = AdminOnly.Bind("Server Notifications", "Server - Webhook URL", "",
            "Discord webhook URL for server up/down/restart notifications. Server-side only: players never receive " +
            "it.");
        ServerConfig.UseDiscordWebhookName = SyncedConfig.Bind("Server Notifications",
            "Server - Use Discord Webhook Name", false,
            "Unchecked: messages are sent with the username \"" + ServerConfig.ServerNotificationsWebhookName + "\". " +
            "Checked: no username is sent, so Discord shows the name that is set on the webhook itself (Channel " +
            "settings > Integrations > Webhooks). " +
            "Synced from the server; only admins can change it while [General] Server - Lock Configuration is on.");
        ServerConfig.ServerUpNotification = AdminOnly.Bind("Server Notifications", "Server - Up Notification", true,
            "Send a notification when the Valheim server starts. A start within Server - Restart Window Seconds of a " +
            "clean shutdown is reported as a restart instead.");
        ServerConfig.ServerDownNotification = AdminOnly.Bind("Server Notifications", "Server - Down Notification", true,
            "Send a notification when the Valheim server shuts down cleanly.");
        ServerConfig.ServerRestartNotification = AdminOnly.Bind("Server Notifications", "Server - Restart Notification",
            true,
            "Send a notification when the server starts shortly after a clean shutdown (see Server - Restart Window " +
            "Seconds).");
        ServerConfig.ServerRestartWindowSeconds = AdminOnly.Bind("Server Notifications",
            "Server - Restart Window Seconds", Number120, new ConfigDescription(
                "A startup counts as a restart only if it happens within this many seconds of the last clean " +
                "shutdown. " +
                "The time includes the server booting and loading the world. Later startups are reported as Server " +
                "Up. " +
                "Raise it if your server takes longer than this to come back during a real restart.",
                new AcceptableValueRange<int>(10, 3600)));
    }
}
