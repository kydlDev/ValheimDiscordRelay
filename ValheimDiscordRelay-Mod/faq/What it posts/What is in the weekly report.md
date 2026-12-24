What is in the weekly report?

**Weekly report**

`[Weekly Report]` posts the report once a week through its own webhook, **one Discord message per tab**:

| Tab | What it shows |
| --- | --- |
| **Players** | Players joined, bosses defeated, highest damage, and per player: mobs killed, bosses killed, deaths, total damage. |
| **Bosses** | One block per boss kill: killing blow, highest hit received, players it killed, and when. |
| **Mobs killed** | Top 5 mobs killed on the server, then per player. |
| **Killer mobs** | Top 5 mobs that killed players, then per player. |
| **Death causes** | The most common death causes, then per player. |
| **Highest hits** | Each player's biggest single hit: damage, weapon and enemy. |

- It is posted the first time the clock passes `Server - Report Day` / `Report Time` (server time zone), or when the server next runs if it was off.
- **The week's numbers reset only after Discord accepted the whole report**; a failed report is retried, without posting anything twice.
- Kills and damage are measured by the game that owns the creature, so that player needs the mod. Deaths are reported by the dying player's own game. All names are shown in English.
- Totals are saved in `BepInEx/cache/ValheimDiscordRelay.WeeklyReport.txt`, so a restart does not lose the week. Delete the file to start over.

**In-game weekly report window**

Press `Home` (default) to open a window with the same numbers as the Discord report, as they stand right now. It is read-only.

- Summary tiles, the same tabs as the Discord report (the Players tab is sortable), and a countdown to the next report in your own time zone.
- The numbers refresh every 30 seconds while the window is open, or when you click **Refresh**.
- Drag the bottom-right corner to resize it; the size is remembered.
- It needs the mod on the server. Admins can turn it off for everyone with `[Weekly Report] Server - Window Enabled`.

**Styling the window (CSS)**

Choose the look with `[Weekly Report] Client - Window Style`: **Classic** or **Modern**. The first time the window opens, its style sheet is written to `BepInEx/config/` (`ValheimDiscordRelay.report.uss` or `ValheimDiscordRelay.report.modern.uss`). Edit it and reopen the window to see the change; delete it to get the original back.

```css
:root { --vdr-gold: #7FD1FF; }        /* change a colour everywhere it is used */
.vdr-tile-value { font-size: 26px; }  /* bigger numbers in the tiles */
```

It is Unity's USS, a subset of CSS: classes, colours, variables, fonts and sizes work; `@import`, `url()` and animations do not. Anything not understood is skipped and listed in the log with its line number. The generated file lists every class.
