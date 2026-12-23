// ReportTracker.cs - Measures what the weekly report needs, in the game that has the authority to see it:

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
            ModLog.Every("ReportTracker.BeginDamage", LogSeconds,
                $"ReportTracker.BeginDamage(character={character}, hit={hit})");
        }

        _current = null;

        if (character != null && character is not Player && Collecting() && IsOwnedLiveTarget(character))
        {
            string attacker = BossIdentity.ResolvePlayerAttacker(hit);
            if (attacker != null)
            {
                _current = NewHitState(character, hit, attacker);
            }
        }
    }

    /// <summary>A creature this game owns, alive and not tamed.</summary>
    private static bool IsOwnedLiveTarget(Character character)
    {
        bool wanted = false;

        try
        {
            wanted = character.IsOwner() && !character.IsDead() && !character.IsTamed();
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.116: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.IsOwnedLiveTarget", LogSeconds,
                $"ReportTracker.IsOwnedLiveTarget: returns {wanted} (line 105) - character={character}");
        }

        return wanted;
    }

    private static HitState NewHitState(Character character, HitData hit, string attacker)
    {
        var state = new HitState
        {
            Target = character,
            Attacker = attacker,
            HealthBefore = character.GetHealth(),
            Frame = Time.frameCount,
            Weapon = ResolveHitWeapon(hit),
            Hit = hit
        };

        state.IsBoss = IsBossCharacter(character);

        // Read everything about the creature now: killing it can destroy the object before the postfix runs.
        state.Prefab = PrefabOf(character);

        if (state.IsBoss)
        {
            ReadBossIdentity(state, character);
        }

        state.Enemy = ResolveEnemyName(character, state.Prefab);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.NewHitState", LogSeconds,
                $"ReportTracker.NewHitState: returns {state} (line 204) - attacker={attacker}, prefab={state.Prefab}");
        }

        return state;
    }

    private static bool IsBossCharacter(Character character)
    {
        bool isBoss = false;

        try
        {
            isBoss = character.IsBoss();
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.160: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.IsBossCharacter", LogSeconds,
                $"ReportTracker.IsBossCharacter: returns {isBoss} (line 158)");
        }

        return isBoss;
    }

    private static string PrefabOf(Character character)
    {
        string prefab;

        try
        {
            prefab = BossCatalog.CleanPrefabName(character.gameObject.name);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.175: caught {caught.GetType().FullName}: {caught.Message}");
            }

            prefab = BossCatalog.CleanPrefabName(character.name);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.PrefabOf", LogSeconds,
                $"ReportTracker.PrefabOf: returns {prefab} (line 173)");
        }

        return prefab;
    }

    private static void ReadBossIdentity(HitState state, Character character)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReadBossIdentity", LogSeconds,
                $"ReportTracker.ReadBossIdentity: key={state.Key}, instanceKey={state.InstanceKey}");
        }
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
            ModLog.Every("ReportTracker.ResolveEnemyName", LogSeconds,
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
                    ModLog.Every("ReportTracker.ResolveEnemyName:153", LogSeconds,
                        $"ReportTracker.ResolveEnemyName: returns {resolveEnemyName} (line 153)");
                }

                return resolveEnemyName;
            }

            {
                string creatureFromGame = EnglishNames.CreatureFromGame(character.m_name, prefab);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ResolveEnemyName:155", LogSeconds,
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
                    ModLog.Every("ReportTracker.ResolveEnemyName:159", LogSeconds,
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
            ModLog.Every("ReportTracker.EndDamage", LogSeconds, $"ReportTracker.EndDamage(character={character})");
        }

        HitState state = _current;
        _current = null;

        if (state == null || state.Finalized || !ReferenceEquals(state.Target, character))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.EndDamage:173", LogSeconds,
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
                ModLog.Every("ReportTracker.EndDamage:179", LogSeconds,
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
            ModLog.Every("ReportTracker.OnNativeDeath", LogSeconds, $"ReportTracker.OnNativeDeath(character=" +
                                                                    $"{character})");
        }

        if (character == null || character is Player)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.OnNativeDeath:192", LogSeconds,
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
                ModLog.Every("ReportTracker.OnNativeDeath:196", LogSeconds,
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
            ModLog.Every("ReportTracker.OnLocalPlayerDeath", LogSeconds,
                $"ReportTracker.OnLocalPlayerDeath(death={death})");
        }

        try
        {
            if (Collecting())
            {
                ReportLocalDeath(death);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.437: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not report the player's death.", ex);
        }
    }

    private static void ReportLocalDeath(DeathReport death)
    {
        // A death by a player has no mob or boss behind it.
        string killerPrefab = death.KilledByPlayer ? null : death.KillerPrefab;
        string killerObjectKey = death.KilledByPlayer ? null : death.KillerObjectKey;
        string killerName = string.IsNullOrWhiteSpace(killerPrefab)
            ? string.Empty
            : EnglishNames.CreatureFromGame(death.KillerNameKey, killerPrefab);
        string cause = death.KilledByPlayer
            ? PlayerKillCause
            : ResolveDeathCause(killerName, death.DeathText, death.EnvironmentCause, death.PlayerName);

        RelayDiagnostics.Info("[Report] Death reported: player='" + death.PlayerName + "', cause='" + cause +
                              "', killer prefab='" + (killerPrefab ?? string.Empty) + "', finishing hit=" +
                              DescribeFinishingHit(death.FinishingDamage, death.FinishingType) + ".");
        if (IsServerProcess())
        {
            RecordDeath(death, cause, killerPrefab, killerName, killerObjectKey);
        }
        else
        {
            SendDeath(death, cause, killerPrefab, killerObjectKey);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ReportLocalDeath", LogSeconds,
                $"ReportTracker.ReportLocalDeath: player={death.PlayerName}, cause={cause}, killer={killerPrefab}");
        }
    }

    private static void RecordDeath(DeathReport death, string cause, string killerPrefab, string killerName,
        string killerObjectKey)
    {
        ReportStats.RecordDeath(death.PlayerName);
        ReportStats.RecordMobDeath(death.PlayerName, killerPrefab, killerName);
        ReportStats.RecordDeathCause(death.PlayerName, cause, killerPrefab);
        ReportStats.RecordDeathHit(death.PlayerName, cause, killerPrefab, death.FinishingDamage, death.FinishingType);
        if (!string.IsNullOrWhiteSpace(killerObjectKey))
        {
            ReportStats.RecordBossPlayerKill(killerPrefab, killerObjectKey);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.RecordDeath", LogSeconds,
                $"ReportTracker.RecordDeath: player={death.PlayerName}, cause={cause}, boss key={killerObjectKey}");
        }
    }

    private static void SendDeath(DeathReport death, string cause, string killerPrefab, string killerObjectKey)
    {
        // The last field is the killer's object key for a boss death (empty otherwise); a server of an older build
        // ignores it.
        SendEvent(ReportProtocol.EventPlayerDeath, killerPrefab ?? string.Empty, cause,
            killerObjectKey ?? string.Empty);

        // The finishing hit of that death, as its own event (a server of an older build ignores it). The cause is sent
        // exactly as above, so the server files the hit under the same cause.
        if (death.FinishingDamage > 0f)
        {
            SendDeathHit(cause, death.FinishingType, death.FinishingDamage, killerPrefab);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.SendDeath", LogSeconds,
                $"ReportTracker.SendDeath: cause={cause}, killer={killerPrefab}, hit={death.FinishingDamage}");
        }
    }

    private static string DescribeFinishingHit(float damage, string type)
    {
        string described = damage > 0f
            ? Math.Round(damage).ToString(CultureInfo.InvariantCulture) + " " + (type ?? string.Empty)
            : "unknown";

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.DescribeFinishingHit", LogSeconds,
                $"ReportTracker.DescribeFinishingHit: returns {described} (line 397)");
        }

        return described;
    }
}
