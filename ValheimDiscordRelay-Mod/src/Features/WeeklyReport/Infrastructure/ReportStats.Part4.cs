// ReportStats.Part4.cs - more members of ReportStats (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportStats
{
    /// <summary>
    ///     Strips rich-text tags, the zero-width space the mod itself inserts into "@everyone", and surrounding blanks.
    ///     Returns null for an empty name.
    /// </summary>
    internal static string NormalizeName(string raw)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossFight.NormalizeName", 2d, $"BossFight.NormalizeName(raw={raw})");
        }

        string name = BossCatalog.StripTags(raw).Replace("\u200b", string.Empty).Trim();
        if (name.Length == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossFight.NormalizeName:332", 2d,
                    $"BossFight.NormalizeName: returns null (line 332) - inputs (raw={raw})");
            }

            return null;
        }

        if (name.Length > ReportProtocol.MaxNameChars)
        {
            name = name.Substring(0, ReportProtocol.MaxNameChars);
        }

        {
            string normalizeName = name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossFight.NormalizeName:337", 2d,
                    $"BossFight.NormalizeName: returns {normalizeName} (line 337)");
            }

            return normalizeName;
        }
    }

    /// <summary>
    ///     The English name of a creature (or an environmental cause) for the rankings: capped, tag-free and never
    ///     empty.
    /// </summary>
    /// <param name="name">English text, a name key ("$enemy_..."), a prefab name ("Greydwarf_Elite"), or empty.</param>
    /// <param name="prefab">
    ///     The prefab name, used when the name is empty or a key this game cannot resolve; may be null.
    /// </param>
    /// <param name="fallback">What to return when there is nothing to name (may be null).</param>
    private static string CreatureLabel(string name, string prefab, string fallback)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossFight.CreatureLabel", 2d,
                $"BossFight.CreatureLabel(name={name}, prefab={prefab}, fallback={fallback})");
        }

        string source = string.IsNullOrWhiteSpace(name) ? prefab : name;
        string label = NormalizeName(EnglishNames.CreatureToEnglish(source, prefab));
        {
            string creatureLabel = label == null ? fallback : BossCatalog.CapitalizeFirst(label);
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossFight.CreatureLabel:351", 2d,
                    $"BossFight.CreatureLabel: returns {creatureLabel} (line 351)");
            }

            return creatureLabel;
        }
    }

    private static void AddCount(Dictionary<string, int> counts, string key, int amount)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossFight.AddCount", 2d, $"BossFight.AddCount(counts={counts}, key={key}, amount={amount})");
        }

        int count;
        counts.TryGetValue(key, out count);
        counts[key] = count + amount;
    }

    /// <summary>Returns the player's row, creating it if there is room. Caller must hold Sync.</summary>
    private static ReportPlayer GetOrAddLocked(string cleanName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("BossFight.GetOrAddLocked", 2d, $"BossFight.GetOrAddLocked(cleanName={cleanName})");
        }

        ReportPlayer player;
        if (Players.TryGetValue(cleanName, out player))
        {
            ReportPlayer getOrAddLocked = player;
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossFight.GetOrAddLocked:368", 2d,
                    $"BossFight.GetOrAddLocked: returns {getOrAddLocked} (line 368)");
            }

            return getOrAddLocked;
        }

        if (Players.Count >= MaxPlayers)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossFight.GetOrAddLocked:371", 2d,
                    $"BossFight.GetOrAddLocked: returns null (line 371) - inputs (cleanName={cleanName})");
            }

            return null;
        }

        player = new ReportPlayer { Name = cleanName };
        Players[cleanName] = player;
        {
            ReportPlayer getOrAddLockedResult = player;
            if (RuleLog.IsOn())
            {
                ModLog.Every("BossFight.GetOrAddLocked:375", 2d,
                    $"BossFight.GetOrAddLocked: returns {getOrAddLockedResult} (line 375)");
            }

            return getOrAddLockedResult;
        }
    }
}
