What is posted when a boss dies?

When a boss dies, the server posts an embed to the boss webhook, and a player's game uploads a short video of the moment as a separate message. With `[Boss Death] Client - Video Enabled` off on the recording game, the embed is posted on its own, without a video.

**The embed** has the boss's portrait, the title `{Boss} has fallen!`, and a random quote naming the top damage dealer and their damage: 26 lines for a party kill and 26 for a solo kill, never repeated within the last 7 kills. With no recorded damage it says `{Boss} has been defeated.`

**In-game chat.** With `[Boss Death] Client - Game Chat Message` on (default), the game that owns the boss also shouts a short line in the game chat (5 lines, for example `Eikthyr has fallen!`). This needs no webhook.

**The video** is recorded by one game, chosen by `Server - Video Source`: `Boss Owner` (default, the game that owns the boss) or `Last Attacker` (the player who landed the last hit, using that player's own video settings; if that game cannot record, the boss owner's video is used). When a video is expected, the embed waits for it, at most 75 seconds.

- **Damage** is measured by the game that owns the boss, so that player needs the mod.
- **Bosses recognised:** Eikthyr, The Elder, Bonemass, Moder, Yagluth, The Queen, Fader and Kall Fimbulbringer (announced once, on the final phase). Any other boss is announced with its in-game name and no images.
- **Announced once:** a boss death reported again, for example after a restart, is not announced twice.
- The portraits are hosted on third-party image sites that Discord fetches; if one is down, the embed is posted without that picture.
