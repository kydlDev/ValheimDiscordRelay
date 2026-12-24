What data leaves my PC and how do I opt out?

- **Players can read the shared webhooks** (screenshots, clips, death and boss videos), because each game uploads its own files. Use a dedicated webhook and channel for each, and delete a webhook in Discord if it leaks.
- **Webhooks only the server uses** (chat, server and player notifications, weekly report) are never sent to ordinary players.
- **Keep `[General] Server - Lock Configuration` on** (default), otherwise any player can change synced settings, webhooks included.
- **Nothing can ping anyone:** every message the mod sends has mentions disabled.
- **What leaves a player's PC:** only what the features send to your webhooks. The mod makes no other network requests.
- **Opt-out:** every `Client - Enabled` switch lets a player keep their chat, deaths, kills, screenshots and clips out of Discord and the report.
