What do the death messages look like?

When the local player dies, the game works out what killed them from Valheim's hit data, picks a message for that kind of death and:

1. **shouts it in game chat** 5 seconds after the death (so it never ends up in the video), and
2. **sends it to Discord** through `[Player Deaths] Server - Webhook URL`, in a code block, together with the death video. With `Client - Video Enabled` off, only the message is sent (for players who cannot or do not want to record).

Both need `[General] Enable Player Deaths` and `Client - Enabled` on. Without a webhook the shout still happens and the log says why nothing went to Discord. Logging out or quitting is never counted as a death.

**Which message.** Every kind of death has its own list, and one line is picked at random. **A line is never used again within the last 7 deaths of the same kind** (for a list shorter than 8 lines, as late as possible).

| Kind of death | Lines |
| --- | --- |
| Killed by an animal, no star | 25 |
| Killed by an animal, one star | 25 |
| Killed by an animal, two or more stars | 25 |
| Killed by another enemy | 26 |
| Killed by a boss or special enemy (names with a colour tag, such as Geirrhafa; the name is shown in red in Discord) | 16 |
| Environmental death (burning, freezing, poison, smoke, lava, falling, the edge of the world and so on; the line names the cause) | 26 |
| Crushed: falling tree, cart, boat, collapsing structure, stalagmite, drawbridge, turret, catapult, impact | 16 each (9 lists) |
| Drowned while swimming | 15 |
| Boiled in the Ashlands sea | 15 |

**Unknown causes** use Valheim's own death text, or `got killed by Unknown.`

**Good to know.**

- The killer is named correctly even if it dies before you do. Burning and poison deaths are credited to the creature that hit you shortly before, and a death caused by another player names that player.
- Creature stars are shown as emoji in Discord and as `(2 stars)` in game chat.
- Dying again within 30 seconds sends the message without a new video, and quitting while a video is still being made sends the message at once.
