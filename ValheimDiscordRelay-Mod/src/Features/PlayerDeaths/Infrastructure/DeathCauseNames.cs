using System;
using System.Reflection;
using UnityEngine;
using ValheimDiscordRelay.Core;
using KydlCore.Common;
namespace ValheimDiscordRelay.Client;

/// <summary>How a death cause is named and quoted (split out of DeathMessageBuilder, release gate G04).</summary>
internal static class DeathCauseNames
{
    /// <summary>
    /// Which death has a quote list of its own: crushing by a tree, cart, boat, structure, stone spike, drawbridge, turret,
    /// catapult or impact, and dying in water (ordinary or the boiling Ashlands sea). Null for every other hit type.
    /// </summary>
    internal static DeathQuoteKind? QuoteKindOf(HitData.HitType type)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf", 2d, $"DeathCauseNames.QuoteKindOf(type={type})");
        switch (type)
        {
            case HitData.HitType.Tree: { var returnedAt405 = DeathQuoteKind.Tree; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:405", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt405} (line 405)"); return returnedAt405; }
            case HitData.HitType.Cart: { var returnedAt406 = DeathQuoteKind.Cart; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:406", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt406} (line 406)"); return returnedAt406; }
            case HitData.HitType.Boat: { var returnedAt407 = DeathQuoteKind.Boat; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:407", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt407} (line 407)"); return returnedAt407; }
            case HitData.HitType.Structural: { var returnedAt408 = DeathQuoteKind.Structure; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:408", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt408} (line 408)"); return returnedAt408; }
            case HitData.HitType.Stalagtite: { var returnedAt409 = DeathQuoteKind.Stalagmite; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:409", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt409} (line 409)"); return returnedAt409; }
            case HitData.HitType.DrawBridge: { var returnedAt410 = DeathQuoteKind.DrawBridge; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:410", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt410} (line 410)"); return returnedAt410; }
            case HitData.HitType.Turret: { var returnedAt411 = DeathQuoteKind.Turret; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:411", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt411} (line 411)"); return returnedAt411; }
            case HitData.HitType.Catapult: { var returnedAt412 = DeathQuoteKind.Catapult; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:412", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt412} (line 412)"); return returnedAt412; }
            case HitData.HitType.Impact: { var returnedAt413 = DeathQuoteKind.Impact; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:413", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt413} (line 413)"); return returnedAt413; }
            case HitData.HitType.Drowning:
            case HitData.HitType.Water:
                { var returnedAt416 = DeathQuoteKind.Swimming; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:416", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt416} (line 416)"); return returnedAt416; }
            case HitData.HitType.AshlandsOcean: { var returnedAt417 = DeathQuoteKind.AshlandsSea; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:417", 2d, $"DeathCauseNames.QuoteKindOf: returns {returnedAt417} (line 417)"); return returnedAt417; }
            default: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.QuoteKindOf:418", 2d, $"DeathCauseNames.QuoteKindOf: returns null (line 418) - inputs (type={type})"); return null; }
        }
    }

    internal static string ResolveEnvironmentalDeath(HitData hit, string player)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath", 2d, $"DeathCauseNames.ResolveEnvironmentalDeath(hit={hit}, player={player})");
        if (hit == null)
            { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:426", 2d, $"DeathCauseNames.ResolveEnvironmentalDeath: returns null (line 426) - inputs (hit={hit}, player={player})"); return null; }

        DeathQuoteKind? kind = QuoteKindOf(hit.m_hitType);
        if (kind.HasValue)
            { var returnedAt430 = DeathQuotes.PickKind(player, kind.Value); if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:430", 2d, $"DeathCauseNames.ResolveEnvironmentalDeath: returns {returnedAt430} (line 430)"); return returnedAt430; }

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
                { var returnedAt444 = DeathQuotes.PickEnvironmental(player, DescribeCause(hit.m_hitType)); if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:444", 2d, $"DeathCauseNames.ResolveEnvironmentalDeath: returns {returnedAt444} (line 444)"); return returnedAt444; }

            default:
                { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.ResolveEnvironmentalDeath:447", 2d, $"DeathCauseNames.ResolveEnvironmentalDeath: returns null (line 447) - inputs (hit={hit}, player={player})"); return null; }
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
        if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName", 2d, $"DeathCauseNames.EnvironmentalCauseName(type={type})");
        switch (type)
        {
            case HitData.HitType.Drowning: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:462", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Drowning\" (line 462) - inputs (type={type})"); return "Drowning"; }
            case HitData.HitType.Burning: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:463", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Burning\" (line 463) - inputs (type={type})"); return "Burning"; }
            case HitData.HitType.Freezing: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:464", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Freezing\" (line 464) - inputs (type={type})"); return "Freezing"; }
            case HitData.HitType.Poisoned: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:465", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Poison\" (line 465) - inputs (type={type})"); return "Poison"; }
            case HitData.HitType.Water: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:466", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Water damage\" (line 466) - inputs (type={type})"); return "Water damage"; }
            case HitData.HitType.Smoke: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:467", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Smoke\" (line 467) - inputs (type={type})"); return "Smoke"; }
            case HitData.HitType.EdgeOfWorld: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:468", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Edge of the world\" (line 468) - inputs (type={type})"); return "Edge of the world"; }
            case HitData.HitType.CinderFire: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:469", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Cinder fire\" (line 469) - inputs (type={type})"); return "Cinder fire"; }
            case HitData.HitType.AshlandsOcean: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:470", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Ashlands ocean\" (line 470) - inputs (type={type})"); return "Ashlands ocean"; }
            case HitData.HitType.AshlandsLava: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:471", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Lava\" (line 471) - inputs (type={type})"); return "Lava"; }
            case HitData.HitType.Incinerator: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:472", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Incinerator\" (line 472) - inputs (type={type})"); return "Incinerator"; }
            case HitData.HitType.Fall: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:473", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Fall damage\" (line 473) - inputs (type={type})"); return "Fall damage"; }
            case HitData.HitType.Self: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:474", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Self-inflicted damage\" (line 474) - inputs (type={type})"); return "Self-inflicted damage"; }
            case HitData.HitType.Tree: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:475", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Falling tree\" (line 475) - inputs (type={type})"); return "Falling tree"; }
            case HitData.HitType.Cart: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:476", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Cart\" (line 476) - inputs (type={type})"); return "Cart"; }
            case HitData.HitType.Boat: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:477", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Boat\" (line 477) - inputs (type={type})"); return "Boat"; }
            case HitData.HitType.Structural: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:478", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Collapsing structure\" (line 478) - inputs (type={type})"); return "Collapsing structure"; }
            case HitData.HitType.Stalagtite: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:479", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Falling stalactite\" (line 479) - inputs (type={type})"); return "Falling stalactite"; }
            case HitData.HitType.DrawBridge: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:480", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Drawbridge\" (line 480) - inputs (type={type})"); return "Drawbridge"; }
            case HitData.HitType.Turret: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:481", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Turret\" (line 481) - inputs (type={type})"); return "Turret"; }
            case HitData.HitType.Catapult: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:482", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Catapult\" (line 482) - inputs (type={type})"); return "Catapult"; }
            case HitData.HitType.Impact: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:483", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns \"Impact damage\" (line 483) - inputs (type={type})"); return "Impact damage"; }
            default: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.EnvironmentalCauseName:484", 2d, $"DeathCauseNames.EnvironmentalCauseName: returns null (line 484) - inputs (type={type})"); return null; }
        }
    }

    /// <summary>
    /// Short lower-case phrase for an environmental hit type; fills {Cause} in the environmental quotes
    /// ("...one of Valheim's many creative ways to die, {Cause}.").
    /// </summary>
    internal static string DescribeCause(HitData.HitType type)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause", 2d, $"DeathCauseNames.DescribeCause(type={type})");
        switch (type)
        {
            case HitData.HitType.Burning: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:497", 2d, $"DeathCauseNames.DescribeCause: returns \"burning\" (line 497) - inputs (type={type})"); return "burning"; }
            case HitData.HitType.Freezing: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:498", 2d, $"DeathCauseNames.DescribeCause: returns \"freezing\" (line 498) - inputs (type={type})"); return "freezing"; }
            case HitData.HitType.Poisoned: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:499", 2d, $"DeathCauseNames.DescribeCause: returns \"poisoning\" (line 499) - inputs (type={type})"); return "poisoning"; }
            case HitData.HitType.Smoke: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:500", 2d, $"DeathCauseNames.DescribeCause: returns \"smoke inhalation\" (line 500) - inputs (type={type})"); return "smoke inhalation"; }
            case HitData.HitType.EdgeOfWorld: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:501", 2d, $"DeathCauseNames.DescribeCause: returns \"the edge of the world\" (line 501) - inputs (type={type})"); return "the edge of the world"; }
            case HitData.HitType.CinderFire: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:502", 2d, $"DeathCauseNames.DescribeCause: returns \"cinder fire\" (line 502) - inputs (type={type})"); return "cinder fire"; }
            case HitData.HitType.AshlandsLava: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:503", 2d, $"DeathCauseNames.DescribeCause: returns \"taking a dip in lava\" (line 503) - inputs (type={type})"); return "taking a dip in lava"; }
            case HitData.HitType.Incinerator: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:504", 2d, $"DeathCauseNames.DescribeCause: returns \"getting incinerated\" (line 504) - inputs (type={type})"); return "getting incinerated"; }
            case HitData.HitType.Fall: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:505", 2d, $"DeathCauseNames.DescribeCause: returns \"falling\" (line 505) - inputs (type={type})"); return "falling"; }
            case HitData.HitType.Self: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:506", 2d, $"DeathCauseNames.DescribeCause: returns \"self-inflicted damage\" (line 506) - inputs (type={type})"); return "self-inflicted damage"; }
            default: { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.DescribeCause:507", 2d, $"DeathCauseNames.DescribeCause: returns \"the elements\" (line 507) - inputs (type={type})"); return "the elements"; }
        }
    }

    internal static string SanitizePlainText(string value)
    {
        if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.SanitizePlainText", 2d, $"DeathCauseNames.SanitizePlainText(value={value})");
        if (string.IsNullOrWhiteSpace(value))
            { if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.SanitizePlainText:515", 2d, $"DeathCauseNames.SanitizePlainText: returns \"Unknown\" (line 515) - inputs (value={value})"); return "Unknown"; }

        string s = value.Replace("\r", " ").Replace("\n", " ").Trim();
        if (s.Length > 120)
            s = s.Substring(0, 119) + "…";
        { var returnedAt520 = s; if (RuleLog.IsOn()) ModLog.Every("DeathCauseNames.SanitizePlainText:520", 2d, $"DeathCauseNames.SanitizePlainText: returns {returnedAt520} (line 520)"); return returnedAt520; }
    }
}
