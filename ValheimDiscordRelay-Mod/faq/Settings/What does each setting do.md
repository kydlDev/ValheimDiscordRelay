What does each setting do?

Press **F6** to change them in the game. The names below are the ones in the config file.

**Boss Death**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Discord webhook URL for boss death announcements. The server posts the embed to it; the player whose game owns the boss when it dies uploads the video to it. Set by the server admin: the server's value is sent to every player, and only admins can change it while [General] Server - Lock Configuration is on. Players' games receive this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the webhook in Discord if it leaks. |
| Server - Webhook Username | Boss Death Announcement! | Name shown as the sender of the embed and of the video. Synced from the server; only admins can change it while [General] Server - Lock Configuration is on. |
| Server - Video Source | Boss Owner | Whose game records the boss death video. "Boss Owner" (default): the player whose game owns the boss when it dies. "Last Attacker": the player who landed the last hit, who is almost certainly facing the boss. NOTE for admins: with "Last Attacker" the video is recorded by that player's own game, so THEIR client settings apply: [Player Deaths] Client - Video FPS and Client - Video Resolution (and [Player Deaths] Client - Video Enabled must be on), plus their own [Boss Death] Client - Enabled, Client - Video Enabled and Client - Video Pre/Post Duration. Your settings and the boss owner's settings are not used. If the last attacker cannot record (mod missing, video off, busy, no reply), the boss owner's video is used instead. Synced from the server; only admins can change it while [General] Server - Lock Configuration is on. |
| Client - Enabled | true | Take part in boss death announcements from this game: measure the damage you deal to bosses and record the boss death video when asked. Turn off to opt out completely. (The server must also have [Boss Death] Enable on.). |
| Client - Game Chat Message | true | Say the boss death in the in-game chat (a shout everybody on the server sees), even when no Discord webhook is set. Only the game that owns the boss when it dies sends it. Turn off to keep boss deaths out of the game chat. |
| Client - Video Enabled | true | Upload a short video of the moment the boss died. Turn off to post only the "has fallen" message, with no video. Only the client that records it (see Server - Video Source) needs this on. |
| Client - Video FPS | 30 | Frames per second for the boss death video. Only used when [Player Deaths] Client - Video Enabled is off; otherwise the boss video reuses the death video frames and its FPS. |
| Client - Video Resolution | 960x540 | Boss death video resolution. Only used when [Player Deaths] Client - Video Enabled is off; otherwise the boss video reuses the death video frames and its resolution. |
| Client - Video Pre Duration | 4 | Seconds captured before the boss dies. Allowed range is 2 to 4. |
| Client - Video Post Duration | 4 | Seconds captured after the boss dies. Allowed range is 2 to 4. |

