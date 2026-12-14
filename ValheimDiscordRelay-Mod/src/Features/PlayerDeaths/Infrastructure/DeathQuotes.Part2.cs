// DeathQuotes.Part2.cs - more members of DeathQuotes (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

internal static partial class DeathQuotes
{
    private static string Fill(string template, string player, AttackerInfo attacker, string cause, bool discord)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Fill", 2d,
                $"DeathQuotes.Fill(template={template}, player={player}, attacker={attacker}, cause={cause}, " +
                $"discord={discord})");
        }

        return Token.Replace(template, match =>
        {
            switch (match.Groups[1].Value)
            {
                case "Player.name":
                {
                    string fill = player;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathQuotes.Fill:320", 2d, $"DeathQuotes.Fill: returns {fill} (line 320)");
                    }

                    return fill;
                }
                case "Creature.name":
                    string name = CreatureName(attacker, StartsSentence(template, match.Index));
                    return discord && IsColoredBoss(attacker)
                        ? DeathMessageBuilder.AnsiColorStart + name + DeathMessageBuilder.AnsiReset
                        : name;
                case "level":
                {
                    string fillResult = Level(attacker, discord);
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathQuotes.Fill:327", 2d, $"DeathQuotes.Fill: returns {fillResult} (line 327)");
                    }

                    return fillResult;
                }
                case "star":
                {
                    string fillValue = discord ? "\u2B50" : "star";
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathQuotes.Fill:329", 2d, $"DeathQuotes.Fill: returns {fillValue} (line 329)");
                    }

                    return fillValue;
                }
                default:
                {
                    string fill2 = string.IsNullOrWhiteSpace(cause) ? "the elements" : cause;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathQuotes.Fill:331", 2d, $"DeathQuotes.Fill: returns {fill2} (line 331)");
                    }

                    return fill2;
                }
            }
        });
    }

    /// <summary>
    ///     True for a boss whose game name carries a colour; Discord shows its name in that colour inside an ansi code
    ///     block.
    /// </summary>
    private static bool IsColoredBoss(AttackerInfo attacker)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.IsColoredBoss", 2d, $"DeathQuotes.IsColoredBoss(attacker={attacker})");
        }

        {
            bool isColoredBoss = attacker != null && attacker.IsBoss && attacker.HasColorTag;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.IsColoredBoss:342", 2d,
                    $"DeathQuotes.IsColoredBoss: returns {isColoredBoss} (line 342)");
            }

            return isColoredBoss;
        }
    }

    private static string CreatureName(AttackerInfo attacker, bool sentenceStart)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.CreatureName", 2d,
                $"DeathQuotes.CreatureName(attacker={attacker}, sentenceStart={sentenceStart})");
        }

        if (attacker == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:349", 2d,
                    $"DeathQuotes.CreatureName: returns \"creature\" (line 349) - inputs (attacker={attacker}, " +
                    $"sentenceStart={sentenceStart})");
            }

            return "creature";
        }

        // Only animals are re-cased; other enemies and players keep the name as Valheim shows it.
        if (!attacker.IsAnimal)
        {
            string creatureName = attacker.Name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:353", 2d,
                    $"DeathQuotes.CreatureName: returns {creatureName} (line 353)");
            }

            return creatureName;
        }

        if (!sentenceStart)
        {
            string creatureNameResult = attacker.Name.ToLowerInvariant();
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:356", 2d,
                    $"DeathQuotes.CreatureName: returns {creatureNameResult} (line 356)");
            }

            return creatureNameResult;
        }

        string name = attacker.Name;
        {
            string creatureNameValue = name.Length == 0
                ? name
                : char.ToUpperInvariant(name[0]) + name.Substring(1).ToLowerInvariant();
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:359", 2d,
                    $"DeathQuotes.CreatureName: returns {creatureNameValue} (line 359)");
            }

            return creatureNameValue;
        }
    }

    private static string Level(AttackerInfo attacker, bool discord)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Level", 2d, $"DeathQuotes.Level(attacker={attacker}, discord={discord})");
        }

        if (attacker == null || attacker.StarCount <= 0)
        {
            string levelResult = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.Level:366", 2d, $"DeathQuotes.Level: returns {levelResult} (line 366)");
            }

            return levelResult;
        }

        if (discord)
        {
            string levelValue = " " + attacker.BuildStars("\u2B50");
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.Level:369", 2d, $"DeathQuotes.Level: returns {levelValue} (line 369)");
            }

            return levelValue;
        }

        int stars = attacker.StarCount;
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Level:372", 2d, $"DeathQuotes.Level: returns the star text for {stars} star(s)");
        }

        return " (" + stars + (stars == 1 ? " star)" : " stars)");
    }

    /// <summary>
    ///     True when the token at <paramref name="index" /> opens a sentence (start of the message, or after . ! ?).
    /// </summary>
    private static bool StartsSentence(string template, int index)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.StartsSentence", 2d,
                $"DeathQuotes.StartsSentence(template={template}, index={index})");
        }

        int i = index - 1;
        while (i >= 0 && char.IsWhiteSpace(template[i]))
        {
            i--;
        }

        {
            bool startsSentence = i < 0 || template[i] == '.' || template[i] == '!' || template[i] == '?';
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.StartsSentence:385", 2d,
                    $"DeathQuotes.StartsSentence: returns {startsSentence} (line 385)");
            }

            return startsSentence;
        }
    }
}
