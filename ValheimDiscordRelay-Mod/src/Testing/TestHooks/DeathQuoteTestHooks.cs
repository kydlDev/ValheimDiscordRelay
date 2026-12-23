// DeathQuoteTestHooks.cs - TEST ONLY: a death message of every kind comes from its own list of quotes

using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

namespace ValheimDiscordRelay.Testing.TestHooks;

/// <summary>TEST ONLY: a death message of every kind comes from its own list of quotes.</summary>
internal static class DeathQuoteTestHooks
{
    /// <summary>The game's own record of the last hit on a character (read by the death message builder).</summary>
    private static readonly AccessTools.FieldRef<Character, HitData> LastHit =
        AccessTools.FieldRefAccess<Character, HitData>("m_lastHit");

    private static readonly Dictionary<string, HitData.HitType> Kinds = new()
    {
        { "Tree", HitData.HitType.Tree },
        { "Cart", HitData.HitType.Cart },
        { "Boat", HitData.HitType.Boat },
        { "Structure", HitData.HitType.Structural },
        { "Stalagmite", HitData.HitType.Stalagtite },
        { "DrawBridge", HitData.HitType.DrawBridge },
        { "Turret", HitData.HitType.Turret },
        { "Catapult", HitData.HitType.Catapult },
        { "Impact", HitData.HitType.Impact },
        { "Swimming", HitData.HitType.Drowning },
        { "AshlandsSea", HitData.HitType.AshlandsOcean }
    };

    /// <summary>
    ///     Builds the death message for a hit of this type through the real DeathMessageBuilder.GetDeathMessage and
    ///     checks it is one of the quotes of the matching list. kind: Tree, Cart, Boat, Structure, Stalagmite,
    ///     DrawBridge, Turret, Catapult, Impact, Swimming, AshlandsSea. Returns "PASS: text" or "FAIL: reason".
    /// </summary>
    [TestHook("valheimdiscordrelay.deathQuote")]
    private static string DeathQuote(string kind)
    {
        string answer = "FAIL: unknown kind " + kind;
        if (Kinds.TryGetValue(kind, out HitData.HitType type))
        {
            DeathMessage message = Build(kind, type);
            answer = Judge(kind, type, message != null ? message.Game : null);
        }

        // The quote text is only logged by Judge: a quote may contain a word like "failed", which the test step's
        // notContains FAIL would read as a failure.
        ModLog.Info("[Test] deathQuote " + kind + ": " + answer);
        return answer;
    }

    /// <summary>
    ///     The builder reads the live player's Character.m_lastHit first (final at a real death). Here the player is
    ///     alive and may still carry an old hit from an earlier test (2026-11-14: a Fall hit left by the
    ///     ComfortMagicBubbles suite in the same session made every Tree quote fail), so that hit is set aside while
    ///     the quote is built and put back afterwards.
    /// </summary>
    private static DeathMessage Build(string kind, HitData.HitType type)
    {
        Player player = Player.m_localPlayer;
        HitData kept = player != null ? LastHit(player) : null;
        if (player != null)
        {
            LastHit(player) = null;
        }

        DeathMessage message;
        try
        {
            message = DeathMessageBuilder.GetDeathMessage(new HitData { m_hitType = type }, "Tester", null);
        }
        finally
        {
            if (player != null)
            {
                LastHit(player) = kept;
            }
        }

        ModLog.Verbose("[Test] deathQuote " + kind + ": the player's own last hit (" +
                       (kept == null ? "none" : kept.m_hitType.ToString()) + ") was set aside while building it");
        return message;
    }

    private static string Judge(string kind, HitData.HitType type, string game)
    {
        string answer;
        var quoteKind = (DeathQuoteKind)Enum.Parse(typeof(DeathQuoteKind), kind);
        if (string.IsNullOrEmpty(game))
        {
            answer = "FAIL: no message for " + type;
        }
        else if (game.Contains("{"))
        {
            answer = "FAIL: unfilled placeholder: " + game;
        }
        else if (DeathQuoteLists.For(quoteKind).Quotes.Any(q => q.Replace("{Player.name}", "Tester") == game))
        {
            answer = "PASS: the " + kind + " message comes from its list";
        }
        else
        {
            answer = "FAIL: not from the " + kind + " list (live last hit overrides?): " + game;
        }

        ModLog.Info("[Test] deathQuote " + kind + " text: " + game);
        return answer;
    }
}
