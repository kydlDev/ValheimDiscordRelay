The mod seems to do nothing, what do I check?

First that Enable Mod is true in the config. Then that KydlCore 1.2.0 is installed next to the mod (a mod manager does this for you), and that the version of the mod on the server matches the clients when Server - Require Same Version is on. If that is all fine, look at BepInEx/LogOutput.log for ValheimDiscordRelay lines marked Warning or Error.
