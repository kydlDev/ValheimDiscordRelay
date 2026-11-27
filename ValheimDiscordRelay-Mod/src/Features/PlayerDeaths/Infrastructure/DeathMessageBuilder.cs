using System;
using System.Reflection;
using UnityEngine;
using ValheimDiscordRelay.Core;
using KydlCore.Common;

namespace ValheimDiscordRelay.Client;

/// <summary>
/// The two renderings of one death message: plain/rich text for in-game chat, and Discord markdown.
/// </summary>
internal sealed class DeathMessage
{
    /// <summary>Text for the in-game shout (Unity rich text allowed, no emoji/markdown).</summary>
    internal string Game;

    /// <summary>Text for the Discord webhook (markdown, emoji stars and ANSI blocks allowed).</summary>
    internal string Discord;

    /// <summary>
    /// The creature or player blamed for the death (the same one the message names), or null for environmental
    /// and unknown deaths. Used by the death camera to turn towards the killer.
    /// </summary>
    internal AttackerInfo Killer;

    /// <summary>
    /// The total damage of the hit that killed the player (the finishing hit), or 0 when it is unknown. Set by
    /// <see cref="DeathMessageBuilder.AttachFinishingHit"/>; used by the weekly report's Death causes tab.
    /// </summary>
    internal float FinishingDamage;

    /// <summary>The damage type that made up most of the finishing hit ("Slash", "Fire"...); null/empty for plain damage or unknown.</summary>
    internal string FinishingType;

    /// <summary>
    /// The English name of an environmental cause of death ("Drowning", "Fall damage", "Falling tree"...), taken from the type of
    /// the killing hit, never from the wording of the message. Null when a creature or player is blamed (the Killer names the
    /// cause then) or when the cause is not known. Used by the weekly report's Death causes tab.
    /// </summary>
    internal string CauseName;

    internal DeathMessage(string game, string discord)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessage.DeathMessage", 2d, $"DeathMessage.DeathMessage(game={game}, discord={discord})");
        Game = game;
        Discord = discord;
    }

    internal static DeathMessage Same(string text)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessage.Same", 2d, $"DeathMessage.Same(text={text})");
        { var returnedAt52 = new DeathMessage(text, text); if (RuleLog.IsOn()) ModLog.Every("DeathMessage.Same:52", 2d, $"DeathMessage.Same: returns {returnedAt52} (line 52)"); return returnedAt52; }
    }
}

/// <summary>
/// Builds the human-readable death-cause sentence for the in-game shout and Discord message.
/// </summary>
internal static class DeathMessageBuilder
{
    private const string Esc = "\u001b";

    /// <summary>Discord ANSI code used for coloured (tagged) enemy names: dim red.</summary>
    internal const string AnsiColorStart = Esc + "[2;31m";
    internal const string AnsiReset = Esc + "[0m";

    /// <summary>
    /// How long after the last attributed hit a damage-over-time death (burning, poison) is still
    /// blamed on that attacker. Only used when the killing tick itself carries no attacker.
    /// </summary>
    private const float DamageOverTimeAttributionSeconds = 5f;

    /// <summary>
    /// Used when the killing hit names an attacker whose Character is already gone and nothing
    /// better is known (attacker id matches the snapshot).
    /// </summary>
    private const float SnapshotMaxAgeSeconds = 60f;

    /// <summary>
    /// Used when no hit information exists at all.
    /// </summary>
    private const float NoHitSnapshotMaxAgeSeconds = 10f;

    private static FieldInfo _lastHitField;
    private static bool _lastHitFieldSearched;

