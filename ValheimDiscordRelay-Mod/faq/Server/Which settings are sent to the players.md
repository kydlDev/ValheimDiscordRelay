Which settings are sent to the players?

The mod uses ServerSync for the shared settings and a small admin-only channel for the server-only ones. Players do not enter webhooks; the admin sets them in the **server's** config, in the file or live in the KY hub (F6).

- Webhooks the **players' games upload to** (screenshots, clips, death videos and messages, boss videos) are synced to every client. This is needed because each game posts its own file straight to Discord. It means **these URLs are not secret**.
- Webhooks **only the server uses** (chat, server notifications, player notifications, weekly report) stay on the server and are never sent to ordinary players. An admin's game fetches them over a separate admin-only channel (the server checks `adminlist.txt` on every request), so the admin can read and change them in the KY hub; nobody else receives them.
- Settings marked as synced in the settings list are sent to players and can only be changed by admins while `[General] Server - Lock Configuration` is on; other players see them locked in the KY hub.