**Chat**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Fallback Discord webhook URL. Used only when the specific Normal/Shout webhook is empty. Server-side only: players never receive it. |
| Server - Normal Webhook URL | empty | Discord webhook URL for normal chat. Server-side only: players never receive it. |
| Server - Shout Webhook URL | empty | Discord webhook URL for shouts. Server-side only: players never receive it. |
| Server - Max Message Length | 1800 | Maximum message text sent to Discord. Discord content is additionally wrapped in an ANSI code block (100 to 1900). |
| Server - Name Display | NameOnly | Discord webhook username format. NameOnly = Bjorn. NameWithNumber = Bjorn [1], Bjorn [2] for duplicate character names. NameWithIdSuffix = Bjorn [5678], using only the last 4 digits of the platform ID. |
| Server - Shout Prefix | [2;31m | ANSI escape sequence placed before a shout. |
| Server - Normal Prefix | [2;36m | ANSI escape sequence placed before normal chat. |
| Server - Queue Limit | 100 | Maximum queued Discord messages. Oldest messages are discarded if the queue is full. The weekly report's messages are not counted and never discarded (10 to 1000). |
| Server - Minimum Send Interval Ms | 250 | Minimum delay between webhook requests. This is intentionally paced to avoid webhook rate-limit bursts (50 to 5000). |
| Client - Enabled | true | Send the chat you type in this game to the server so it can be relayed to Discord. Turn off to keep your own chat out of Discord. (The server must also have [Chat] Enable on.). |
| Client - Max Message Length | 1000 | Maximum characters sent by the client. The server applies its own limit too (1 to 1000). |

**Clips**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Discord webhook URL used by clients for clips. Set by the server admin: the server's value is sent to every player, and only admins can change it while [General] Server - Lock Configuration is on. Players' games receive this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the webhook in Discord if it leaks. |
| Client - Enabled | true | Allow the clip hotkey in this game. Turn off if you never want to send clips. (The server must also have [Clips] Enable on.). |
| Client - Pad | LT + LB + D-pad down | Gamepad combo (hold LT + LB, press D-pad down): saves a clip and sends it to Discord (same as Client - Key). None = off. on a gamepad: hold the first buttons and press the last one (game button names joined with '+', default LT + LB + D-pad down). None = no gamepad combo. Controller support has not been tested with a real controller. |
| Client - Key | PageDown | Key, or two keys pressed together, that save a clip and send it to Discord. Examples: PageDown, or F9 + LeftControl (hold both; the order you press them in does not matter). Other keys held at the same time are ignored. Set to None to disable the hotkey. |
| Client - Include Player Name | true | Add a line with your character name to the message that carries the clip, so the others can see who saved it. Discord always shows "ValheimRelay Clips" as the sender. |
| Client - Pre Duration | 4 | Seconds of footage before the key press that go into the clip. Allowed range is 2 to 4 (the frame buffer keeps about 4 seconds). |
| Client - Post Duration | 4 | Seconds of footage after the key press that go into the clip. Allowed range is 2 to 4. The clip is sent once this time has passed. |

**DebugLog**

| Setting | Default | What it does |
|---|---|---|
| Enable | false | Also write DEBUG lines (what was captured, queued, sent or skipped, and why) to the BepInEx log. |

**General**

| Setting | Default | What it does |
|---|---|---|
| Enable Mod | true | Master switch. Off = the mod does nothing in this game: no chat relay, screenshots, clips, death or boss videos, notifications or weekly report, and no version check. |
| Server - Lock Configuration | true | When true, only players listed in the server's adminlist.txt can change the synced settings from their game; everyone else's edits are ignored. Set to false to let ANY connected player change them (and have the server save it). |
| Server - Require Same Version | true | When true, the server refuses every player who does not run exactly the same version of this mod as the server: players without the mod, with an older version and with a newer version. They see Valheim's "Incompatible version" message; the server log says who was refused and why. Applies to a dedicated server and to a world hosted from the game's menu. Players who have the mod can still join other servers that do not have it. Set to false to let everybody in (only players with a matching version then relay chat, deaths, kills and so on). |
| Server - Log Successful Sends | false | Log every successful Discord webhook delivery, from every category: chat, server notifications, player notifications, boss deaths and the weekly report (logged by the server), and screenshot / death video / boss video uploads (logged in the log of the game that uploaded them). |
| Enable Chat | true | Enable the Valheim chat -> Discord relay. Synced from the server. When off, nothing is posted to the chat webhooks. |
| Enable Screenshots | true | Allow manual screenshots to be sent to Discord. Synced from the server: turn off to disable the feature for every player. Only admins can change it while [General] Server - Lock Configuration is on. |
| Enable Clips | true | Allow clips to be sent to Discord. Synced from the server: turn off to disable the feature for every player. Only admins can change it while [General] Server - Lock Configuration is on. |
| Enable Player Deaths | true | Enable player death messages (in-game shout and Discord message, with a video when videos are on). Synced from the server: turn off to disable the feature for every player. Only admins can change it while [General] Server - Lock Configuration is on. |
| Enable Boss Death | true | Announce boss deaths in Discord (embed) and, optionally, with a short video. Synced from the server: turn off to disable the feature for every player. |
| Enable Server Notifications | true | Enable server up/down/restart notifications in a dedicated Discord channel/webhook. (Player join/leave messages have their own [Player Notifications] section.). |
| Enable Player Notifications | true | ON: Valheim's own arrival message ("I have arrived!") is intercepted and NOT sent to Discord. Instead the mod posts "<name> has joined the world. Population: <n>. Good luck!" and "<name> had to leave us. Hope they had fun. Population: <n>." to this section's webhook. OFF: the game's arrival message is relayed like any other shout through the normal chat webhook, and no join/leave messages are posted. Synced from the server. |
| Enable Weekly Report | true | Collect weekly statistics (players joined, mob kills, deaths, boss kills, damage) and post them as one embed once a week. Synced from the server: turn off to disable the feature for every player. |

**Player Deaths**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Discord webhook URL used by clients for death videos and death messages. Set by the server admin: the server's value is sent to every player, and only admins can change it while [General] Server - Lock Configuration is on. Players' games receive this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the webhook in Discord if it leaks. |
| Client - Enabled | true | Announce this player's deaths: the in-game death shout and the Discord death message. Turn off to keep your deaths out of chat and Discord. (The server must also have [Player Deaths] Enable on.). |
| Client - Video Enabled | true | Create a short WebP video around the local player's death. Turn off to send only the death message, with no video. This also keeps the rolling frame buffer that boss death videos can reuse (see [Boss Death]). |
| Client - Video FPS | 30 | Frames per second for death videos. |
| Client - Video Resolution | 960x540 | Death video resolution. |
| Client - Video Pre Duration | 4 | Seconds captured before death. Allowed range is 2 to 4. |
| Client - Video Post Duration | 4 | Seconds captured after death. Allowed range is 2 to 4. |
| Client - Death Camera | true | After you die, smoothly lift the camera up and look down at your body, so the death video ends on a cinematic shot. It also moves your own view for those few seconds. Only used while a death video is being recorded. |
| Client - Death Camera Height | 6 | How many metres the death camera rises above where it was when you died. It stops short of ceilings and other obstacles (1 to 15). |
| Client - Death Camera Look At Killer | true | While rising, turn the camera from your body towards whatever killed you, as far as it can without losing your body from view. Has no effect for deaths without a killer (falling, drowning, ...). |

**Player Notifications**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Discord webhook URL for the join/leave messages. Messages are sent as "Player notifications". Server-side only: players never receive it. |
| Server - Arrival Avatar URL | empty | Image URL (http/https) used as the webhook icon for join messages. Leave empty to use the webhook's default Discord icon. Synced from the server; only admins can change it while Lock Configuration is on. |
| Server - Leave Avatar URL | empty | Image URL (http/https) used as the webhook icon for leave messages. Leave empty to use the webhook's default Discord icon. Synced from the server; only admins can change it while Lock Configuration is on. |

**Screenshots**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | GLOBAL screenshot webhook: the normal screenshots go here, and so do the screenshots without HUD (and without HUD and player) whose own webhook below is empty. Discord webhook URL used by clients for manual screenshots. Set by the server admin: the server's value is sent to every player, and only admins can change it while [General] Server - Lock Configuration is on. Players' games receive this URL, so anyone who joins can read it: use a dedicated webhook/channel and delete the webhook in Discord if it leaks. |
| Server - HUD Hidden Webhook URL | empty | Discord webhook URL for the screenshots WITHOUT HUD. Empty = they go to [Screenshots] Server - Webhook URL. Synced like the global one: players' games receive it, so anyone who joins can read it. Only admins can change it while [General] Server - Lock Configuration is on. |
| Server - HUD And Player Hidden Webhook URL | empty | Discord webhook URL for the screenshots WITHOUT HUD and WITHOUT the player's character. Empty = they go to [Screenshots] Server - Webhook URL. Synced like the global one: players' games receive it, so anyone who joins can read it. Only admins can change it while [General] Server - Lock Configuration is on. |
| Client - Normal Enabled | true | Allow the normal screenshot (HUD on) in this game. Off = its key does nothing and its button in the F6 hub is hidden. [Screenshots] Client - Enabled switches all three kinds. |
| Client - HUD Hidden Enabled | true | Allow the screenshot without HUD in this game. Off = its key does nothing and its button in the F6 hub is hidden. |
| Client - HUD And Player Hidden Enabled | true | Allow the screenshot without HUD and without your character in this game. Off = its key does nothing and its button in the F6 hub is hidden. |
| Client - Enabled | true | Allow screenshots in this game: off = none of the three kinds works. Turn off if you never want to send screenshots. (The server must also have [Screenshots] Enable on.). |
| Client - Key | PageUp | Key that captures the current rendered Valheim screen and sends it to Discord. Set to None to disable the hotkey. |
| Client - HUD Hidden Key | P | Key that hides the whole HUD (like Ctrl+F3), takes a screenshot and shows the HUD again. Does nothing while you type in the chat, the console or a text box. Set to None to disable. |
| Client - HUD And Player Hidden Key | P + LeftAlt | Key that hides the HUD and your own character, takes a screenshot and brings both back. Does nothing while you type in the chat, the console or a text box. Set to None to disable. |
| Client - Pad | LT + LB + D-pad up | Gamepad combo (hold LT + LB, press D-pad up): takes a screenshot and sends it to Discord (same as Client - Key). None = off. on a gamepad: hold the first buttons and press the last one (game button names joined with '+', default LT + LB + D-pad up). None = no gamepad combo. Controller support has not been tested with a real controller. |
| Client - HUD Hidden Pad | LT + LB + D-pad right | Gamepad combo (hold LT + LB, press D-pad right): screenshot with the HUD hidden (same as Client - HUD Hidden Key). None = off. on a gamepad: hold the first buttons and press the last one (game button names joined with '+', default LT + LB + D-pad right). None = no gamepad combo. Controller support has not been tested with a real controller. |
| Client - HUD And Player Hidden Pad | LT + LB + D-pad left | Gamepad combo (hold LT + LB, press D-pad left): screenshot with the HUD and your character hidden (same as the matching key). None = off. on a gamepad: hold the first buttons and press the last one (game button names joined with '+', default LT + LB + D-pad left). None = no gamepad combo. Controller support has not been tested with a real controller. |
| Client - Include Player Name | true | Use the local Valheim character name as the Discord webhook username for manual screenshots. |

**Server Notifications**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Discord webhook URL for server up/down/restart notifications. Server-side only: players never receive it. |
| Server - Use Discord Webhook Name | false | Unchecked: messages are sent with the username "Server notifications". Checked: no username is sent, so Discord shows the name that is set on the webhook itself (Channel settings > Integrations > Webhooks). Synced from the server; only admins can change it while [General] Server - Lock Configuration is on. |
| Server - Up Notification | true | Send a notification when the Valheim server starts. A start within Server - Restart Window Seconds of a clean shutdown is reported as a restart instead. |
| Server - Down Notification | true | Send a notification when the Valheim server shuts down cleanly. |
| Server - Restart Notification | true | Send a notification when the server starts shortly after a clean shutdown (see Server - Restart Window Seconds). |
| Server - Restart Window Seconds | 120 | A startup counts as a restart only if it happens within this many seconds of the last clean shutdown. The time includes the server booting and loading the world. Later startups are reported as Server Up. Raise it if your server takes longer than this to come back during a real restart (10 to 3600). |

**Weekly Report**

| Setting | Default | What it does |
|---|---|---|
| Server - Webhook URL | empty | Discord webhook URL for the weekly report. Messages are sent as "Weekly report". Server-side only: players never receive it. |
| Server - Report Day | Sunday | Day of the week the report is posted. Synced from the server; only admins can change it while [General] Server - Lock Configuration is on. |
| Server - Report Time | 20:00 | Time of day the report is posted, 24-hour HH:mm, in the SERVER's local time zone. Synced from the server; only admins can change it while [General] Server - Lock Configuration is on. |
| Server - Send Test Report | false | Debug helper. Set to true to post the report as it stands right now to the webhook, marked as a test. Once set to true, the report is being sent and this option gets set to false instantly.It does not reset the statistics, and the setting turns itself back to false. It fires when the setting changes (an admin in the KY hub, or a live config reload on the server) or at the next server start. Synced from the server; only admins can trigger it while [General] Server - Lock Configuration is on. |
| Server - Window Enabled | true | Let players open the in-game weekly report window, which shows the same numbers as the Discord report as they stand right now. Synced from the server: turn off to disable the window for every player. It has no effect on the Discord report or on what is collected. Only admins can change it while [General] Server - Lock Configuration is on. |
| Client - Enabled | true | Include this player in the weekly report: this game measures the kills and damage you deal and reports your deaths to the server. Turn off to opt out. (The server must also have [Weekly Report] Enable on.). |
| Client - Window Pad | LT + LB + R3 | Gamepad combo (hold LT + LB, press Back): opens and closes the weekly report window (same as Client - Window Key). None = off. on a gamepad: hold the first buttons and press the last one (game button names joined with '+', default LT + LB + Select / Back). None = no gamepad combo. Controller support has not been tested with a real controller. |
| Client - Window Key | Home | Key, or two keys pressed together, that open and close the in-game weekly report window. Examples: Home, or F8 + LeftControl (hold both; the order you press them in does not matter). Set to None to disable the hotkey. Escape also closes the window. |
| Client - Window Scale | 0 | Size of the in-game weekly report window. 0 = automatic (follows your screen height: normal size at 1080p, larger on taller screens). Otherwise 0.7 to 2.0, where 1.0 is the normal size. |
| Client - Window Style | Classic | Look of the in-game weekly report window. Classic = the original flat look. Modern = rounded cards, pill-shaped tabs, a gold primary button, key hints in the footer and Valheim's own fonts. Only the look changes: the same numbers, tabs, keys and window size. It applies the next time the window opens. Each style has its own style sheet in the config folder (ValheimDiscordRelay.report.uss for Classic, ValheimDiscordRelay.report.modern.uss for Modern) that you can edit. |
| Client - Window Width | 0 | Width of the in-game weekly report window, remembered between sessions. It is saved automatically when you drag the window's bottom-right corner, so there is normally no need to edit it. 0 = the default size. The window is never made narrower than its content needs. The unit is the window's own size before Client - Window Scale is applied. |
| Client - Window Height | 0 | Height of the in-game weekly report window, remembered between sessions. It is saved automatically when you drag the window's bottom-right corner, so there is normally no need to edit it. 0 = the default size. The window is never made lower than its content needs. The unit is the window's own size before Client - Window Scale is applied. |
