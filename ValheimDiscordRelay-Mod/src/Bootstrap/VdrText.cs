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
        { "vdr_updated", "Updated {0}" },
        { "vdr_bad_reply", "The server's answer could not be read. The mod on the server may be a different version." },
        { "vdr_clip_failed", "Clip could not be sent. See the Valheim Discord Relay log." },
        { "vdr_clip_nothing", "Clip could not be sent: nothing was recorded." },
        { "vdr_clip_sent", "Clip sent to Discord." },
        { "vdr_col_amount", "Amount" },
        { "vdr_col_bosses_killed", "Bosses killed" },
        { "vdr_col_by", "By who" },
        { "vdr_col_cause", "Cause name" },
        { "vdr_col_finishing", "Finishing hit/damage" },
        { "vdr_col_mob", "Name of mob" },
        { "vdr_col_mobs_killed", "Mobs Killed" },
        { "vdr_col_most_by", "Highest amount by who" },
        { "vdr_col_most_deaths", "Most deaths by whom" },
        { "vdr_col_total_damage", "Total Damage" },
        { "vdr_counted", "Mob kills and damage are counted for players running the mod." },
        { "vdr_key_close", "to close" },
        { "vdr_key_drag", "Drag" },
        { "vdr_key_move", "to move" },
        { "vdr_key_toggle", "to toggle" },
        { "vdr_loading", "Loading the weekly report..." },
        { "vdr_more", "...and {0} more not shown" },
        { "vdr_next_at", "Next report: {0} your time (in {1})" },
        { "vdr_next_now", "Next report: any moment now" },
        {
            "vdr_no_answer",
            "No answer from the server. Is Valheim Discord Relay (this version or newer) installed on the server?"
        },
        { "vdr_no_data", "No data yet." },
        { "vdr_none_bosses", "No bosses have been defeated this week." },
        { "vdr_none_by_mob", "No player has been killed by a mob this week." },
        { "vdr_none_by_mob_yet", "No player has been killed by a mob yet." },
        { "vdr_none_died", "No player has died this week." },
        { "vdr_none_died_yet", "No player has died yet." },
        { "vdr_none_hits", "No single-hit damage has been recorded this week." },
        { "vdr_none_mobs", "No mobs have been killed this week." },
        { "vdr_none_mobs_yet", "No mobs have been killed yet." },
        { "vdr_none_players", "No players have been active this week." },
        { "vdr_not_connected", "Not connected to a server." },
        { "vdr_old_numbers", "The server did not answer the last refresh. The numbers shown may be out of date." },
        { "vdr_opted_out", "You opted out of the report: your kills and deaths are not counted." },
        { "vdr_server", "Valheim Server" },
        { "vdr_shot_no_key", "no key" },
        { "vdr_shot_title", "Take a screenshot now" },
        { "vdr_title_causes", "Most common death causes on the server" },
        { "vdr_title_causes_by", "Most common death causes by player {0}" },
        { "vdr_title_killers", "Top 5 mobs that killed players on the server" },
        { "vdr_title_killers_of", "Top 5 mobs that killed {0}" },
        { "vdr_title_kills", "Top 5 most mobs killed on the server" },
        { "vdr_title_kills_by", "Top 5 most mobs killed by {0}" },
        { "vdr_unknown_enemy", "Unknown enemy" },
        { "vdr_unknown_weapon", "Unknown weapon" },
        { "vdr_you", "(you)" }
    };
}
