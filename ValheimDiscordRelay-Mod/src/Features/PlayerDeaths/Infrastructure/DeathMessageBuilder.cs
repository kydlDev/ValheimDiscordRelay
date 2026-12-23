// DeathMessageBuilder.cs - The two renderings of one death message: plain/rich text for in-game chat, and Discord ...

using System;
using System.Reflection;
using HarmonyLib;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

/// <summary>
///     The two renderings of one death message: plain/rich text for in-game chat, and Discord markdown.
/// </summary>
internal sealed class DeathMessage
{
    private const double LogSeconds = 2d;

    /// <summary>
    ///     The English name of an environmental cause of death ("Drowning", "Fall damage", "Falling tree"...), taken
    ///     from the type of the killing hit, never from the wording of the message. Null when a creature or player is
    ///     blamed (the Killer names the cause then) or when the cause is not known. Used by the weekly report's Death
    ///     causes tab.
    /// </summary>
    internal string CauseName;

    /// <summary>Text for the Discord webhook (markdown, emoji stars and ANSI blocks allowed).</summary>
    internal string Discord;

    /// <summary>
    ///     The total damage of the hit that killed the player (the finishing hit), or 0 when it is unknown. Set by
    ///     <see cref="DeathMessageBuilder.AttachFinishingHit" />; used by the weekly report's Death causes tab.
    /// </summary>
    internal float FinishingDamage;

    /// <summary>
    ///     The damage type that made up most of the finishing hit ("Slash", "Fire"...); null/empty for plain damage or
    ///     unknown.
    /// </summary>
    internal string FinishingType;

    /// <summary>Text for the in-game shout (Unity rich text allowed, no emoji/markdown).</summary>
    internal string Game;

    /// <summary>
    ///     The creature or player blamed for the death (the same one the message names), or null for environmental and
    ///     unknown deaths. Used by the death camera to turn towards the killer.
    /// </summary>
    internal AttackerInfo Killer;

    internal DeathMessage(string game, string discord)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessage.DeathMessage", LogSeconds,
                $"DeathMessage.DeathMessage(game={game}, discord={discord})");
        }

        Game = game;
        Discord = discord;
    }

    internal static DeathMessage Same(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessage.Same", LogSeconds, $"DeathMessage.Same(text={text})");
        }

        {
            var sameResult = new DeathMessage(text, text);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessage.Same:52", LogSeconds, $"DeathMessage.Same: returns {sameResult} (line 52)");
            }

            return sameResult;
        }
    }
}

/// <summary>
///     Builds the human-readable death-cause sentence for the in-game shout and Discord message.
/// </summary>
internal static partial class DeathMessageBuilder
{
    private const string Esc = "\u001b";

    /// <summary>Discord ANSI code used for coloured (tagged) enemy names: dim red.</summary>
    internal const string AnsiColorStart = Esc + "[2;31m";

    internal const string AnsiReset = Esc + "[0m";

    /// <summary>
    ///     How long after the last attributed hit a damage-over-time death (burning, poison) is still blamed on that
    ///     attacker. Only used when the killing tick itself carries no attacker.
    /// </summary>
    private const float DamageOverTimeAttributionSeconds = 5f;

    /// <summary>
    ///     Used when the killing hit names an attacker whose Character is already gone and nothing better is known
    ///     (attacker id matches the snapshot).
    /// </summary>
    private const float SnapshotMaxAgeSeconds = 60f;

    /// <summary>
    ///     Used when no hit information exists at all.
    /// </summary>
    private const float NoHitSnapshotMaxAgeSeconds = 10f;

    private static FieldInfo _lastHitField;
    private static bool _lastHitFieldSearched;

    /// <summary>Expected outcome: a one-line description of the attacker for the log ("none" when unknown).</summary>
    private static string DescribeAttacker(AttackerInfo attacker)
    {
        string text = "none";
        if (attacker != null)
        {
            string animal = attacker.IsAnimal ? " animal" : string.Empty;
            string boss = attacker.IsBoss ? " boss" : string.Empty;
            text = "'" + attacker.Name + "' L" + attacker.Level + " prefab=" + (attacker.PrefabName ?? "?") + animal +
                   boss;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"DeathMessageBuilder.DescribeAttacker: returns {text}");
        }

