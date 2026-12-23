// VdrText.cs - The player-facing English text of ValheimDiscordRelay (hub page, report window, messages)

using System.Collections.Generic;

namespace ValheimDiscordRelay;

/// <summary>
///     The player-facing English text of ValheimDiscordRelay (hub page, in-game weekly report window, messages). Keys
///     start with vdr_; registered with KydlCore.Common.Loc in Plugin.Awake. KydlCore 1.3.0 writes them to
///     config/ValheimDiscordRelay/translation/English.json, where players add other languages.
/// </summary>
internal static class VdrText
{
    internal static readonly Dictionary<string, string> En = new()
    {
        { "vdr_btn_close", "Close" },
        { "vdr_btn_refresh", "Refresh" },
        { "vdr_cap_bosses", "Bosses defeated" },
        { "vdr_cap_deaths", "Deaths" },
        { "vdr_cap_joined", "Players joined" },
        { "vdr_cap_kills", "Mob kills" },
        { "vdr_col_boss", "Boss" },
        { "vdr_col_damage", "Damage" },
        { "vdr_col_enemy", "Enemy" },
        { "vdr_col_hit_received", "Highest hit received" },
        { "vdr_col_killing_blow", "Killing blow" },
        { "vdr_col_kills", "Kills" },
        { "vdr_col_player", "Player" },
        { "vdr_col_weapon", "Weapon" },
        { "vdr_col_when", "When" },
        { "vdr_legend_bosses", "Kills = players this boss killed    Gold = you" },
        {
            "vdr_legend_causes",
            "Finishing hit/damage = the hit that killed the player (the biggest one per cause)    Gold = you"
        },
        { "vdr_legend_killers", "Most deaths by whom = who died to that mob most (bosses included)    Gold = you" },
        { "vdr_legend_mobs", "Highest hit = biggest single hit on that kind of mob    Gold = you" },
        { "vdr_legend_players", "Green = online    Gold = you" },
        { "vdr_mod_title", "Valheim Discord Relay" },
        { "vdr_refreshing", "Refreshing..." },
        { "vdr_report_admin_off", "The server admin has turned off the in-game weekly report." },
        { "vdr_report_failed", "The weekly report window could not be created. See the BepInEx log." },
        { "vdr_report_ingame_off", "The in-game weekly report is turned off on this server." },
        { "vdr_report_off", "The weekly report is turned off on this server." },
        { "vdr_shot_hud", "Screenshot with HUD ({0})" },
        { "vdr_shot_nohud", "Screenshot without HUD ({0})" },
        { "vdr_shot_nohud_noplayer", "Screenshot without HUD and without your character ({0})" },
        {
            "vdr_shot_none",
            "No screenshot kind is available: screenshots are switched off (the server's [Screenshots] Enable, or " +
            "your own [Screenshots] Client - Enabled and the three Client - ... Enabled switches), or no webhook is " +
            "set."
        },
        {
            "vdr_shot_note",
            "Each button closes this window and sends the screenshot to Discord, the same as pressing its key. A " +
            "kind you switched off, or that has no webhook, has no button."
        },
        { "vdr_tab_bosses", "Bosses" },
        { "vdr_tab_bosses_n", "Bosses ({0})" },
        { "vdr_tab_death_causes", "Death causes" },
        { "vdr_tab_highest_hits", "Highest hits" },
        { "vdr_tab_killer_mobs", "Killer mobs" },
        { "vdr_tab_mobs_killed", "Mobs killed" },
        { "vdr_tab_players", "Players" },
        { "vdr_tab_players_n", "Players ({0})" },
        { "vdr_title", "WEEKLY REPORT" },
        { "vdr_top_damage", "Top damage" },
        { "vdr_top_damage_name", "Top damage: {0}" },
        { "vdr_updated", "Updated {0}" }
    };
}
