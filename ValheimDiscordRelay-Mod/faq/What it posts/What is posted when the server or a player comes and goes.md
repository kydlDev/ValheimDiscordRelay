What is posted when the server or a player comes and goes?

**Server notifications**

`[Server Notifications]` posts `Server **My World** is up.`, `... restarted.` or `... is going down.` A start within `Server - Restart Window Seconds` of a clean shutdown counts as a restart.

**Player notifications**

`[Player Notifications]` posts when someone joins or leaves, with the current population:

```text
{Player.name} has joined the world. Population: {players.count}. Good luck!
{Player.name} had to leave us. Hope they had fun. Population: {players.count}.
```

There is exactly one join per connection and one leave per disconnect; nothing is posted on a respawn.
