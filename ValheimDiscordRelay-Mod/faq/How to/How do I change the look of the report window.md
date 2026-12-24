How do I change the look of the report window?

Choose **Classic** or **Modern** with `[Weekly Report] Client - Window Style`, and the size with `Client - Window Scale` or by dragging the bottom-right corner.

For your own colours and fonts, open the window once. It writes its style sheet to `BepInEx/config/ValheimDiscordRelay.report.uss` (Modern: `ValheimDiscordRelay.report.modern.uss`). Edit the file and open the window again. It is Unity's USS, a small part of CSS; what it does not understand is skipped and listed in the log. Delete the file to get the original back.
