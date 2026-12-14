// ReportTracker.Part3.cs - more members of ReportTracker (class split: no class over 500 lines)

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

internal static partial class ReportTracker
{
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