    /// <summary>
    /// Resolves the most likely death-cause message for the local player.
    /// </summary>
    /// <param name="fallbackHit">The mod's own last-recorded hit, used only if Valheim's own record is unavailable.</param>
    /// <param name="playerName">The local player's display name.</param>
    /// <param name="recentAttacker">Snapshot of the last creature that hit the player, captured at hit time.</param>
    /// <returns>The death message in in-game and Discord form.</returns>
    internal static DeathMessage GetDeathMessage(HitData fallbackHit, string playerName, AttackerInfo recentAttacker)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetDeathMessage", 2d, $"DeathMessageBuilder.GetDeathMessage(fallbackHit={fallbackHit}, playerName={playerName}, recentAttacker={recentAttacker})");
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
                ", attacker=" + (attacker == null ? "none" : "'" + attacker.Name + "' L" + attacker.Level +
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
                    built.Killer = attacker;

                { var returnedAt125 = built; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetDeathMessage:125", 2d, $"DeathMessageBuilder.GetDeathMessage: returns {returnedAt125} (line 125)"); return returnedAt125; }
            }

            string environmental = ResolveEnvironmentalDeath(hit, player);
            if (!string.IsNullOrWhiteSpace(environmental))
            {
                DeathMessage environmentalMessage = DeathMessage.Same(environmental);
                environmentalMessage.CauseName = EnvironmentalCauseName(hit.m_hitType);
                { var returnedAt133 = environmentalMessage; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetDeathMessage:133", 2d, $"DeathMessageBuilder.GetDeathMessage: returns {returnedAt133} (line 133)"); return returnedAt133; }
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
                        { var returnedAt146 = DeathMessage.Same(player + " " + SanitizePlainText(message)); if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetDeathMessage:146", 2d, $"DeathMessageBuilder.GetDeathMessage: returns {returnedAt146} (line 146)"); return returnedAt146; }
                }
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn()) RuleLog.Verbose($"DeathMessageBuilder.150: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Debug("Could not resolve death cause: " + ex.Message);
        }

        { var returnedAt155 = DeathMessage.Same(player + " got killed by Unknown."); if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetDeathMessage:155", 2d, $"DeathMessageBuilder.GetDeathMessage: returns {returnedAt155} (line 155)"); return returnedAt155; }
    }

    /// <summary>
    /// Picks the attacker to blame, trying (in order): the live attacker on the killing hit, the
    /// hit-time snapshot when that attacker has since despawned, and - for damage-over-time deaths
    /// whose killing tick carries no attacker - the most recent creature that hit the player.
    /// </summary>
    private static AttackerInfo ResolveAttacker(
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
                    live = hit.GetAttacker();
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn()) RuleLog.Verbose($"DeathMessageBuilder.178: caught {ex.GetType().FullName}: {ex.Message}");
                RelayDiagnostics.Debug("Could not resolve live attacker: " + ex.Message);
            }

            if (live != null && !ReferenceEquals(live, playerObject))
            {
                AttackerInfo info = AttackerInfo.FromCharacter(live, hit.m_attacker);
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

        // Killing hit has no attacker. Damage-over-time ticks (burning, poison) commonly look like this
        // even when the fire/poison was applied by a creature.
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
    /// Records on <paramref name="message"/> how hard the hit that killed the local player was and what kind of damage it was.
    /// Uses the game's own last hit (final once the player is dead), or the mod's own record when the game's is unavailable.
    /// Does nothing when there is no hit to read.
    /// </summary>
    internal static void AttachFinishingHit(DeathMessage message, HitData fallbackHit)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.AttachFinishingHit", 2d, $"DeathMessageBuilder.AttachFinishingHit(message={message}, fallbackHit={fallbackHit})");
        if (message == null)
            { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.AttachFinishingHit:240", 2d, $"DeathMessageBuilder.AttachFinishingHit: returns (line 240) - inputs (message={message}, fallbackHit={fallbackHit})"); return; }

        try
        {
            HitData hit = GetNativeLastHit(Player.m_localPlayer) ?? fallbackHit;
            if (hit == null)
                { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.AttachFinishingHit:246", 2d, $"DeathMessageBuilder.AttachFinishingHit: returns (line 246) - inputs (message={message}, fallbackHit={fallbackHit})"); return; }

            float total = hit.GetTotalDamage();
            if (float.IsNaN(total) || float.IsInfinity(total) || total <= 0f)
                { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.AttachFinishingHit:250", 2d, $"DeathMessageBuilder.AttachFinishingHit: returns (line 250) - inputs (message={message}, fallbackHit={fallbackHit})"); return; }

            message.FinishingDamage = total;
            message.FinishingType = DominantDamageType(hit);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn()) RuleLog.Verbose($"DeathMessageBuilder.257: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Debug("Could not read the finishing hit: " + ex.Message);
        }
    }

    /// <summary>
    /// The damage type that makes up most of the hit, in English. Empty when plain (generic) damage dominates, which is what
    /// falling, drowning and similar environmental hits do: their cause already says what hurt.
    /// </summary>
    private static string DominantDamageType(HitData hit)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DominantDamageType", 2d, $"DeathMessageBuilder.DominantDamageType(hit={hit})");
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

        { var returnedAt283 = d.m_damage > best ? string.Empty : type; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DominantDamageType:283", 2d, $"DeathMessageBuilder.DominantDamageType: returns {returnedAt283} (line 283)"); return returnedAt283; }
    }

    private static void PickLarger(ref float best, ref string type, float amount, string name)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.PickLarger", 2d, $"DeathMessageBuilder.PickLarger(best={best}, type={type}, amount={amount}, name={name})");
        if (amount > best)
        {
            best = amount;
            type = name;
        }
    }

    private static bool IsDamageOverTime(HitData.HitType type)
    {
        if (RuleLog.IsOn()) ModLog.Verbose($"DeathMessageBuilder.IsDamageOverTime(type={type})");
        { var returnedAt299 = type == HitData.HitType.Burning || type == HitData.HitType.Poisoned; if (RuleLog.IsOn()) ModLog.Verbose($"DeathMessageBuilder.IsDamageOverTime: returns {returnedAt299} (line 299)"); return returnedAt299; }
    }

    /// <summary>
    /// Death message for a killer that is not a boss: animals (by star count) and every other enemy each have
    /// their own quote list in <see cref="DeathQuotes"/>.
    /// </summary>
    private static DeathMessage BuildCreatureMessage(string player, AttackerInfo attacker)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.BuildCreatureMessage", 2d, $"DeathMessageBuilder.BuildCreatureMessage(player={player}, attacker={attacker})");
        { var returnedAt309 = DeathQuotes.PickCreature(player, attacker); if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.BuildCreatureMessage:309", 2d, $"DeathMessageBuilder.BuildCreatureMessage: returns {returnedAt309} (line 309)"); return returnedAt309; }
    }

    /// <summary>
    /// Boss message. Also used for creatures whose display name carries a colour tag, which Valheim
    /// uses for its special/boss-like enemies. The quotes are in <see cref="BossKillerQuotes"/>.
    /// </summary>
    private static DeathMessage BuildBossMessage(string player, AttackerInfo boss)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.BuildBossMessage", 2d, $"DeathMessageBuilder.BuildBossMessage(player={player}, boss={boss})");
        { var returnedAt319 = DeathQuotes.PickBoss(player, boss); if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.BuildBossMessage:319", 2d, $"DeathMessageBuilder.BuildBossMessage: returns {returnedAt319} (line 319)"); return returnedAt319; }
    }

    /// <summary>
    /// Wraps a death message in a Discord code block. Uses the ansi language when the text carries
    /// ANSI colour codes (otherwise Discord would show the raw escape characters), plain otherwise.
    /// </summary>
    /// <param name="text">The unwrapped Discord death message.</param>
    /// <returns>The message inside a code block.</returns>
    internal static string WrapForDiscord(string text)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.WrapForDiscord", 2d, $"DeathMessageBuilder.WrapForDiscord(text={text})");
        if (string.IsNullOrWhiteSpace(text))
            { var returnedAt332 = text; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.WrapForDiscord:332", 2d, $"DeathMessageBuilder.WrapForDiscord: returns {returnedAt332} (line 332)"); return returnedAt332; }

        string body = text.Replace("```", "'''").Trim();
        bool hasAnsi = body.IndexOf(Esc, StringComparison.Ordinal) >= 0;
        { var returnedAt336 = (hasAnsi ? "```ansi\n" : "```\n") + body + "\n```"; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.WrapForDiscord:336", 2d, $"DeathMessageBuilder.WrapForDiscord: returns {returnedAt336} (line 336)"); return returnedAt336; }
    }

    /// <summary>
    /// Finds Character.m_lastHit, which lives on the Character base class, so the whole type
    /// hierarchy is searched (Type.GetField on Player alone misses private base fields).
    /// </summary>
    private static FieldInfo FindLastHitField()
    {
        if (_lastHitFieldSearched)
            { var returnedAt347 = _lastHitField; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.FindLastHitField:347", 2d, $"DeathMessageBuilder.FindLastHitField: returns {returnedAt347} (line 347)"); return returnedAt347; }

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
            RelayDiagnostics.Warning("Could not locate Character.m_lastHit; death cause falls back to the mod's own hit tracking.");

        { var returnedAt370 = _lastHitField; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.FindLastHitField:370", 2d, $"DeathMessageBuilder.FindLastHitField: returns {returnedAt370} (line 370)"); return returnedAt370; }
    }

    /// <summary>
    /// Reads Character.m_lastHit directly, since it always reflects the blow currently killing the player.
    /// </summary>
    /// <param name="playerObject">The local player object.</param>
    /// <returns>The most recent hit, or null if unavailable.</returns>
    private static HitData GetNativeLastHit(Player playerObject)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetNativeLastHit", 2d, $"DeathMessageBuilder.GetNativeLastHit(playerObject={playerObject})");
        if (playerObject == null)
            { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetNativeLastHit:382", 2d, $"DeathMessageBuilder.GetNativeLastHit: returns null (line 382) - inputs (playerObject={playerObject})"); return null; }

        try
        {
            FieldInfo lastHitField = FindLastHitField();
            { var returnedAt387 = lastHitField == null ? null : lastHitField.GetValue(playerObject) as HitData; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetNativeLastHit:387", 2d, $"DeathMessageBuilder.GetNativeLastHit: returns {returnedAt387} (line 387)"); return returnedAt387; }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn()) RuleLog.Verbose($"DeathMessageBuilder.391: caught {ex.GetType().FullName}: {ex.Message}");
            RelayDiagnostics.Debug("Could not read native last hit: " + ex.Message);
            { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.GetNativeLastHit:392", 2d, $"DeathMessageBuilder.GetNativeLastHit: returns null (line 392) - inputs (playerObject={playerObject})"); return null; }
        }
    }

    /// <summary>
    /// Which death has a quote list of its own: crushing by a tree, cart, boat, structure, stone spike, drawbridge, turret,
    /// catapult or impact, and dying in water (ordinary or the boiling Ashlands sea). Null for every other hit type.
    /// </summary>
    private static DeathQuoteKind? QuoteKindOf(HitData.HitType type)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf", 2d, $"DeathMessageBuilder.QuoteKindOf(type={type})");
        switch (type)
        {
            case HitData.HitType.Tree: { var returnedAt405 = DeathQuoteKind.Tree; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:405", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt405} (line 405)"); return returnedAt405; }
            case HitData.HitType.Cart: { var returnedAt406 = DeathQuoteKind.Cart; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:406", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt406} (line 406)"); return returnedAt406; }
            case HitData.HitType.Boat: { var returnedAt407 = DeathQuoteKind.Boat; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:407", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt407} (line 407)"); return returnedAt407; }
            case HitData.HitType.Structural: { var returnedAt408 = DeathQuoteKind.Structure; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:408", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt408} (line 408)"); return returnedAt408; }
            case HitData.HitType.Stalagtite: { var returnedAt409 = DeathQuoteKind.Stalagmite; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:409", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt409} (line 409)"); return returnedAt409; }
            case HitData.HitType.DrawBridge: { var returnedAt410 = DeathQuoteKind.DrawBridge; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:410", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt410} (line 410)"); return returnedAt410; }
            case HitData.HitType.Turret: { var returnedAt411 = DeathQuoteKind.Turret; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:411", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt411} (line 411)"); return returnedAt411; }
            case HitData.HitType.Catapult: { var returnedAt412 = DeathQuoteKind.Catapult; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:412", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt412} (line 412)"); return returnedAt412; }
            case HitData.HitType.Impact: { var returnedAt413 = DeathQuoteKind.Impact; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:413", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt413} (line 413)"); return returnedAt413; }
            case HitData.HitType.Drowning:
            case HitData.HitType.Water:
                { var returnedAt416 = DeathQuoteKind.Swimming; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:416", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt416} (line 416)"); return returnedAt416; }
            case HitData.HitType.AshlandsOcean: { var returnedAt417 = DeathQuoteKind.AshlandsSea; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:417", 2d, $"DeathMessageBuilder.QuoteKindOf: returns {returnedAt417} (line 417)"); return returnedAt417; }
            default: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.QuoteKindOf:418", 2d, $"DeathMessageBuilder.QuoteKindOf: returns null (line 418) - inputs (type={type})"); return null; }
        }
    }

    private static string ResolveEnvironmentalDeath(HitData hit, string player)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.ResolveEnvironmentalDeath", 2d, $"DeathMessageBuilder.ResolveEnvironmentalDeath(hit={hit}, player={player})");
        if (hit == null)
            { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.ResolveEnvironmentalDeath:426", 2d, $"DeathMessageBuilder.ResolveEnvironmentalDeath: returns null (line 426) - inputs (hit={hit}, player={player})"); return null; }

        DeathQuoteKind? kind = QuoteKindOf(hit.m_hitType);
        if (kind.HasValue)
            { var returnedAt430 = DeathQuotes.PickKind(player, kind.Value); if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.ResolveEnvironmentalDeath:430", 2d, $"DeathMessageBuilder.ResolveEnvironmentalDeath: returns {returnedAt430} (line 430)"); return returnedAt430; }

        switch (hit.m_hitType)
        {
            case HitData.HitType.Burning:
            case HitData.HitType.Freezing:
            case HitData.HitType.Poisoned:
            case HitData.HitType.Smoke:
            case HitData.HitType.EdgeOfWorld:
            case HitData.HitType.CinderFire:
            case HitData.HitType.AshlandsLava:
            case HitData.HitType.Incinerator:
            case HitData.HitType.Fall:
            case HitData.HitType.Self:
                { var returnedAt444 = DeathQuotes.PickEnvironmental(player, DescribeCause(hit.m_hitType)); if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.ResolveEnvironmentalDeath:444", 2d, $"DeathMessageBuilder.ResolveEnvironmentalDeath: returns {returnedAt444} (line 444)"); return returnedAt444; }

            default:
                { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.ResolveEnvironmentalDeath:447", 2d, $"DeathMessageBuilder.ResolveEnvironmentalDeath: returns null (line 447) - inputs (hit={hit}, player={player})"); return null; }
        }
    }

    /// <summary>
    /// The English name the weekly report files an environmental death under, from the type of the killing hit. The wording of
    /// the death message is never used for this: it holds the player's name and random jokes, so searching it for words such as
    /// "fall" or "fire" misfiled deaths (a falling tree became "Fall damage", lava and carts became "Unknown").
    /// Null for a hit type that is not environmental.
    /// </summary>
    internal static string EnvironmentalCauseName(HitData.HitType type)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName", 2d, $"DeathMessageBuilder.EnvironmentalCauseName(type={type})");
        switch (type)
        {
            case HitData.HitType.Drowning: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:462", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Drowning\" (line 462) - inputs (type={type})"); return "Drowning"; }
            case HitData.HitType.Burning: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:463", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Burning\" (line 463) - inputs (type={type})"); return "Burning"; }
            case HitData.HitType.Freezing: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:464", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Freezing\" (line 464) - inputs (type={type})"); return "Freezing"; }
            case HitData.HitType.Poisoned: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:465", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Poison\" (line 465) - inputs (type={type})"); return "Poison"; }
            case HitData.HitType.Water: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:466", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Water damage\" (line 466) - inputs (type={type})"); return "Water damage"; }
            case HitData.HitType.Smoke: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:467", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Smoke\" (line 467) - inputs (type={type})"); return "Smoke"; }
            case HitData.HitType.EdgeOfWorld: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:468", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Edge of the world\" (line 468) - inputs (type={type})"); return "Edge of the world"; }
            case HitData.HitType.CinderFire: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:469", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Cinder fire\" (line 469) - inputs (type={type})"); return "Cinder fire"; }
            case HitData.HitType.AshlandsOcean: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:470", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Ashlands ocean\" (line 470) - inputs (type={type})"); return "Ashlands ocean"; }
            case HitData.HitType.AshlandsLava: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:471", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Lava\" (line 471) - inputs (type={type})"); return "Lava"; }
            case HitData.HitType.Incinerator: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:472", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Incinerator\" (line 472) - inputs (type={type})"); return "Incinerator"; }
            case HitData.HitType.Fall: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:473", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Fall damage\" (line 473) - inputs (type={type})"); return "Fall damage"; }
            case HitData.HitType.Self: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:474", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Self-inflicted damage\" (line 474) - inputs (type={type})"); return "Self-inflicted damage"; }
            case HitData.HitType.Tree: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:475", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Falling tree\" (line 475) - inputs (type={type})"); return "Falling tree"; }
            case HitData.HitType.Cart: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:476", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Cart\" (line 476) - inputs (type={type})"); return "Cart"; }
            case HitData.HitType.Boat: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:477", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Boat\" (line 477) - inputs (type={type})"); return "Boat"; }
            case HitData.HitType.Structural: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:478", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Collapsing structure\" (line 478) - inputs (type={type})"); return "Collapsing structure"; }
            case HitData.HitType.Stalagtite: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:479", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Falling stalactite\" (line 479) - inputs (type={type})"); return "Falling stalactite"; }
            case HitData.HitType.DrawBridge: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:480", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Drawbridge\" (line 480) - inputs (type={type})"); return "Drawbridge"; }
            case HitData.HitType.Turret: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:481", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Turret\" (line 481) - inputs (type={type})"); return "Turret"; }
            case HitData.HitType.Catapult: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:482", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Catapult\" (line 482) - inputs (type={type})"); return "Catapult"; }
            case HitData.HitType.Impact: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:483", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns \"Impact damage\" (line 483) - inputs (type={type})"); return "Impact damage"; }
            default: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.EnvironmentalCauseName:484", 2d, $"DeathMessageBuilder.EnvironmentalCauseName: returns null (line 484) - inputs (type={type})"); return null; }
        }
    }

    /// <summary>
    /// Short lower-case phrase for an environmental hit type; fills {Cause} in the environmental quotes
    /// ("...one of Valheim's many creative ways to die, {Cause}.").
    /// </summary>
    private static string DescribeCause(HitData.HitType type)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause", 2d, $"DeathMessageBuilder.DescribeCause(type={type})");
        switch (type)
        {
            case HitData.HitType.Burning: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:497", 2d, $"DeathMessageBuilder.DescribeCause: returns \"burning\" (line 497) - inputs (type={type})"); return "burning"; }
            case HitData.HitType.Freezing: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:498", 2d, $"DeathMessageBuilder.DescribeCause: returns \"freezing\" (line 498) - inputs (type={type})"); return "freezing"; }
            case HitData.HitType.Poisoned: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:499", 2d, $"DeathMessageBuilder.DescribeCause: returns \"poisoning\" (line 499) - inputs (type={type})"); return "poisoning"; }
            case HitData.HitType.Smoke: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:500", 2d, $"DeathMessageBuilder.DescribeCause: returns \"smoke inhalation\" (line 500) - inputs (type={type})"); return "smoke inhalation"; }
            case HitData.HitType.EdgeOfWorld: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:501", 2d, $"DeathMessageBuilder.DescribeCause: returns \"the edge of the world\" (line 501) - inputs (type={type})"); return "the edge of the world"; }
            case HitData.HitType.CinderFire: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:502", 2d, $"DeathMessageBuilder.DescribeCause: returns \"cinder fire\" (line 502) - inputs (type={type})"); return "cinder fire"; }
            case HitData.HitType.AshlandsLava: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:503", 2d, $"DeathMessageBuilder.DescribeCause: returns \"taking a dip in lava\" (line 503) - inputs (type={type})"); return "taking a dip in lava"; }
            case HitData.HitType.Incinerator: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:504", 2d, $"DeathMessageBuilder.DescribeCause: returns \"getting incinerated\" (line 504) - inputs (type={type})"); return "getting incinerated"; }
            case HitData.HitType.Fall: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:505", 2d, $"DeathMessageBuilder.DescribeCause: returns \"falling\" (line 505) - inputs (type={type})"); return "falling"; }
            case HitData.HitType.Self: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:506", 2d, $"DeathMessageBuilder.DescribeCause: returns \"self-inflicted damage\" (line 506) - inputs (type={type})"); return "self-inflicted damage"; }
            default: { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.DescribeCause:507", 2d, $"DeathMessageBuilder.DescribeCause: returns \"the elements\" (line 507) - inputs (type={type})"); return "the elements"; }
        }
    }

    private static string SanitizePlainText(string value)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.SanitizePlainText", 2d, $"DeathMessageBuilder.SanitizePlainText(value={value})");
        if (string.IsNullOrWhiteSpace(value))
            { if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.SanitizePlainText:515", 2d, $"DeathMessageBuilder.SanitizePlainText: returns \"Unknown\" (line 515) - inputs (value={value})"); return "Unknown"; }

        string s = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (s.Length > 120)
            s = s.Substring(0, 119) + "…";
        { var returnedAt520 = s; if (RuleLog.IsOn()) ModLog.Every("DeathMessageBuilder.SanitizePlainText:520", 2d, $"DeathMessageBuilder.SanitizePlainText: returns {returnedAt520} (line 520)"); return returnedAt520; }
    }
}
