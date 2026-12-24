Which files does the mod create?

| File | Purpose |
| --- | --- |
| `BepInEx/config/com.kydldev.ValheimDiscordRelay.cfg` | All settings. |
| `BepInEx/config/ValheimDiscordRelay.report.uss` | Style sheet of the in-game report window, Classic style (created on first use). |
| `BepInEx/config/ValheimDiscordRelay.report.modern.uss` | The same for the Modern style (created the first time that style is used). |
| `BepInEx/cache/ValheimDiscordRelay.WeeklyReport.txt` | Weekly statistics and the counted boss kills (server). |
| `BepInEx/cache/ValheimDiscordRelay.BossAnnounced.txt` | Boss deaths already announced (server). |
| `BepInEx/cache/ValheimDiscordRelay.clean-shutdown` | Marks a clean shutdown so the next start can be told apart as a restart (server). |
| `BepInEx/cache/ValheimDiscordRelay.ScreenshotStrategy.txt` | The screenshot capture strategy that works on this PC (client). |
| `BepInEx/cache/ValheimDiscordRelay/WebPTool/` | The video encoder, unpacked from the DLL (client). |
| `<system temp>/ValheimDiscordRelay/` | Frames staged for a video while it is encoded; removed afterwards. |
