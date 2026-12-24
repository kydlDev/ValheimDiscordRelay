# Valheim Discord Relay

Connects your world to Discord through webhooks: chat, deaths, boss kills, players and server status, a weekly report, and screenshots and clips with one key press.

## Features

| Feature | What it does |
|---|---|
| **Chat relay** | Normal chat and shouts under the player's name. Whispers are never sent |
| **Deaths** | One of 317 messages that fits the cause, in game and in Discord, with a short video |
| **Boss kills** | Portrait, top damage dealer and a short video |
| **Screenshots** | PageUp; **P** without the HUD; **Alt + P** without the HUD and your character |
| **Clips** | PageDown saves the last 4 and the next 4 seconds |
| **Players and server** | Who joined or left, and when the server is up, restarted or going down |
| **Weekly report** | Kills, deaths, damage and bosses, for the server and for every player |
| **Report window** | **Home** shows the same numbers in game, at any time |

Every feature has its own switch, and every player can opt out.

## Quick start
1. In Discord, create a webhook for each feature you want (Channel settings > Integrations > Webhooks).
2. Install the mod and KydlCore on the server and on every player's game, and start the server once.
3. As an admin, press **F6** in game, pick Valheim Discord Relay and paste the addresses. Or enter them in the server's `BepInEx/config/com.kydldev.ValheimDiscordRelay.cfg`.

Players get the shared settings when they join; they do not enter webhooks. A feature without a webhook sends nothing. If you host from the game's own menu, your game is the server.

## Keys

| Action | Key | Gamepad (hold LT + LB) |
|---|---|---|
| Screenshot | PageUp | D-pad up |
| Screenshot without HUD | P | D-pad right |
| Screenshot without HUD and character | Alt + P | D-pad left |
| Clip | PageDown | D-pad down |
| Report window | Home | R3 |

Gamepad support has not been tested with a real controller yet.

## Settings
Every setting has its description on the F6 page and in the config file. The names say whose they are:

- **Server - ...** is set by the admin, for everybody.
- **Client - ...** is each player's own choice: keys, video quality, death camera, or not taking part at all.

A feature works when its `Enable` in `[General]` and the player's `Client - Enabled` are both on. The most useful ones:

| Setting | Default | What it does |
|---|---|---|
| Server - Lock Configuration | true | Only admins can change the shared settings. Leave it on |
| Server - Require Same Version | true | Players without the mod cannot join. Another version is always refused |
| Client - Video Enabled | true | Off: only the message, without a video |
| Client - Video FPS, Client - Video Resolution | 30, 960x540 | Use 20 FPS or a smaller size on a slow PC |
| Client - Death Camera | true | Raises the camera after you die |
| Server - Report Day, Server - Report Time | Sunday, 20:00 | When the weekly report is posted (server time) |
| Server - Send Test Report | false | Posts a test report right now |

The FAQ on the mod page explains every setting and answers the how-to and troubleshooting questions.

## Security and privacy
- **Players can read the webhooks of screenshots, clips, deaths and boss videos**, because their own game uploads the files. Use a channel of its own for these, and delete a webhook in Discord if it leaks.
- The webhooks for chat, notifications and the weekly report stay on the server; only admins can read them.
- Addresses are blurred in the F6 menu and never written to the log.
- No message can ping anybody, and the mod sends nothing anywhere except to your webhooks.

## Good to know
- Videos are made with a bundled Windows program. On another system you get the message without a video.
- Kills and damage are counted by the game that owns the creature, so that player needs the mod.
- **Nothing arrives?** Check the webhook, the feature's `Enable` and `Client - Enabled`, then `BepInEx/LogOutput.log`. The FAQ on the mod page has more answers.

## Credits
Bundles [ServerSync](https://github.com/blaxxun-boop/ServerSync) (Copyright 2021 Tykea; permission notice in `src/Integrations/Harmony/ServerSync/LICENSE.txt`), with local changes for the version check described in that file's header, and Google's official libwebp `img2webp` encoder.

---

![KydlDev](https://raw.githubusercontent.com/kydlDev/.github/main/branding/KydlDev-banner-960x240.png)

## Get help and stay in touch
Questions, bug reports, ideas or mod requests? Come say hi in the **KydlDev Discord**: **https://discord.gg/tX2CcTNC4W**
Everyone is welcome, and it is the quickest way to reach me. Source code and issues: https://github.com/kydlDev
