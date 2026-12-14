using System;
using System.Reflection;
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
            ModLog.Every("DeathMessage.DeathMessage", 2d, $"DeathMessage.DeathMessage(game={game}, discord={discord})");
        }

        Game = game;
        Discord = discord;
    }

    internal static DeathMessage Same(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessage.Same", 2d, $"DeathMessage.Same(text={text})");
        }

        {
            var sameResult = new DeathMessage(text, text);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessage.Same:52", 2d, $"DeathMessage.Same: returns {sameResult} (line 52)");
            }

            return sameResult;
        }
    }
}

/// <summary>
///     Builds the human-readable death-cause sentence for the in-game shout and Discord message.
/// </summary>
internal static class DeathMessageBuilder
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
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.GetDeathMessage", 2d,
                $"DeathMessageBuilder.GetDeathMessage(fallbackHit={fallbackHit}, playerName={playerName}, " +
                $"recentAttacker={recentAttacker})");
        }

        string player = string.IsNullOrWhiteSpace(playerName) ? "Valheim Player" : playerName.Replace("`", "'");

        try
        {
            Player playerObject = Player.m_localPlayer;
            HitData hit = GetNativeLastHit(playerObject) ?? fallbackHit;

            string source;
            AttackerInfo attacker = ResolveAttacker(hit, recentAttacker, playerObject, out source);

            RelayDiagnostics.Debug(
                "[Death] hitType=" + (hit == null ? "none" : hit.m_hitType.ToString()) +
                ", haveAttacker=" + (hit != null && hit.HaveAttacker()) +
                ", attacker=" + (attacker == null
                    ? "none"
                    : "'" + attacker.Name + "' L" + attacker.Level +
                      " prefab=" + (attacker.PrefabName ?? "?") +
                      (attacker.IsAnimal ? " animal" : string.Empty) +
                      (attacker.IsBoss ? " boss" : string.Empty)) +
                ", source=" + source + ".");

            if (attacker != null)
            {
                DeathMessage built = attacker.IsBoss
                    ? BuildBossMessage(player, attacker)
                    : BuildCreatureMessage(player, attacker);

                if (built != null)
                {
                    built.Killer = attacker;
                }

                {
                    DeathMessage getDeathMessage = built;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathMessageBuilder.GetDeathMessage:125", 2d,
                            $"DeathMessageBuilder.GetDeathMessage: returns {getDeathMessage} (line 125)");
                    }

                    return getDeathMessage;
                }
            }

            string environmental = DeathCauseNames.ResolveEnvironmentalDeath(hit, player);
            if (!string.IsNullOrWhiteSpace(environmental))
            {
                var environmentalMessage = DeathMessage.Same(environmental);
                environmentalMessage.CauseName = DeathCauseNames.EnvironmentalCauseName(hit.m_hitType);
                {
                    DeathMessage getDeathMessageResult = environmentalMessage;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathMessageBuilder.GetDeathMessage:133", 2d,
                            $"DeathMessageBuilder.GetDeathMessage: returns {getDeathMessageResult} (line 133)");
                    }

                    return getDeathMessageResult;
                }
            }

            if (playerObject != null)
            {
                FieldInfo deathMessageField = typeof(Player).GetField(
                    "m_deathMessage",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

                if (deathMessageField != null)
                {
                    string message = deathMessageField.GetValue(playerObject) as string;
                    if (!string.IsNullOrWhiteSpace(message))
                    {
                        var sameResult = DeathMessage.Same(player + " " + DeathCauseNames.SanitizePlainText(message));
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("DeathMessageBuilder.GetDeathMessage:146", 2d,
                                $"DeathMessageBuilder.GetDeathMessage: returns {sameResult} (line 146)");
                        }

                        return sameResult;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathMessageBuilder.150: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not resolve death cause: " + ex.Message);
        }

        {
            var getDeathMessageValue = DeathMessage.Same(player + " got killed by Unknown.");
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.GetDeathMessage:155", 2d,
                    $"DeathMessageBuilder.GetDeathMessage: returns {getDeathMessageValue} (line 155)");
            }

            return getDeathMessageValue;
        }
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
        bool snapshotUsable = snapshot != null;

        if (hit != null && hit.HaveAttacker())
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

            if (live != null && !ReferenceEquals(live, playerObject))
            {
                var info = AttackerInfo.FromCharacter(live, hit.m_attacker);
                if (info != null)
                {
                    source = "live";
                    return info;
                }
            }

            // The attacker is known by id, but its Character is gone (killed, despawned, out of range).
            if (snapshotUsable &&
                snapshot.AttackerId == hit.m_attacker &&
                now - snapshot.CapturedAt <= SnapshotMaxAgeSeconds)
            {
                source = "snapshot (attacker gone)";
                return snapshot;
            }

            source = "attacker id set but unresolved";
            return null;
        }

        if (hit == null)
        {
            if (snapshotUsable && now - snapshot.CapturedAt <= NoHitSnapshotMaxAgeSeconds)
            {
                source = "snapshot (no hit data)";
                return snapshot;
            }

            source = "none";
            return null;
        }

        // Killing hit has no attacker. Damage-over-time ticks (burning, poison) commonly look like this even when the
        // fire/poison was applied by a creature.
        if (IsDamageOverTime(hit.m_hitType) &&
            snapshotUsable &&
            now - snapshot.CapturedAt <= DamageOverTimeAttributionSeconds)
        {
            source = "snapshot (damage over time)";
            return snapshot;
        }

        source = "no attacker on hit";
        return null;
    }

    /// <summary>
    ///     Records on <paramref name="message" /> how hard the hit that killed the local player was and what kind of
    ///     damage it was. Uses the game's own last hit (final once the player is dead), or the mod's own record when
    ///     the game's is unavailable. Does nothing when there is no hit to read.
    /// </summary>
    internal static void AttachFinishingHit(DeathMessage message, HitData fallbackHit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.AttachFinishingHit", 2d,
                $"DeathMessageBuilder.AttachFinishingHit(message={message}, fallbackHit={fallbackHit})");
        }

        if (message == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.AttachFinishingHit:240", 2d,
                    $"DeathMessageBuilder.AttachFinishingHit: returns (line 240) - inputs (message={message}, " +
                    $"fallbackHit={fallbackHit})");
            }

            return;
        }

        try
        {
            HitData hit = GetNativeLastHit(Player.m_localPlayer) ?? fallbackHit;
            if (hit == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathMessageBuilder.AttachFinishingHit:246", 2d,
                        $"DeathMessageBuilder.AttachFinishingHit: returns (line 246) - inputs (message={message}, " +
                        $"fallbackHit={fallbackHit})");
                }

                return;
            }

            float total = hit.GetTotalDamage();
            if (float.IsNaN(total) || float.IsInfinity(total) || total <= 0f)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathMessageBuilder.AttachFinishingHit:250", 2d,
                        $"DeathMessageBuilder.AttachFinishingHit: returns (line 250) - inputs (message={message}, " +
                        $"fallbackHit={fallbackHit})");
                }

                return;
            }

            message.FinishingDamage = total;
            message.FinishingType = DominantDamageType(hit);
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

    /// <summary>
    ///     The damage type that makes up most of the hit, in English. Empty when plain (generic) damage dominates,
    ///     which is what falling, drowning and similar environmental hits do: their cause already says what hurt.
    /// </summary>
    internal static string DominantDamageType(HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.DominantDamageType", 2d,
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
                ModLog.Every("DeathMessageBuilder.DominantDamageType:283", 2d,
                    $"DeathMessageBuilder.DominantDamageType: returns {dominantDamageType} (line 283)");
            }

            return dominantDamageType;
        }
    }

    internal static void PickLarger(ref float best, ref string type, float amount, string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.PickLarger", 2d,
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
            ModLog.Every("DeathMessageBuilder.BuildCreatureMessage", 2d,
                $"DeathMessageBuilder.BuildCreatureMessage(player={player}, attacker={attacker})");
        }

        {
            DeathMessage pickCreature = DeathQuotes.PickCreature(player, attacker);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.BuildCreatureMessage:309", 2d,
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
            ModLog.Every("DeathMessageBuilder.BuildBossMessage", 2d,
                $"DeathMessageBuilder.BuildBossMessage(player={player}, boss={boss})");
        }

        {
            DeathMessage pickBoss = DeathQuotes.PickBoss(player, boss);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.BuildBossMessage:319", 2d,
                    $"DeathMessageBuilder.BuildBossMessage: returns {pickBoss} (line 319)");
            }

            return pickBoss;
        }
    }

    /// <summary>
    ///     Wraps a death message in a Discord code block. Uses the ansi language when the text carries ANSI colour
    ///     codes (otherwise Discord would show the raw escape characters), plain otherwise.
    /// </summary>
    /// <param name="text">The unwrapped Discord death message.</param>
    /// <returns>The message inside a code block.</returns>
    internal static string WrapForDiscord(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.WrapForDiscord", 2d, $"DeathMessageBuilder.WrapForDiscord(text={text})");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            string wrapForDiscord = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.WrapForDiscord:332", 2d,
                    $"DeathMessageBuilder.WrapForDiscord: returns {wrapForDiscord} (line 332)");
            }

            return wrapForDiscord;
        }

        string body = text.Replace("```", "'''").Trim();
        bool hasAnsi = body.IndexOf(Esc, StringComparison.Ordinal) >= 0;
        {
            string wrapForDiscordResult = (hasAnsi ? "```ansi\n" : "```\n") + body + "\n```";
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.WrapForDiscord:336", 2d,
                    $"DeathMessageBuilder.WrapForDiscord: returns {wrapForDiscordResult} (line 336)");
            }

            return wrapForDiscordResult;
        }
    }

    /// <summary>
    ///     Finds Character.m_lastHit, which lives on the Character base class, so the whole type hierarchy is searched
    ///     (Type.GetField on Player alone misses private base fields).
    /// </summary>
    internal static FieldInfo FindLastHitField()
    {
        if (_lastHitFieldSearched)
        {
            FieldInfo findLastHitField = _lastHitField;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.FindLastHitField:347", 2d,
                    $"DeathMessageBuilder.FindLastHitField: returns {findLastHitField} (line 347)");
            }

            return findLastHitField;
        }

        _lastHitFieldSearched = true;

        BindingFlags flags =
            BindingFlags.Instance |
            BindingFlags.NonPublic |
            BindingFlags.Public |
            BindingFlags.DeclaredOnly;

        for (Type type = typeof(Player); type != null; type = type.BaseType)
        {
            FieldInfo field = type.GetField("m_lastHit", flags);
            if (field != null)
            {
                _lastHitField = field;
                break;
            }
        }

        if (_lastHitField == null)
        {
            RelayDiagnostics.Warning(
                "Could not locate Character.m_lastHit; death cause falls back to the mod's own hit tracking.");
        }

        {
            FieldInfo findLastHitFieldResult = _lastHitField;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.FindLastHitField:370", 2d,
                    $"DeathMessageBuilder.FindLastHitField: returns {findLastHitFieldResult} (line 370)");
            }

            return findLastHitFieldResult;
        }
    }

    /// <summary>
    ///     Reads Character.m_lastHit directly, since it always reflects the blow currently killing the player.
    /// </summary>
    /// <param name="playerObject">The local player object.</param>
    /// <returns>The most recent hit, or null if unavailable.</returns>
    internal static HitData GetNativeLastHit(Player playerObject)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathMessageBuilder.GetNativeLastHit", 2d,
                $"DeathMessageBuilder.GetNativeLastHit(playerObject={playerObject})");
        }

        if (playerObject == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.GetNativeLastHit:382", 2d,
                    $"DeathMessageBuilder.GetNativeLastHit: returns null (line 382) - inputs " +
                    $"(playerObject={playerObject})");
            }

            return null;
        }

        try
        {
            FieldInfo lastHitField = FindLastHitField();
            {
                HitData getNativeLastHit = lastHitField == null ? null : lastHitField.GetValue(playerObject) as HitData;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathMessageBuilder.GetNativeLastHit:387", 2d,
                        $"DeathMessageBuilder.GetNativeLastHit: returns {getNativeLastHit} (line 387)");
                }

                return getNativeLastHit;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathMessageBuilder.391: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not read native last hit: " + ex.Message);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("DeathMessageBuilder.GetNativeLastHit:392", 2d,
                        $"DeathMessageBuilder.GetNativeLastHit: returns null (line 392) - inputs " +
                        $"(playerObject={playerObject})");
                }

                return null;
            }
        }
    }
}