        return text;
    }

    /// <summary>
    ///     Resolves the most likely death-cause message for the local player.
    /// </summary>
    /// <param name="fallbackHit">
    ///     The mod's own last-recorded hit, used only if Valheim's own record is unavailable.
    /// </param>
    /// <param name="playerName">The local player's display name.</param>
    /// <param name="recentAttacker">Snapshot of the last creature that hit the player, captured at hit time.</param>
    /// <returns>The death message in in-game and Discord form.</returns>
    internal static DeathMessage GetDeathMessage(HitData fallbackHit, string playerName, AttackerInfo recentAttacker)
    {
        string player = string.IsNullOrWhiteSpace(playerName) ? "Valheim Player" : playerName.Replace("`", "'");
        DeathMessage message = null;
        bool decided = false;

        try
        {
            message = ResolveDeathMessage(fallbackHit, player, recentAttacker, out decided);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathMessageBuilder.150: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not resolve death cause: " + ex.Message);
        }

        DeathMessage result = decided ? message : DeathMessage.Same(player + " got killed by Unknown.");

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.GetDeathMessage", LogSeconds,
                $"DeathMessageBuilder.GetDeathMessage: returns {result} (line 155) - inputs " +
                $"(fallbackHit={fallbackHit}, playerName={playerName}, recentAttacker={recentAttacker})");
        }

        return result;
    }

    /// <summary>
    ///     The message for the cause that can be told: the blamed attacker, an environmental cause, or the game's own
    ///     death message. <paramref name="decided" /> is false when none of them can be told.
    /// </summary>
    private static DeathMessage ResolveDeathMessage(
        HitData fallbackHit, string player, AttackerInfo recentAttacker, out bool decided)
    {
        Player playerObject = Player.m_localPlayer;
        HitData hit = GetNativeLastHit(playerObject) ?? fallbackHit;

        string source;
        AttackerInfo attacker = ResolveAttacker(hit, recentAttacker, playerObject, out source);

        RelayDiagnostics.Debug(
            "[Death] hitType=" + (hit == null ? "none" : hit.m_hitType.ToString()) +
            ", haveAttacker=" + (hit != null && hit.HaveAttacker()) +
            ", attacker=" + DescribeAttacker(attacker) +
            ", source=" + source + ".");

        DeathMessage message;
        if (attacker != null)
        {
            message = MessageForAttacker(player, attacker);
            decided = true;
        }
        else
        {
            message = EnvironmentalMessage(hit, player) ?? NativeDeathMessage(playerObject, player);
            decided = message != null;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.ResolveDeathMessage", LogSeconds,
                $"DeathMessageBuilder.ResolveDeathMessage: returns {message} (line 133) - decided={decided}, " +
                $"source={source}");
        }

        return message;
    }

    private static DeathMessage MessageForAttacker(string player, AttackerInfo attacker)
    {
        DeathMessage built = attacker.IsBoss
            ? BuildBossMessage(player, attacker)
            : BuildCreatureMessage(player, attacker);

        if (built != null)
        {
            built.Killer = attacker;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.MessageForAttacker", LogSeconds,
                $"DeathMessageBuilder.MessageForAttacker: returns {built} (line 125) - attacker={attacker}");
        }

        return built;
    }

    private static DeathMessage EnvironmentalMessage(HitData hit, string player)
    {
        DeathMessage message = null;
        string environmental = DeathCauseNames.ResolveEnvironmentalDeath(hit, player);

        if (!string.IsNullOrWhiteSpace(environmental))
        {
            message = DeathMessage.Same(environmental);
            message.CauseName = DeathCauseNames.EnvironmentalCauseName(hit.m_hitType);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.EnvironmentalMessage", LogSeconds,
                $"DeathMessageBuilder.EnvironmentalMessage: returns {message} (line 133) - " +
                $"environmental={environmental}");
        }

        return message;
    }

    /// <summary>The death message the game itself recorded on the player, or null when there is none.</summary>
    private static DeathMessage NativeDeathMessage(Player playerObject, string player)
    {
        DeathMessage result = null;
        FieldInfo deathMessageField = playerObject == null ? null : AccessTools.Field(typeof(Player), "m_deathMessage");
        string message = deathMessageField == null ? null : deathMessageField.GetValue(playerObject) as string;

        if (!string.IsNullOrWhiteSpace(message))
        {
            result = DeathMessage.Same(player + " " + DeathCauseNames.SanitizePlainText(message));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.NativeDeathMessage", LogSeconds,
                $"DeathMessageBuilder.NativeDeathMessage: returns {result} (line 146) - message={message}");
        }

        return result;
    }

    /// <summary>
    ///     Picks the attacker to blame, trying (in order): the live attacker on the killing hit, the hit-time snapshot
    ///     when that attacker has since despawned, and - for damage-over-time deaths whose killing tick carries no
    ///     attacker - the most recent creature that hit the player.
    /// </summary>
    internal static AttackerInfo ResolveAttacker(
        HitData hit, AttackerInfo snapshot, Player playerObject, out string source)
    {
        float now = Time.unscaledTime;
        AttackerInfo found;

        if (hit == null)
        {
            found = FreshSnapshot(snapshot, now, NoHitSnapshotMaxAgeSeconds);
            source = found != null ? "snapshot (no hit data)" : "none";
        }
        else if (hit.HaveAttacker())
        {
            found = ResolveNamedAttacker(hit, snapshot, playerObject, now, out source);
        }
        else
        {
            // Killing hit has no attacker. Damage-over-time ticks (burning, poison) commonly look like this even when
            // the fire/poison was applied by a creature.
            found = IsDamageOverTime(hit.m_hitType)
                ? FreshSnapshot(snapshot, now, DamageOverTimeAttributionSeconds)
                : null;
            source = found != null ? "snapshot (damage over time)" : "no attacker on hit";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.ResolveAttacker", LogSeconds,
                $"DeathMessageBuilder.ResolveAttacker: returns {found} (line 250) - source={source}");
        }

        return found;
    }

    /// <summary>The snapshot when there is one and it is not older than <paramref name="maxAge" />.</summary>
    private static AttackerInfo FreshSnapshot(AttackerInfo snapshot, float now, float maxAge)
    {
        AttackerInfo fresh = snapshot != null && now - snapshot.CapturedAt <= maxAge ? snapshot : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.FreshSnapshot", LogSeconds,
                $"DeathMessageBuilder.FreshSnapshot: returns {fresh} (line 215) - now={now}, maxAge={maxAge}");
        }

        return fresh;
    }

    private static AttackerInfo ResolveNamedAttacker(
        HitData hit, AttackerInfo snapshot, Player playerObject, float now, out string source)
    {
        AttackerInfo found = LiveAttacker(hit, playerObject);

        if (found != null)
        {
            source = "live";
        }
        else
        {
            // The attacker is known by id, but its Character is gone (killed, despawned, out of range).
            bool sameAttacker = snapshot != null && snapshot.AttackerId == hit.m_attacker;
            found = sameAttacker ? FreshSnapshot(snapshot, now, SnapshotMaxAgeSeconds) : null;
            source = found != null ? "snapshot (attacker gone)" : "attacker id set but unresolved";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.ResolveNamedAttacker", LogSeconds,
                $"DeathMessageBuilder.ResolveNamedAttacker: returns {found} (line 205) - source={source}");
        }

        return found;
    }

    private static AttackerInfo LiveAttacker(HitData hit, Player playerObject)
    {
        AttackerInfo info = null;
        Character live = TryGetLiveAttacker(hit);

        if (live != null && !ReferenceEquals(live, playerObject))
        {
            info = AttackerInfo.FromCharacter(live, hit.m_attacker);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.LiveAttacker", LogSeconds,
                $"DeathMessageBuilder.LiveAttacker: returns {info} (line 190) - live={live}");
        }

        return info;
    }

    private static Character TryGetLiveAttacker(HitData hit)
    {
        Character live = null;

        try
        {
            if (ZNetScene.instance != null)
            {
                live = hit.GetAttacker();
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathMessageBuilder.178: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not resolve live attacker: " + ex.Message);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.TryGetLiveAttacker", LogSeconds,
                $"DeathMessageBuilder.TryGetLiveAttacker: returns {live} (line 180)");
        }

        return live;
    }

    /// <summary>
    ///     Records on <paramref name="message" /> how hard the hit that killed the local player was and what kind of
    ///     damage it was. Uses the game's own last hit (final once the player is dead), or the mod's own record when
    ///     the game's is unavailable. Does nothing when there is no hit to read.
    /// </summary>
    internal static void AttachFinishingHit(DeathMessage message, HitData fallbackHit)
    {
        if (message != null)
        {
            try
            {
                ApplyFinishingHit(message, fallbackHit);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"DeathMessageBuilder.257: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Debug("Could not read the finishing hit: " + ex.Message);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.AttachFinishingHit", LogSeconds,
                $"DeathMessageBuilder.AttachFinishingHit: message={message}, fallbackHit={fallbackHit}");
        }
    }

    private static void ApplyFinishingHit(DeathMessage message, HitData fallbackHit)
    {
        HitData hit = GetNativeLastHit(Player.m_localPlayer) ?? fallbackHit;
        float total = hit == null ? 0f : hit.GetTotalDamage();
        bool usable = !float.IsNaN(total) && !float.IsInfinity(total) && total > 0f;

        if (usable)
        {
            message.FinishingDamage = total;
            message.FinishingType = DominantDamageType(hit);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.ApplyFinishingHit", LogSeconds,
                $"DeathMessageBuilder.ApplyFinishingHit: usable={usable}, total={total}");
        }
    }

    /// <summary>
    ///     The damage type that makes up most of the hit, in English. Empty when plain (generic) damage dominates,
    ///     which is what falling, drowning and similar environmental hits do: their cause already says what hurt.
    /// </summary>
    internal static string DominantDamageType(HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.DominantDamageType", LogSeconds,
                $"DeathMessageBuilder.DominantDamageType(hit={hit})");
        }

        HitData.DamageTypes d = hit.m_damage;

        float best = 0f;
        string type = string.Empty;
        PickLarger(ref best, ref type, d.m_blunt, "Blunt");
        PickLarger(ref best, ref type, d.m_slash, "Slash");
        PickLarger(ref best, ref type, d.m_pierce, "Pierce");
        PickLarger(ref best, ref type, d.m_chop, "Chop");
        PickLarger(ref best, ref type, d.m_pickaxe, "Pickaxe");
        PickLarger(ref best, ref type, d.m_fire, "Fire");
        PickLarger(ref best, ref type, d.m_frost, "Frost");
        PickLarger(ref best, ref type, d.m_lightning, "Lightning");
        PickLarger(ref best, ref type, d.m_poison, "Poison");
        PickLarger(ref best, ref type, d.m_spirit, "Spirit");

        {
            string dominantDamageType = d.m_damage > best ? string.Empty : type;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.DominantDamageType:283", LogSeconds,
                    $"DeathMessageBuilder.DominantDamageType: returns {dominantDamageType} (line 283)");
            }

            return dominantDamageType;
        }
    }

    internal static void PickLarger(ref float best, ref string type, float amount, string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.PickLarger", LogSeconds,
                $"DeathMessageBuilder.PickLarger(best={best}, type={type}, amount={amount}, name={name})");
        }

        if (amount > best)
        {
            best = amount;
            type = name;
        }
    }

    internal static bool IsDamageOverTime(HitData.HitType type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"DeathMessageBuilder.IsDamageOverTime(type={type})");
        }

        {
            bool isDamageOverTime = type == HitData.HitType.Burning || type == HitData.HitType.Poisoned;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"DeathMessageBuilder.IsDamageOverTime: returns {isDamageOverTime} (line 299)");
            }

            return isDamageOverTime;
        }
    }

    /// <summary>
    ///     Death message for a killer that is not a boss: animals (by star count) and every other enemy each have their
    ///     own quote list in <see cref="DeathQuotes" />.
    /// </summary>
    internal static DeathMessage BuildCreatureMessage(string player, AttackerInfo attacker)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.BuildCreatureMessage", LogSeconds,
                $"DeathMessageBuilder.BuildCreatureMessage(player={player}, attacker={attacker})");
        }

        {
            DeathMessage pickCreature = DeathQuotes.PickCreature(player, attacker);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.BuildCreatureMessage:309", LogSeconds,
                    $"DeathMessageBuilder.BuildCreatureMessage: returns {pickCreature} (line 309)");
            }

            return pickCreature;
        }
    }

    /// <summary>
    ///     Boss message. Also used for creatures whose display name carries a colour tag, which Valheim uses for its
    ///     special/boss-like enemies. The quotes are in <see cref="BossKillerQuotes" />.
    /// </summary>
    internal static DeathMessage BuildBossMessage(string player, AttackerInfo boss)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.BuildBossMessage", LogSeconds,
                $"DeathMessageBuilder.BuildBossMessage(player={player}, boss={boss})");
        }

        {
            DeathMessage pickBoss = DeathQuotes.PickBoss(player, boss);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.BuildBossMessage:319", LogSeconds,
                    $"DeathMessageBuilder.BuildBossMessage: returns {pickBoss} (line 319)");
            }

            return pickBoss;
        }
    }
}
