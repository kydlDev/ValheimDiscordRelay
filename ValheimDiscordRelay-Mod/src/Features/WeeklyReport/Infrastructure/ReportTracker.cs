using System;
using System.Collections.Generic;
using System.Globalization;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

/// <summary>
///     Measures what the weekly report needs, in the game that has the authority to see it:
///     - Damage dealt to creatures, and mob kills: Valheim only applies damage on the game that OWNS the creature, so
///     that game measures how much health each player's hits removed (after resistances) and who landed the killing
///     blow.
///     - Boss kills: the same measurement, reported as its own event (the final phase only, for multi-phase bosses).
///     - The local player's own deaths. Damage and mob kills are batched and sent to the server every few seconds; boss
///     kills and deaths are sent at once. When this game IS the server (dedicated server, or the host of a hosted
///     world) the numbers go straight to ReportStats. A player's highest hit is batched too, and only sent when it
///     beats the best one this game already sent for that player (see QueueHighestHit); the server tells every game
///     when a new statistics period starts so that memory is cleared. The best hit each player lands on each kind of
///     mob (never a boss) is batched the same way (see ReportMobHit): only a hit that beats the one this game already
///     sent for that player and kind of mob goes out, at most every five seconds. Names (mobs, killers, enemies,
///     weapons) are English: this game resolves them when it can, and the server finishes the job (see EnglishNames),
///     so a report never shows a prefab name such as "Greydwarf_Elite" or another player's language. What counts: hits
///     by a player on a creature that is not a player, not tamed, and (for the mob-kill number) not a boss. Creatures
///     killed by a tamed animal, by another creature or by the environment are not credited to anyone. Like boss
///     damage, it is only measured when the game that owns the creature runs this mod.
/// </summary>
internal static partial class ReportTracker
{
    private const float FlushIntervalSeconds = 5f;
    private const int MaxPendingPlayers = 32;
    private const int MaxRememberedBestHits = 64;

    // One entry per (player, kind of mob): a handful of players times the creatures of the game.
    private const int MaxPendingMobHits = 64;
    private const int MaxRememberedMobHits = 512;

    /// <summary>The weapon of a player with nothing in their hands (the game's own name for the fists).</summary>
    private const string UnarmedKey = "$item_unarmed";

    /// <summary>The cause of death recorded when another player landed the killing blow.</summary>
    private const string PlayerKillCause = "Killed by a player";

    private static HitState _current;
    private static readonly Dictionary<string, PendingActivity> Pending = new(StringComparer.Ordinal);

    // Highest hits. SentBestHit remembers, per player, the best hit this game has sent to the server in this session
    // and statistics period: a hit that does not beat it cannot change the server's record, so it is never sent. It is
    // cleared when the server says a new period started (OnPeriodReset) and when a new connection begins
    // (ResetBestHitMemory).
    private static readonly Dictionary<string, PendingHit> PendingHits = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, float> SentBestHit = new(StringComparer.OrdinalIgnoreCase);
    private static float _nextFlushTime;

    // The best hit each boss received, by BossCatalog.InstanceKey. Same idea as the highest hits above: SentBossBest is
    // what this game has already told the server, so a weaker hit is never sent. Unlike the players' highest hits it is
    // NOT cleared when a statistics period starts: the server keeps the fights of bosses that are still alive across
    // the period change (see ReportStats), so this game must not forget what it sent for them. It is cleared on a new
    // connection.
    private static readonly Dictionary<string, PendingBossHit> PendingBossHits = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, float> SentBossBest = new(StringComparer.Ordinal);

    // The best hit each player landed on each kind of mob (never a boss), by player + prefab (MobHitKey). Same idea as
    // the highest hits above: SentMobBest is what this game has already told the server, so a weaker hit is never sent.
    // Cleared when the server starts a new statistics period and when a new connection begins.
    private static readonly Dictionary<string, PendingMobHit> PendingMobHits = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, float> SentMobBest = new(StringComparer.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- hooks called by the Harmony patches

    /// <summary>
    ///     Called before Character.RPC_Damage: remembers the creature's health so the damage can be measured
    ///     afterwards. Does nothing unless a player is hitting a creature this game owns.
    /// </summary>
    internal static void BeginDamage(Character character, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.BeginDamage", 2d,
                $"ReportTracker.BeginDamage(character={character}, hit={hit})");
        }

