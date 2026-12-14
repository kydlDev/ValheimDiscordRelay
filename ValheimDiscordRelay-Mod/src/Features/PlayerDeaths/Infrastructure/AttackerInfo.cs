// AttackerInfo.cs - Immutable snapshot of the creature (or player) that damaged the local player. Captured ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.RegularExpressions;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

/// <summary>
///     Immutable snapshot of the creature (or player) that damaged the local player. Captured at hit time, because the
///     attacker's Character object may already be dead or despawned by the time the local player actually dies.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed class AttackerInfo
{
    private const double Number2 = 2d;
    private const int Number119 = 119;
    private const int Number120 = 120;

    /// <summary>Highest star count shown, so modded high levels can't flood a message.</summary>
    private const int MaxStars = 5;

    private static readonly Regex ColorOpenTag =
        new("<color=([^>]*)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AnyTag = new("<[^>]*>", RegexOptions.CultureInvariant);

    /// <summary>Name with all rich-text tags removed, whitespace-normalised, Discord-safe.</summary>
    internal string Name { get; private set; }

    /// <summary>True if Valheim's display name carried a &lt;color=...&gt; tag.</summary>
    internal bool HasColorTag { get; private set; }

    /// <summary>The value of the first colour tag (e.g. "orange"), or null.</summary>
    internal string ColorValue { get; private set; }

    /// <summary>Creature level as reported by Valheim: 1 = no stars, 2 = one star, 3 = two stars.</summary>
    internal int Level { get; private set; }

    /// <summary>True for real bosses and for any enemy whose display name carries a colour tag.</summary>
    internal bool IsBoss { get; private set; }

    internal bool IsPlayer { get; private set; }

    /// <summary>
    ///     True only when the game itself says the creature is a boss (Character.IsBoss). Unlike <see cref="IsBoss" />
    ///     it is not set for an enemy that merely has a colour tag in its name; the weekly report counts only these as
    ///     bosses.
    /// </summary>
    internal bool IsGameBoss { get; private set; }

    /// <summary>The attacker's prefab name without "(Clone)" (e.g. "Boar", "Bjorn", "Bat_swamp"), or null.</summary>
    internal string PrefabName { get; private set; }

    /// <summary>
    ///     The creature's name as the game stores it (Character.m_name, a localization key such as "$enemy_greydwarf"),
    ///     or null for a player or when it cannot be read. Unlike <see cref="Name" /> it does not depend on the game's
    ///     language, so the weekly report uses it to name the killer in English (see EnglishNames).
    /// </summary>
    internal string NameKey { get; private set; }

    /// <summary>
    ///     True if the prefab is one of the animals listed in <see cref="DeathQuotes" />. Never true for players or
    ///     bosses.
    /// </summary>
    internal bool IsAnimal { get; private set; }

    /// <summary>The ZDOID stored in HitData.m_attacker when this snapshot was taken.</summary>
    internal ZDOID AttackerId { get; private set; }

    /// <summary>
    ///     The attacker's object key, the same text the boss announcement and the weekly report use to tell two bosses
    ///     of the same kind apart (BossAnnouncer.MakeKey), or null when the hit carried no attacker.
    /// </summary>
    internal string ObjectKey
    {
        get
        {
            try
            {
                // No attacker in the hit: the ZDOID is the empty one (user 0, id 0).
                if (AttackerId.UserID == 0L && AttackerId.ID == 0u)
                {
                    return null;
                }

                return BossAnnouncer.MakeKey(AttackerId.UserID, AttackerId.ID);
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"AttackerInfo.80: caught {caught.GetType().FullName}: {caught.Message}");
                }

                return null;
            }
        }
    }

    /// <summary>Time.unscaledTime at capture.</summary>
    internal float CapturedAt { get; private set; }

    /// <summary>
    ///     World position of the attacker's centre when this snapshot was taken (valid when
    ///     <see cref="HasPosition" />).
    /// </summary>
    internal Vector3 Position { get; private set; }

    internal bool HasPosition { get; private set; }

    /// <summary>Number of stars to display (0 for level 1).</summary>
    internal int StarCount => Mathf.Clamp(Level - 1, 0, MaxStars);

    /// <summary>
    ///     Builds a snapshot from a live Character.
    /// </summary>
    /// <param name="attacker">The attacking character.</param>
    /// <param name="attackerId">HitData.m_attacker of the hit that identified it.</param>
    /// <returns>The snapshot, or null if the character has no usable name.</returns>
    internal static AttackerInfo FromCharacter(Character attacker, ZDOID attackerId)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AttackerInfo.FromCharacter", Number2,
                $"AttackerInfo.FromCharacter(attacker={attacker}, attackerId={attackerId})");
        }

        if (attacker == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.FromCharacter:111", Number2,
                    $"AttackerInfo.FromCharacter: returns null (line 111) - inputs (attacker={attacker}, " +
                    $"attackerId={attackerId})");
            }

            return null;
        }

        string raw;
        try
        {
            raw = attacker.GetHoverName();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"AttackerInfo.119: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not read attacker name: " + ex.Message);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("AttackerInfo.FromCharacter:121", Number2,
                        $"AttackerInfo.FromCharacter: returns null (line 121) - inputs (attacker={attacker}, " +
                        $"attackerId={attackerId})");
                }

                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(raw))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.FromCharacter:125", Number2,
                    $"AttackerInfo.FromCharacter: returns null (line 125) - inputs (attacker={attacker}, " +
                    $"attackerId={attackerId})");
            }

            return null;
        }

        string plain = StripTags(raw);
        if (string.IsNullOrWhiteSpace(plain))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.FromCharacter:129", Number2,
                    $"AttackerInfo.FromCharacter: returns null (line 129) - inputs (attacker={attacker}, " +
                    $"attackerId={attackerId})");
            }

            return null;
        }

        var info = new AttackerInfo();
        info.Name = plain;
        info.AttackerId = attackerId;
        info.CapturedAt = Time.unscaledTime;
        info.IsPlayer = attacker is Player;

        try
        {
            info.Position = attacker.GetCenterPoint();
            info.HasPosition = true;
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"AttackerInfo.144: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not read attacker position: " + ex.Message);
        }

        Match color = ColorOpenTag.Match(raw);
        if (color.Success)
        {
            info.HasColorTag = true;
            info.ColorValue = color.Groups[1].Value.Trim();
        }

        try
        {
            info.Level = Mathf.Max(1, attacker.GetLevel());
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"AttackerInfo.161: caught {caught.GetType().FullName}: {caught.Message}");
            }

            info.Level = 1;
        }

        try
        {
            info.IsBoss = attacker.IsBoss();
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"AttackerInfo.171: caught {caught.GetType().FullName}: {caught.Message}");
            }

            info.IsBoss = false;
        }

        info.IsGameBoss = info.IsBoss && !info.IsPlayer;

        // Enemies whose display name carries a colour tag are special/boss-like: treat them as bosses.
        if (info.HasColorTag)
        {
            info.IsBoss = true;
        }

        try
        {
            if (attacker.gameObject != null)
            {
                info.PrefabName = BossCatalog.CleanPrefabName(attacker.gameObject.name);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"AttackerInfo.188: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not read attacker prefab name: " + ex.Message);
        }

        if (!info.IsPlayer)
        {
            try
            {
                info.NameKey = attacker.m_name;
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"AttackerInfo.200: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Debug("Could not read attacker name key: " + ex.Message);
            }
        }

        info.IsAnimal = !info.IsPlayer && !info.IsBoss && DeathQuotes.IsAnimalPrefab(info.PrefabName);

        {
            AttackerInfo fromCharacter = info;
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.FromCharacter:202", Number2,
                    $"AttackerInfo.FromCharacter: returns {fromCharacter} (line 202)");
            }

            return fromCharacter;
        }
    }

    /// <summary>Repeats <paramref name="glyph" /> once per star.</summary>
    internal string BuildStars(string glyph)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AttackerInfo.BuildStars", Number2, $"AttackerInfo.BuildStars(glyph={glyph})");
        }

        int count = StarCount;
        if (count <= 0)
        {
            string buildStars = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.BuildStars:211", Number2,
                    $"AttackerInfo.BuildStars: returns {buildStars} (line 211)");
            }

            return buildStars;
        }

        var sb = new StringBuilder(count * glyph.Length);
        for (int i = 0; i < count; i++)
        {
            sb.Append(glyph);
        }

        {
            string toString = sb.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.BuildStars:216", Number2,
                    $"AttackerInfo.BuildStars: returns {toString} (line 216)");
            }

            return toString;
        }
    }

    /// <summary>
    ///     Removes every rich-text tag, collapses line breaks, neutralises Discord code fences and caps the length.
    /// </summary>
    private static string StripTags(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("AttackerInfo.StripTags", Number2, $"AttackerInfo.StripTags(value={value})");
        }

        string s = AnyTag.Replace(value, string.Empty)
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Replace("`", "'")
            .Trim();

        if (s.Length > Number120)
        {
            s = s.Substring(0, Number119) + "…";
        }

        {
            string stripTags = s;
            if (RuleLog.IsOn())
            {
                ModLog.Every("AttackerInfo.StripTags:235", Number2,
                    $"AttackerInfo.StripTags: returns {stripTags} (line 235)");
            }

            return stripTags;
        }
    }
}
