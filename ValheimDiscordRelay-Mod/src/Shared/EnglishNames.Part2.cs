// EnglishNames.Part2.cs - more members of EnglishNames (class split: no class over 500 lines)

using System;
using System.Collections.Generic;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;

namespace ValheimDiscordRelay.Shared;

internal static partial class EnglishNames
{
    private const double LogSeconds = 2d;
    private const int ItemPrefixLength = 5;
    private const int MostCached = 512;

    /// <summary>
    ///     The game's English text for a key, or null when this game is not set to English or does not know the key.
    /// </summary>
    private static string TryGameEnglish(string key)
    {
        string result = null;

        try
        {
            Localization localization = Localization.instance;
            if (localization != null)
            {
                string language = localization.GetSelectedLanguage();
                if (string.Equals(language, English, StringComparison.OrdinalIgnoreCase))
                {
                    result = CachedGameText(localization, language, key);
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"EnglishNames.286: caught {caught.GetType().FullName}: {caught.Message}");
            }

            // Localization is not ready (or does not exist in this process): the key's own words are used instead.
            result = null;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.TryGameEnglish", LogSeconds,
                $"EnglishNames.TryGameEnglish: returns {result} (line 284) - key={key}");
        }

        return result;
    }

    private static string CachedGameText(Localization localization, string language, string key)
    {
        if (!string.Equals(_cacheLanguage, language, StringComparison.Ordinal))
        {
            GameCache.Clear();
            _cacheLanguage = language;
        }

        string cached;
        if (!GameCache.TryGetValue(key, out cached))
        {
            string text = BossCatalog.StripTags(localization.Localize(key));

            // The game answers an unknown key with the key itself or with "[key]".
            bool usable = text.Length > 0 &&
                          text[0] != '$' &&
                          text[0] != '[' &&
                          !string.Equals(text, key, StringComparison.OrdinalIgnoreCase);

            cached = usable ? text : null;

            if (GameCache.Count < MostCached)
            {
                GameCache[key] = cached;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.CachedGameText", LogSeconds,
                $"EnglishNames.CachedGameText: returns {cached} (line 269) - key={key}, language={language}");
        }

        return cached;
    }

    private static bool IsKey(string text)
    {
        bool isKey = text.Length > 1 && text[0] == '$';
        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.IsKey", LogSeconds,
                $"EnglishNames.IsKey: returns {isKey} (line 298) - text={text}");
        }

        return isKey;
    }

    /// <summary>
    ///     A prefab name has no spaces and either uses underscores or runs words together ("SwordIron",
    ///     "Bow_Huntsman"). A one-word name ("Torch") or any name with a space ("Iron sword") is not one.
    /// </summary>
    private static bool LooksLikePrefabName(string text)
    {
        bool looksLikePrefabName = text.Length >= 4 && ScanPrefabName(text);

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.LooksLikePrefabName", LogSeconds,
                $"EnglishNames.LooksLikePrefabName: returns {looksLikePrefabName} (line 325) - text={text}");
        }

        return looksLikePrefabName;
    }

    /// <summary>An underscore makes it a prefab name, any other non-letter does not, else inner capitals do.</summary>
    private static bool ScanPrefabName(string text)
    {
        bool hasInnerCapital = false;
        bool? decided = null;

        for (int i = 0; i < text.Length && decided == null; i++)
        {
            char c = text[i];
            if (c == '_')
            {
                decided = true;
            }
            else if (!char.IsLetterOrDigit(c))
            {
                decided = false;
            }
            else if (i > 0 && char.IsUpper(c) && !char.IsUpper(text[i - 1]))
            {
                hasInnerCapital = true;
            }
            else
            {
                // a plain letter or digit decides nothing
            }
        }

        bool scanned = decided ?? hasInnerCapital;

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.ScanPrefabName", LogSeconds,
                $"EnglishNames.ScanPrefabName: returns {scanned} (line 316) - text={text}");
        }

        return scanned;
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
        string s = CamelBoundary.Replace(WithoutKeyPrefix(text.Trim().TrimStart('$'), item), " ").Replace('_', ' ');

        var words = new List<string>();
        foreach (string part in s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            // Short all-capital words (an abbreviation) are kept as they are.
            bool abbreviation = part.Length <= 3 && part == part.ToUpperInvariant();
            words.Add(abbreviation ? part : part.ToLowerInvariant());
        }

        string fromWords = string.Empty;
        if (words.Count > 0)
        {
            // "sword iron" -> "iron sword" (items only: "Stone golem" must not become "Golem stone")
            if (item && words.Count >= 2 && IsMaterial(words[words.Count - 1]))
            {
                string material = words[words.Count - 1];
                words.RemoveAt(words.Count - 1);
                words.Insert(0, material);
            }

            fromWords = JoinWords(words, item, s.Length);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.FromWords", LogSeconds,
                $"EnglishNames.FromWords: returns {fromWords} (line 396) - text={text}, item={item}");
        }

        return fromWords;
    }

    /// <summary>The key without its "item_" (items) or creature prefix.</summary>
    private static string WithoutKeyPrefix(string s, bool item)
    {
        string stripped = s;

        if (item)
        {
            if (s.StartsWith("item_", StringComparison.OrdinalIgnoreCase))
            {
                stripped = s.Substring(ItemPrefixLength);
            }
        }
        else
        {
            foreach (string prefix in CreatureKeyPrefixes)
            {
                if (s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    stripped = s.Substring(prefix.Length);
                    break;
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.WithoutKeyPrefix", LogSeconds,
                $"EnglishNames.WithoutKeyPrefix: returns {stripped} (line 340) - item={item}");
        }

        return stripped;
    }

    private static string JoinWords(List<string> words, bool item, int capacity)
    {
        var sb = new StringBuilder(capacity + 2);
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

        string joined = sb.ToString();

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.JoinWords", LogSeconds,
                $"EnglishNames.JoinWords: returns {joined} (line 380) - words={words.Count}, item={item}");
        }

        return joined;
    }

    private static bool IsMaterial(string word)
    {
        bool found = false;

        foreach (string material in MaterialWords)
        {
            if (string.Equals(word, material, StringComparison.Ordinal))
            {
                found = true;
                break;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("EnglishNames.IsMaterial", LogSeconds,
                $"EnglishNames.IsMaterial: returns {found} (line 405) - word={word}");
        }

        return found;
    }
}
