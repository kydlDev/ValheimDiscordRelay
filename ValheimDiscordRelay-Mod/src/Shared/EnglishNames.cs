// EnglishNames.cs - English display names for the things the weekly report shows (the weapon of a player's ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Shared;

/// <summary>
///     English display names for the things the weekly report shows (the weapon of a player's highest hit). Valheim's
///     item names are localization keys such as "$item_sword_iron", which the game turns into text in the language the
///     player chose. The weekly report is read by the whole server and posted to Discord, so it must not depend on the
///     language of whoever landed the hit, and it must never show a key or a prefab name such as "SwordIron". How a
///     name becomes English, in order:
///     1. The game's own English text. Only used while the game that resolves the name is itself set to English: asking
///     the game for text in another language would not give English, and switching the live game's language to find out
///     would disturb the running UI.
///     2. Otherwise the key is passed on unresolved (see <see cref="FromGame" />), and the server, which is normally
///     English, resolves it with step 1 when it records the hit (see <see cref="ToEnglish" />).
///     3. If no game is in English, a plain English name is built from the key itself: "$item_sword_iron" becomes "Iron
///     sword". Names of weapons that were stored by an earlier version as prefab names ("SwordIron") get the same
///     treatment. Creatures (mobs, the thing that killed a player, the enemy of a highest hit) follow the same idea,
///     see <see cref="CreatureFromGame" /> and <see cref="CreatureToEnglish" />, with one extra step: a small built-in
///     table of the game's own creature names, keyed by prefab name ("Greydwarf_Elite" -> "Greydwarf Brute"), used when
///     no game in the chain can give English text. The table is a fallback; the game's own English text always wins.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class EnglishNames
{
    private const string English = "English";

    /// <summary>Words that end a key ("sword_iron") but start the English name ("Iron sword").</summary>
    private static readonly string[] MaterialWords =
    {
        "wood", "flint", "stone", "bone", "antler", "bronze", "copper", "iron", "silver",
        "blackmetal", "chitin", "crystal", "obsidian", "elderbark", "ancientbark", "flametal"
    };

    /// <summary>Splits "SwordIron" and "THSwordKrom" into words.</summary>
    private static readonly Regex CamelBoundary = new(
        "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", RegexOptions.CultureInvariant);

    // Remembers what the game resolved, so the per-hit weapon lookup stays cheap. Main thread only. Dropped when the
    // game's language changes.
    private static readonly Dictionary<string, string> GameCache = new(StringComparer.Ordinal);
    private static string _cacheLanguage;

    // ---------------------------------------------------------------- creatures

    /// <summary>
    ///     Display names of the vanilla creatures, by prefab name (case-insensitive). Only used when the game cannot
    ///     give English text itself, and only for names that are certain; any creature not listed here gets a name
    ///     built from its key or prefab words instead. Bosses are not listed: <see cref="BossCatalog" /> knows them.
    /// </summary>
    private static readonly Dictionary<string, string> CreatureByPrefab = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Boar", "Boar" },
        { "Boar_piggy", "Piglet" },
        { "Neck", "Neck" },
        { "Greyling", "Greyling" },
        { "Deer", "Deer" },
        { "Greydwarf", "Greydwarf" },
        { "Greydwarf_Elite", "Greydwarf Brute" },
        { "Greydwarf_Shaman", "Greydwarf Shaman" },
        { "Troll", "Troll" },
        { "Skeleton", "Skeleton" },
        { "Skeleton_NoArcher", "Skeleton" },
        { "Skeleton_Poison", "Rancid Remains" },
        { "Ghost", "Ghost" },
        { "Surtling", "Surtling" },
        { "Draugr", "Draugr" },
        { "Draugr_Elite", "Draugr Elite" },
        { "Draugr_Ranged", "Draugr Archer" },
        { "Blob", "Blob" },
        { "BlobElite", "Oozer" },
        { "BlobTar", "Growth" },
        { "Leech", "Leech" },
        { "Wraith", "Wraith" },
        { "Abomination", "Abomination" },
        { "Serpent", "Serpent" },
        { "Wolf", "Wolf" },
        { "Hatchling", "Drake" },
        { "Fenring", "Fenring" },
        { "StoneGolem", "Stone Golem" },
        { "Bat", "Bat" },
        { "Goblin", "Fuling" },
        { "GoblinArcher", "Fuling Archer" },
        { "GoblinBrute", "Fuling Berserker" },
        { "GoblinShaman", "Fuling Shaman" },
        { "Lox", "Lox" },
        { "Deathsquito", "Deathsquito" },
        { "Hare", "Hare" },
        { "Volture", "Vulture" },
        { "Seeker", "Seeker" },
        { "SeekerBrute", "Seeker Soldier" },
        { "SeekerBrood", "Seeker Brood" },
        { "Tick", "Tick" },
        { "Gjall", "Gjall" },
        { "Dverger", "Dverger" },
        { "Charred_Melee", "Charred Warrior" },
        { "Charred_Archer", "Charred Archer" },
        { "Charred_Mage", "Charred Mage" },
        { "Asksvin", "Asksvin" },
        { "Morgen", "Morgen" },
        { "FallenValkyrie", "Fallen Valkyrie" }
    };

    /// <summary>Key prefixes that only say what kind of creature it is ("$enemy_greydwarf" -> "greydwarf").</summary>
    private static readonly string[] CreatureKeyPrefixes = { "enemy_", "animal_", "npc_", "boss_" };

    // ---------------------------------------------------------------- entry points

    /// <summary>
    ///     For the game that measures a hit: the best name it can give right now. Returns English text when this game
    ///     is set to English, otherwise the unresolved key (for the server to finish), or, for a name that is already
    ///     plain text, that text.
    /// </summary>
    /// <param name="sharedName">
    ///     The item's m_shared.m_name (a key like "$item_sword_iron", or plain text for some mods).
    /// </param>
    /// <param name="prefabName">The item's prefab name, used only when the item has no usable name.</param>
    internal static string FromGame(string sharedName, string prefabName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.FromGame", Number2,
                $"EnglishNames.FromGame(sharedName={sharedName}, prefabName={prefabName})");
        }

        string name = BossCatalog.StripTags(sharedName);

        if (name.Length == 0)
        {
            string toEnglish = ToEnglish(prefabName);
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromGame:68", Number2,
                    $"EnglishNames.FromGame: returns {toEnglish} (line 68)");
            }

            return toEnglish;
        }

        if (!IsKey(name))
        {
            string fromGame = name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromGame:71", Number2,
                    $"EnglishNames.FromGame: returns {fromGame} (line 71)");
            }

            return fromGame;
        }

        string english = TryGameEnglish(name);
        {
            string fromGameResult = english ?? name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromGame:74", Number2,
                    $"EnglishNames.FromGame: returns {fromGameResult} (line 74)");
            }

            return fromGameResult;
        }
    }

    /// <summary>
    ///     For the game that records the statistics: whatever arrives or is stored is turned into an English name. A
    ///     key is resolved by this game if it is in English, or built from the key's own words; a prefab name is turned
    ///     into words; any other text is left as it is. Never returns null.
    /// </summary>
    /// <param name="name">A key, a prefab name or an item name.</param>
    internal static string ToEnglish(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.ToEnglish", Number2, $"EnglishNames.ToEnglish(name={name})");
        }

        string text = BossCatalog.StripTags(name);
        if (text.Length == 0)
        {
            string toEnglish = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.ToEnglish:88", Number2,
                    $"EnglishNames.ToEnglish: returns {toEnglish} (line 88)");
            }

            return toEnglish;
        }

        if (IsKey(text))
        {
            string toEnglishResult = TryGameEnglish(text) ?? FromWords(text, true);
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.ToEnglish:91", Number2,
                    $"EnglishNames.ToEnglish: returns {toEnglishResult} (line 91)");
            }

            return toEnglishResult;
        }

        if (LooksLikePrefabName(text))
        {
            string toEnglishValue = FromWords(text, true);
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.ToEnglish:94", Number2,
                    $"EnglishNames.ToEnglish: returns {toEnglishValue} (line 94)");
            }

            return toEnglishValue;
        }

        {
            string toEnglish2 = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.ToEnglish:96", Number2,
                    $"EnglishNames.ToEnglish: returns {toEnglish2} (line 96)");
            }

            return toEnglish2;
        }
    }

    /// <summary>
    ///     For the game that measures a hit or a death: the best name it can give right now for a creature.
    ///     Returns, in order: the game's English text for the creature's name key (when this game is set to English);
    ///     the built-in English name of the prefab; the unresolved key, for the server to finish (see
    ///     <see cref="CreatureToEnglish" />); and for a creature without a key, a name built from its prefab. Plain
    ///     text (some mods name their creatures without a key) is returned as it is. Never returns null.
    /// </summary>
    /// <param name="nameKey">The creature's Character.m_name (a key like "$enemy_greydwarf", or plain text).</param>
    /// <param name="prefabName">The creature's prefab name; "(Clone)" is ignored.</param>
    internal static string CreatureFromGame(string nameKey, string prefabName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.CreatureFromGame", Number2,
                $"EnglishNames.CreatureFromGame(nameKey={nameKey}, prefabName={prefabName})");
        }

        string key = BossCatalog.StripTags(nameKey);
        string prefab = BossCatalog.CleanPrefabName(prefabName);

        if (key.Length == 0)
        {
            string creatureToEnglish = CreatureToEnglish(prefab, null);
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureFromGame:178", Number2,
                    $"EnglishNames.CreatureFromGame: returns {creatureToEnglish} (line 178)");
            }

            return creatureToEnglish;
        }

        if (!IsKey(key))
        {
            string creatureFromGame = key;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureFromGame:181", Number2,
                    $"EnglishNames.CreatureFromGame: returns {creatureFromGame} (line 181)");
            }

            return creatureFromGame;
        }

        string english = TryGameEnglish(key);
        if (english != null)
        {
            string creatureFromGameResult = english;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureFromGame:185", Number2,
                    $"EnglishNames.CreatureFromGame: returns {creatureFromGameResult} (line 185)");
            }

            return creatureFromGameResult;
        }

        string known = FromCreatureTable(prefab);
        {
            string creatureFromGameValue = known ?? key;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureFromGame:188", Number2,
                    $"EnglishNames.CreatureFromGame: returns {creatureFromGameValue} (line 188)");
            }

            return creatureFromGameValue;
        }
    }

    /// <summary>
    ///     For the game that records the statistics: whatever arrives or is stored for a creature (a name key, a prefab
    ///     name such as "Greydwarf_Elite", or a name that already is English) is turned into an English name. Never
    ///     returns null. An English name (anything with a space, or a single plain word) is left as it is.
    /// </summary>
    /// <param name="name">A key, a prefab name or an English name.</param>
    /// <param name="prefabName">
    ///     The creature's prefab name when it is known separately (used only if the name is a key this game cannot
    ///     resolve); may be null.
    /// </param>
    internal static string CreatureToEnglish(string name, string prefabName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.CreatureToEnglish", Number2,
                $"EnglishNames.CreatureToEnglish(name={name}, prefabName={prefabName})");
        }

        string text = BossCatalog.StripTags(BossCatalog.CleanPrefabName(name));
        if (text.Length == 0)
        {
            string creatureToEnglish = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureToEnglish:204", Number2,
                    $"EnglishNames.CreatureToEnglish: returns {creatureToEnglish} (line 204)");
            }

            return creatureToEnglish;
        }

        if (IsKey(text))
        {
            string english = TryGameEnglish(text);
            if (english != null)
            {
                string creatureToEnglishResult = english;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.CreatureToEnglish:210", Number2,
                        $"EnglishNames.CreatureToEnglish: returns {creatureToEnglishResult} (line 210)");
                }

                return creatureToEnglishResult;
            }

            string known = FromCreatureTable(BossCatalog.CleanPrefabName(prefabName));
            {
                string creatureToEnglishValue = known ?? FromWords(text, false);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.CreatureToEnglish:213", Number2,
                        $"EnglishNames.CreatureToEnglish: returns {creatureToEnglishValue} (line 213)");
                }

                return creatureToEnglishValue;
            }
        }

        string fromTable = FromCreatureTable(text);
        if (fromTable != null)
        {
            string creatureToEnglish2 = fromTable;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureToEnglish:218", Number2,
                    $"EnglishNames.CreatureToEnglish: returns {creatureToEnglish2} (line 218)");
            }

            return creatureToEnglish2;
        }

        if (LooksLikePrefabName(text))
        {
            string fromWords = FromWords(text, false);
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureToEnglish:221", Number2,
                    $"EnglishNames.CreatureToEnglish: returns {fromWords} (line 221)");
            }

            return fromWords;
        }

        {
            string creatureToEnglish3 = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.CreatureToEnglish:223", Number2,
                    $"EnglishNames.CreatureToEnglish: returns {creatureToEnglish3} (line 223)");
            }

            return creatureToEnglish3;
        }
    }

    private static string FromCreatureTable(string prefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.FromCreatureTable", Number2, $"EnglishNames.FromCreatureTable(prefab={prefab})");
        }

        if (string.IsNullOrEmpty(prefab))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromCreatureTable:230", Number2,
                    $"EnglishNames.FromCreatureTable: returns null (line 230) - inputs (prefab={prefab})");
            }

            return null;
        }

        string name;
        if (CreatureByPrefab.TryGetValue(prefab, out name))
        {
            string fromCreatureTable = name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromCreatureTable:234", Number2,
                    $"EnglishNames.FromCreatureTable: returns {fromCreatureTable} (line 234)");
            }

            return fromCreatureTable;
        }

        BossInfo boss;
        if (BossCatalog.TryGet(prefab, out boss))
        {
            string fromCreatureTableResult = boss.DisplayName;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromCreatureTable:238", Number2,
                    $"EnglishNames.FromCreatureTable: returns {fromCreatureTableResult} (line 238)");
            }

            return fromCreatureTableResult;
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromCreatureTable:240", Number2,
                    $"EnglishNames.FromCreatureTable: returns null (line 240) - inputs (prefab={prefab})");
            }

            return null;
        }
    }

    // ---------------------------------------------------------------- the game's own English text

    // ---------------------------------------------------------------- building a name from the key's words
}
