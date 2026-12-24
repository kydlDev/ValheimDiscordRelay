What do I need to install it and to update from 1.x?

**Requirements**

- Valheim 1.0.30
- BepInEx 5.4.2360 (BepInEx 5.4.23.6)
- **KydlCore** 1.3.0 (the KydlDev shared runtime: the KY hub window, the Settings tab and the shared log). It is installed with the mod by a mod manager, and is needed on the dedicated server as well.
- Install the mod on the dedicated server **and on every player's game, all with exactly the same version.** The server refuses players who have no mod, an older version or a newer version.
- Worlds hosted from Valheim's own menu (no dedicated server) work too: install the mod on the host and set the webhook URLs in the host's config. The same version check applies to the players who join the host.
- Death videos, boss videos and clips are encoded with a bundled **Windows program** (libwebp's `img2webp.exe`). A game that cannot run it still sends the death and boss messages, without the video; a clip then fails with a notice in game.

**Installation and updating**

Install the Thunderstore/Hexium package, or place `ValheimDiscordRelay.dll` in `BepInEx/plugins/ValheimDiscordRelay/`. Do this on the server and on every client.

**Updating from 1.x:** version 2.0.0 is one plugin with a new id (`com.kydldev.ValheimDiscordRelay`) and one new config file, `BepInEx/config/com.kydldev.ValheimDiscordRelay.cfg`. The old `ValheimDiscordRelay.cfg` is no longer read: remove it, start the game once so the new file is written, then fill in your webhooks again (or paste them into the KY hub, F6). Each section's `Enable` switch is now simply `Enable`, and the `[Admin]` section is now `[General]`. Remove the old 1.x plugin file so only one copy loads.
