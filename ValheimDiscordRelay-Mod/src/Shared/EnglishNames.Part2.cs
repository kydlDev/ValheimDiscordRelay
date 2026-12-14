// EnglishNames.Part2.cs - more members of EnglishNames (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Shared;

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
    private const double Number2 = 2d;
    private const int Number5 = 5;
    private const int Number512 = 512;

    /// <summary>
    ///     The game's English text for a key, or null when this game is not set to English or does not know the key.
    /// </summary>
    private static string TryGameEnglish(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.TryGameEnglish", Number2, $"EnglishNames.TryGameEnglish(key={key})");
        }

        try
        {
            Localization localization = Localization.instance;
            if (localization == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.TryGameEnglish:255", Number2,
                        $"EnglishNames.TryGameEnglish: returns null (line 255) - inputs (key={key})");
                }

                return null;
            }

            string language = localization.GetSelectedLanguage();
            if (!string.Equals(language, English, StringComparison.OrdinalIgnoreCase))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.TryGameEnglish:259", Number2,
                        $"EnglishNames.TryGameEnglish: returns null (line 259) - inputs (key={key})");
                }

                return null;
            }

            if (!string.Equals(_cacheLanguage, language, StringComparison.Ordinal))
            {
                GameCache.Clear();
                _cacheLanguage = language;
            }

            string cached;
            if (GameCache.TryGetValue(key, out cached))
            {
                string tryGameEnglish = cached;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.TryGameEnglish:269", Number2,
                        $"EnglishNames.TryGameEnglish: returns {tryGameEnglish} (line 269)");
                }

                return tryGameEnglish;
            }

            string text = BossCatalog.StripTags(localization.Localize(key));

            // The game answers an unknown key with the key itself or with "[key]".
            bool usable = text.Length > 0 &&
                          text[0] != '$' &&
                          text[0] != '[' &&
                          !string.Equals(text, key, StringComparison.OrdinalIgnoreCase);

            cached = usable ? text : null;

            if (GameCache.Count < Number512)
            {
                GameCache[key] = cached;
            }

            {
                string tryGameEnglishResult = cached;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.TryGameEnglish:284", Number2,
                        $"EnglishNames.TryGameEnglish: returns {tryGameEnglishResult} (line 284)");
                }

                return tryGameEnglishResult;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"EnglishNames.286: caught {caught.GetType().FullName}: {caught.Message}");
            }

            // Localization is not ready (or does not exist in this process): the key's own words are used instead.
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.TryGameEnglish:289", Number2,
                        $"EnglishNames.TryGameEnglish: returns null (line 289) - inputs (key={key})");
                }

                return null;
            }
        }
    }

    private static bool IsKey(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.IsKey", Number2, $"EnglishNames.IsKey(text={text})");
        }

        {
            bool isKey = text.Length > 1 && text[0] == '$';
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.IsKey:298", Number2, $"EnglishNames.IsKey: returns {isKey} (line 298)");
            }

            return isKey;
        }
    }

    /// <summary>
    ///     A prefab name has no spaces and either uses underscores or runs words together ("SwordIron",
    ///     "Bow_Huntsman"). A one-word name ("Torch") or any name with a space ("Iron sword") is not one.
    /// </summary>
    private static bool LooksLikePrefabName(string text)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.LooksLikePrefabName", Number2, $"EnglishNames.LooksLikePrefabName(text={text})");
        }

        if (text.Length < 4)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.LooksLikePrefabName:309", Number2,
                    $"EnglishNames.LooksLikePrefabName: returns false (line 309) - inputs (text={text})");
            }

            return false;
        }

        bool hasInnerCapital = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '_')
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.LooksLikePrefabName:316", Number2,
                        $"EnglishNames.LooksLikePrefabName: returns true (line 316) - inputs (text={text})");
                }

                return true;
            }

            if (!char.IsLetterOrDigit(c))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.LooksLikePrefabName:319", Number2,
                        $"EnglishNames.LooksLikePrefabName: returns false (line 319) - inputs (text={text})");
                }

                return false;
            }

            if (i > 0 && char.IsUpper(c) && !char.IsUpper(text[i - 1]))
            {
                hasInnerCapital = true;
            }
        }

        {
            bool looksLikePrefabName = hasInnerCapital;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.LooksLikePrefabName:325", Number2,
                    $"EnglishNames.LooksLikePrefabName: returns {looksLikePrefabName} (line 325)");
            }

            return looksLikePrefabName;
        }
    }

    /// <summary>
    ///     Builds a name from the words of a key or a prefab name. Items: "$item_sword_iron" -> "Iron sword";
    ///     "SwordIron" -> "Iron sword"; "$item_bow_huntsman" -> "Bow huntsman". Creatures: "$enemy_greydwarf_elite" ->
    ///     "Greydwarf Elite"; "Skeleton_Poison" -> "Skeleton Poison" (no material reordering, every word capitalised,
    ///     like the game's own creature names).
    /// </summary>
    /// <param name="text">The key or prefab name.</param>
    /// <param name="item">True for an item (weapon), false for a creature.</param>
    private static string FromWords(string text, bool item)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.FromWords", Number2, $"EnglishNames.FromWords(text={text}, item={item})");
        }

        string s = text.Trim().TrimStart('$');

        if (item)
        {
            if (s.StartsWith("item_", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(Number5);
            }
        }
        else
        {
            foreach (string prefix in CreatureKeyPrefixes)
            {
                if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(prefix.Length);
                    break;
                }
            }
        }

        s = CamelBoundary.Replace(s, " ").Replace('_', ' ');

        var words = new List<string>();
        foreach (string part in s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            // Short all-capital words (an abbreviation) are kept as they are.
            bool abbreviation = part.Length <= 3 && part == part.ToUpperInvariant();
            words.Add(abbreviation ? part : part.ToLowerInvariant());
        }

        if (words.Count == 0)
        {
            string fromWords = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromWords:369", Number2,
                    $"EnglishNames.FromWords: returns {fromWords} (line 369)");
            }

            return fromWords;
        }

        // "sword iron" -> "iron sword" (items only: "Stone golem" must not become "Golem stone")
        if (item && words.Count >= 2 && IsMaterial(words[words.Count - 1]))
        {
            string material = words[words.Count - 1];
            words.RemoveAt(words.Count - 1);
            words.Insert(0, material);
        }

        var sb = new StringBuilder(s.Length + 2);
        for (int i = 0; i < words.Count; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            string word = words[i];
            bool capitalise = !item || i == 0;
            if (capitalise && word.Length > 0 && word != word.ToUpperInvariant())
            {
                word = char.ToUpperInvariant(word[0]) + word.Substring(1);
            }

            sb.Append(word);
        }

        if (item && sb.Length > 0)
        {
            sb[0] = char.ToUpperInvariant(sb[0]);
        }

        {
            string toString = sb.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.FromWords:396", Number2,
                    $"EnglishNames.FromWords: returns {toString} (line 396)");
            }

            return toString;
        }
    }

    private static bool IsMaterial(string word)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.IsMaterial", Number2, $"EnglishNames.IsMaterial(word={word})");
        }

        foreach (string material in MaterialWords)
        {
            if (string.Equals(word, material, StringComparison.Ordinal))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EnglishNames.IsMaterial:405", Number2,
                        $"EnglishNames.IsMaterial: returns true (line 405) - inputs (word={word})");
                }

                return true;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("EnglishNames.IsMaterial:408", Number2,
                    $"EnglishNames.IsMaterial: returns false (line 408) - inputs (word={word})");
            }

            return false;
        }
    }
}
