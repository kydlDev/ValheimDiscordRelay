// DeathQuotes.Part2.cs - more members of DeathQuotes (class split: no class over 500 lines)

using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;

internal static partial class DeathQuotes
{
    private const double LogSeconds = 2d;

    private static string Fill(string template, string player, AttackerInfo attacker, string cause, bool discord)
    {
        string filled = Token.Replace(template, match => ValueOf(match.Groups[1].Value, player, attacker, cause,
            StartsSentence(template, match.Index), discord));
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Fill", LogSeconds,
                $"DeathQuotes.Fill: template={template}, discord={discord}: returns {filled}");
        }

        return filled;
    }

    /// <summary>Expected outcome: the text for one placeholder of a quote.</summary>
    private static string ValueOf(string token, string player, AttackerInfo attacker, string cause,
        bool startsSentence, bool discord)
    {
        string value;
        switch (token)
        {
            case "Player.name":
                value = player;
                break;
            case "Creature.name":
                value = ColoredName(attacker, startsSentence, discord);
                break;
            case "level":
                value = Level(attacker, discord);
                break;
            case "star":
                value = discord ? "\u2B50" : "star";
                break;
            default:
                value = string.IsNullOrWhiteSpace(cause) ? "the elements" : cause;
                break;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.ValueOf", LogSeconds, $"DeathQuotes.ValueOf: token={token}: returns {value}");
        }

        return value;
    }

    private static string ColoredName(AttackerInfo attacker, bool startsSentence, bool discord)
    {
        string name = CreatureName(attacker, startsSentence);
        if (discord && IsColoredBoss(attacker))
        {
            name = DeathMessageBuilder.AnsiColorStart + name + DeathMessageBuilder.AnsiReset;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.ColoredName", LogSeconds, $"DeathQuotes.ColoredName: returns {name}");
        }

        return name;
    }

    /// <summary>
    ///     True for a boss whose game name carries a colour; Discord shows its name in that colour inside an ansi code
    ///     block.
    /// </summary>
    private static bool IsColoredBoss(AttackerInfo attacker)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.IsColoredBoss", LogSeconds, $"DeathQuotes.IsColoredBoss(attacker={attacker})");
        }

        {
            bool isColoredBoss = attacker != null && attacker.IsBoss && attacker.HasColorTag;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.IsColoredBoss:342", LogSeconds,
                    $"DeathQuotes.IsColoredBoss: returns {isColoredBoss} (line 342)");
            }

            return isColoredBoss;
        }
    }

    private static string CreatureName(AttackerInfo attacker, bool sentenceStart)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.CreatureName", LogSeconds,
                $"DeathQuotes.CreatureName(attacker={attacker}, sentenceStart={sentenceStart})");
        }

        if (attacker == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:349", LogSeconds,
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
                ModLog.Every("DeathQuotes.CreatureName:353", LogSeconds,
                    $"DeathQuotes.CreatureName: returns {creatureName} (line 353)");
            }

            return creatureName;
        }

        if (!sentenceStart)
        {
            string creatureNameResult = attacker.Name.ToLowerInvariant();
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.CreatureName:356", LogSeconds,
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
                ModLog.Every("DeathQuotes.CreatureName:359", LogSeconds,
                    $"DeathQuotes.CreatureName: returns {creatureNameValue} (line 359)");
            }

            return creatureNameValue;
        }
    }

    private static string Level(AttackerInfo attacker, bool discord)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Level", LogSeconds, $"DeathQuotes.Level(attacker={attacker}, discord={discord})");
        }

        if (attacker == null || attacker.StarCount <= 0)
        {
            string levelResult = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.Level:366", LogSeconds, $"DeathQuotes.Level: returns {levelResult} (line " +
                                                                  $"366)");
            }

            return levelResult;
        }

        if (discord)
        {
            string levelValue = " " + attacker.BuildStars("\u2B50");
            if (RuleLog.IsOn())
            {
                ModLog.Every("DeathQuotes.Level:369", LogSeconds, $"DeathQuotes.Level: returns {levelValue} (line " +
                                                                  $"369)");
            }

            return levelValue;
        }

        int stars = attacker.StarCount;
        if (RuleLog.IsOn())
        {
            ModLog.Every("DeathQuotes.Level:372", LogSeconds,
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
            ModLog.Every("DeathQuotes.StartsSentence", LogSeconds,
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
                ModLog.Every("DeathQuotes.StartsSentence:385", LogSeconds,
                    $"DeathQuotes.StartsSentence: returns {startsSentence} (line 385)");
            }

            return startsSentence;
        }
    }
}
