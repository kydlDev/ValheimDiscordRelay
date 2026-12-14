// DeathQuotes.Part2.cs - more members of DeathQuotes (class split: no class over 500 lines)

using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class DeathQuotes
{
    private const double Number2 = 2d;

    private static string Fill(string template, string player, AttackerInfo attacker, string cause, bool discord)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Fill", Number2,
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
                        ModLog.Every("DeathQuotes.Fill:320", Number2, $"DeathQuotes.Fill: returns {fill} (line 320)");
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
                        ModLog.Every("DeathQuotes.Fill:327", Number2,
                            $"DeathQuotes.Fill: returns {fillResult} (line 327)");
                    }

                    return fillResult;
                }
                case "star":
                {
                    string fillValue = discord ? "\u2B50" : "star";
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathQuotes.Fill:329", Number2,
                            $"DeathQuotes.Fill: returns {fillValue} (line 329)");
                    }

                    return fillValue;
                }
                default:
                {
                    string fill2 = string.IsNullOrWhiteSpace(cause) ? "the elements" : cause;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("DeathQuotes.Fill:331", Number2, $"DeathQuotes.Fill: returns {fill2} (line 331)");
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
            ModLog.Every("DeathQuotes.IsColoredBoss", Number2, $"DeathQuotes.IsColoredBoss(attacker={attacker})");
        }

        {
            bool isColoredBoss = attacker != null && attacker.IsBoss && attacker.HasColorTag;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.IsColoredBoss:342", Number2,
                    $"DeathQuotes.IsColoredBoss: returns {isColoredBoss} (line 342)");
            }

            return isColoredBoss;
        }
    }

    private static string CreatureName(AttackerInfo attacker, bool sentenceStart)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.CreatureName", Number2,
                $"DeathQuotes.CreatureName(attacker={attacker}, sentenceStart={sentenceStart})");
        }

        if (attacker == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:349", Number2,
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
                ModLog.Every("DeathQuotes.CreatureName:353", Number2,
                    $"DeathQuotes.CreatureName: returns {creatureName} (line 353)");
            }

            return creatureName;
        }

        if (!sentenceStart)
        {
            string creatureNameResult = attacker.Name.ToLowerInvariant();
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:356", Number2,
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
                ModLog.Every("DeathQuotes.CreatureName:359", Number2,
                    $"DeathQuotes.CreatureName: returns {creatureNameValue} (line 359)");
            }

            return creatureNameValue;
        }
    }

    private static string Level(AttackerInfo attacker, bool discord)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Level", Number2, $"DeathQuotes.Level(attacker={attacker}, discord={discord})");
        }

        if (attacker == null || attacker.StarCount <= 0)
        {
            string levelResult = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.Level:366", Number2, $"DeathQuotes.Level: returns {levelResult} (line 366)");
            }

            return levelResult;
        }

        if (discord)
        {
            string levelValue = " " + attacker.BuildStars("\u2B50");
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.Level:369", Number2, $"DeathQuotes.Level: returns {levelValue} (line 369)");
            }

            return levelValue;
        }

        int stars = attacker.StarCount;
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Level:372", Number2,
                $"DeathQuotes.Level: returns the star text for {stars} star(s)");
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
            ModLog.Every("DeathQuotes.StartsSentence", Number2,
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
                ModLog.Every("DeathQuotes.StartsSentence:385", Number2,
                    $"DeathQuotes.StartsSentence: returns {startsSentence} (line 385)");
            }

            return startsSentence;
        }
    }
}