        _current = null;

        if (character == null || character is Player || !Collecting())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.BeginDamage:86", 2d,
                    $"ReportTracker.BeginDamage: returns (line 86) - inputs (character={character}, hit={hit})");
            }

            return;
        }

        try
        {
            if (!character.IsOwner() || character.IsDead() || character.IsTamed())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.BeginDamage:91", 2d,
                        $"ReportTracker.BeginDamage: returns (line 91) - inputs (character={character}, hit={hit})");
                }

                return;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.93: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.BeginDamage:95", 2d,
                        $"ReportTracker.BeginDamage: returns (line 95) - inputs (character={character}, hit={hit})");
                }

                return;
            }
        }

        string attacker = BossIdentity.ResolvePlayerAttacker(hit);
        if (attacker == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.BeginDamage:100", 2d,
                    $"ReportTracker.BeginDamage: returns (line 100) - inputs (character={character}, hit={hit})");
            }

            return;
        }

        var state = new HitState
        {
            Target = character,
            Attacker = attacker,
            HealthBefore = character.GetHealth(),
            Frame = Time.frameCount,
            Weapon = ResolveHitWeapon(hit),
            Hit = hit
        };

        try
        {
            state.IsBoss = character.IsBoss();
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.114: caught {caught.GetType().FullName}: {caught.Message}");
            }

            state.IsBoss = false;
        }

        // Read everything about the creature now: killing it can destroy the object before the postfix runs.
        try
        {
            state.Prefab = BossCatalog.CleanPrefabName(character.gameObject.name);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.118: caught {caught.GetType().FullName}: {caught.Message}");
            }

            state.Prefab = BossCatalog.CleanPrefabName(character.name);
        }

        if (state.IsBoss)
        {
            long user;
            long id;
            string prefab;
            if (BossIdentity.TryGetIdentity(character, out state.Key, out user, out id, out prefab))
            {
                state.Prefab = prefab;
                state.InstanceKey = BossCatalog.InstanceKey(prefab, state.Key);
            }
            else
            {
                state.Key = null;
                state.InstanceKey = null;
            }
        }

        state.Enemy = ResolveEnemyName(character, state.Prefab);

        _current = state;
    }

    /// <summary>
    ///     The creature's name for the report. A known boss uses its catalogue name; anything else is the creature's
    ///     name key (Character.m_name), turned into English text when this game can, otherwise passed on for the server
    ///     to finish. Unlike GetHoverName it does not depend on the language of this game.
    /// </summary>
    private static string ResolveEnemyName(Character character, string prefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveEnemyName", 2d,
                $"ReportTracker.ResolveEnemyName(character={character}, prefab={prefab})");
        }

        try
        {
            BossInfo boss;
            if (BossCatalog.TryGet(prefab, out boss))
            {
                string resolveEnemyName = boss.DisplayName;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ResolveEnemyName:153", 2d,
                        $"ReportTracker.ResolveEnemyName: returns {resolveEnemyName} (line 153)");
                }

                return resolveEnemyName;
            }

            {
                string creatureFromGame = EnglishNames.CreatureFromGame(character.m_name, prefab);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ResolveEnemyName:155", 2d,
                        $"ReportTracker.ResolveEnemyName: returns {creatureFromGame} (line 155)");
                }

                return creatureFromGame;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.158: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                string resolveEnemyNameResult = EnglishNames.CreatureFromGame(null, prefab);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ResolveEnemyName:159", 2d,
                        $"ReportTracker.ResolveEnemyName: returns {resolveEnemyNameResult} (line 159)");
                }

                return resolveEnemyNameResult;
            }
        }
    }

    /// <summary>
    ///     Called after Character.RPC_Damage: credits the damage if the creature survived the hit.
    /// </summary>
    internal static void EndDamage(Character character)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.EndDamage", 2d, $"ReportTracker.EndDamage(character={character})");
        }

        HitState state = _current;
        _current = null;

        if (state == null || state.Finalized || !ReferenceEquals(state.Target, character))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.EndDamage:173", 2d,
                    $"ReportTracker.EndDamage: returns (line 173) - inputs (character={character})");
            }

            return;
        }

        state.Finalized = true;

        // A creature that died was already handled by OnNativeDeath; one that vanished some other way is not credited.
        if (state.Target == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.EndDamage:179", 2d,
                    $"ReportTracker.EndDamage: returns (line 179) - inputs (character={character})");
            }

            return;
        }

        Process(state, false);
    }

    /// <summary>
    ///     Called when a creature is about to die. For a creature killed by the hit being applied right now this
    ///     credits the damage and the kill (the object may be destroyed before RPC_Damage's postfix runs).
    /// </summary>
    internal static void OnNativeDeath(Character character)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.OnNativeDeath", 2d, $"ReportTracker.OnNativeDeath(character={character})");
        }

        if (character == null || character is Player)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.OnNativeDeath:192", 2d,
                    $"ReportTracker.OnNativeDeath: returns (line 192) - inputs (character={character})");
            }

            return;
        }

        HitState state = _current;
        if (state == null || state.Finalized || !ReferenceEquals(state.Target, character) ||
            state.Frame != Time.frameCount)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.OnNativeDeath:196", 2d,
                    $"ReportTracker.OnNativeDeath: returns (line 196) - inputs (character={character})");
            }

            return;
        }

        state.Finalized = true;
        Process(state, true);
    }

    /// <summary>
    ///     Called when the local player has died (once per death).
    /// </summary>
    /// <param name="death">What is known about the death (see <see cref="DeathReport" />).</param>
    internal static void OnLocalPlayerDeath(DeathReport death)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.OnLocalPlayerDeath", 2d, $"ReportTracker.OnLocalPlayerDeath(death={death})");
        }

        string playerName = death.PlayerName,
            killerPrefab = death.KillerPrefab,
            killerNameKey = death.KillerNameKey,
            deathText = death.DeathText;
        bool killedByPlayer = death.KilledByPlayer;
        string killerObjectKey = death.KillerObjectKey,
            finishingType = death.FinishingType,
            environmentCause = death.EnvironmentCause;
        float finishingDamage = death.FinishingDamage;

        try
        {
            if (!Collecting())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.OnLocalPlayerDeath:217", 2d,
                        $"ReportTracker.OnLocalPlayerDeath: returns (line 217) - inputs (death={death})");
                }

                return;
            }

            if (killedByPlayer)
            {
                killerPrefab = null;
                killerObjectKey = null;
            }

            string killerName = string.IsNullOrWhiteSpace(killerPrefab)
                ? string.Empty
                : EnglishNames.CreatureFromGame(killerNameKey, killerPrefab);
            string cause = killedByPlayer
                ? PlayerKillCause
                : ResolveDeathCause(killerName, deathText, environmentCause, playerName);

            RelayDiagnostics.Info("[Report] Death reported: player='" + playerName + "', cause='" + cause +
                                  "', killer prefab='" + (killerPrefab ?? string.Empty) +
                                  "', finishing hit=" +
                                  (finishingDamage > 0f
                                      ? Math.Round(finishingDamage).ToString(CultureInfo.InvariantCulture) + " " +
                                        (finishingType ?? string.Empty)
                                      : "unknown") + ".");

            if (IsServerProcess())
            {
                ReportStats.RecordDeath(playerName);
                ReportStats.RecordMobDeath(playerName, killerPrefab, killerName);
                ReportStats.RecordDeathCause(playerName, cause, killerPrefab);
                ReportStats.RecordDeathHit(playerName, cause, killerPrefab, finishingDamage, finishingType);

                if (!string.IsNullOrWhiteSpace(killerObjectKey))
                {
                    ReportStats.RecordBossPlayerKill(killerPrefab, killerObjectKey);
                }

                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.OnLocalPlayerDeath:241", 2d,
                            $"ReportTracker.OnLocalPlayerDeath: returns (line 241) - inputs (death={death})");
                    }

                    return;
                }
            }

            // The last field is the killer's object key for a boss death (empty otherwise); a server of an older build
            // ignores it.
            SendEvent(ReportProtocol.EventPlayerDeath, killerPrefab ?? string.Empty, cause,
                killerObjectKey ?? string.Empty);

            // The finishing hit of that death, as its own event (a server of an older build ignores it). The cause is
            // sent exactly as above, so the server files the hit under the same cause.
            if (finishingDamage > 0f)
            {
                SendDeathHit(cause, finishingType, finishingDamage, killerPrefab);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.254: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not report the player's death.", ex);
        }
    }

    /// <summary>
    ///     The cause of death for the report: the killer's name (already English, or a key for the server to finish),
    ///     or for a death without a killer the environmental cause the game's hit type gave ("Drowning", "Fall
    ///     damage"...). Only when neither is known is the death text searched for a keyword, as a last resort (with the
    ///     player's own name taken out of it first, so a player called "Firebeard" cannot turn a drowning into a fire
    ///     death).
    /// </summary>
    private static string ResolveDeathCause(string killerName, string deathText, string environmentCause,
        string playerName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveDeathCause", 2d,
                $"ReportTracker.ResolveDeathCause(killerName={killerName}, deathText={deathText}, " +
                $"environmentCause={environmentCause}, playerName={playerName})");
        }

        string mob = BossCatalog.StripTags(killerName ?? string.Empty).Trim();
        if (mob.Length > 0)
        {
            string resolveDeathCause = BossCatalog.CapitalizeFirst(mob);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:269", 2d,
                    $"ReportTracker.ResolveDeathCause: returns {resolveDeathCause} (line 269)");
            }

            return resolveDeathCause;
        }

        string environment = BossCatalog.StripTags(environmentCause ?? string.Empty).Trim();
        if (environment.Length > 0)
        {
            string resolveDeathCauseResult = BossCatalog.CapitalizeFirst(environment);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:273", 2d,
                    $"ReportTracker.ResolveDeathCause: returns {resolveDeathCauseResult} (line 273)");
            }

            return resolveDeathCauseResult;
        }

        string text = deathText ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(playerName))
        {
            text = text.Replace(playerName, " ");
        }

        text = text.ToLowerInvariant();

        if (text.Contains("drown"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:280", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Drowning\" (line 280) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Drowning";
        }

        if (text.Contains("tree"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:281", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Falling tree\" (line 281) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Falling tree";
        }

        if (text.Contains("fall") || text.Contains("fell"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:282", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Fall damage\" (line 282) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Fall damage";
        }

        if (text.Contains("poison"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:283", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Poison\" (line 283) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Poison";
        }

        if (text.Contains("burn") || text.Contains("fire"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:284", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Burning\" (line 284) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Burning";
        }

        if (text.Contains("smoke"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:285", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Smoke\" (line 285) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Smoke";
        }

        if (text.Contains("freez") || text.Contains("frost"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:286", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Freezing\" (line 286) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Freezing";
        }

        if (text.Contains("starv"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:287", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Starvation\" (line 287) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Starvation";
        }

        if (text.Contains("impact"))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:288", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Impact damage\" (line 288) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Impact damage";
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveDeathCause:289", 2d,
                    $"ReportTracker.ResolveDeathCause: returns \"Unknown / environment\" (line 289) - inputs " +
                    $"(killerName={killerName}, deathText={deathText}, environmentCause={environmentCause}, " +
                    $"playerName={playerName})");
            }

            return "Unknown / environment";
        }
    }
}
