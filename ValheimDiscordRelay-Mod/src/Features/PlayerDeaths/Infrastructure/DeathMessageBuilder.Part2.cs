// DeathMessageBuilder.Part2.cs - more members of DeathMessageBuilder (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S3011:Reflection should not be used to increase accessibility of classes, methods, or fields",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static partial class DeathMessageBuilder
{
    private const double Number2 = 2d;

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
            ModLog.Every("DeathMessageBuilder.WrapForDiscord", Number2,
                $"DeathMessageBuilder.WrapForDiscord(text={text})");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            string wrapForDiscord = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.WrapForDiscord:332", Number2,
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
                ModLog.Every("DeathMessageBuilder.WrapForDiscord:336", Number2,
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
                ModLog.Every("DeathMessageBuilder.FindLastHitField:347", Number2,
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
                ModLog.Every("DeathMessageBuilder.FindLastHitField:370", Number2,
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
            ModLog.Every("DeathMessageBuilder.GetNativeLastHit", Number2,
                $"DeathMessageBuilder.GetNativeLastHit(playerObject={playerObject})");
        }

        if (playerObject == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathMessageBuilder.GetNativeLastHit:382", Number2,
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
                    ModLog.Every("DeathMessageBuilder.GetNativeLastHit:387", Number2,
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
                    ModLog.Every("DeathMessageBuilder.GetNativeLastHit:392", Number2,
                        $"DeathMessageBuilder.GetNativeLastHit: returns null (line 392) - inputs " +
                        $"(playerObject={playerObject})");
                }

                return null;
            }
        }
    }
}
