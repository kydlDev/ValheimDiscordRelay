// BossCatalog.cs - Static presentation data for one boss

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.BossDeath.Domain;

/// <summary>
///     Static presentation data for one boss.
/// </summary>
internal sealed class BossInfo
{
    private const double LogSeconds = 2d;

    /// <summary>Used both as the webhook avatar and as the embed thumbnail.</summary>
    internal readonly string AvatarUrl;

    internal readonly string DisplayName;

    /// <summary>Large image shown below the embed description.</summary>
    internal readonly string PhotoUrl;

    internal readonly string Prefab;

    internal BossInfo(string prefab, string displayName, string avatar, string photo)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossInfo.BossInfo", LogSeconds,
                $"BossInfo.BossInfo(prefab={prefab}, displayName={displayName}, avatar={avatar}, photo={photo})");
        }

        Prefab = prefab;
        DisplayName = displayName;
        AvatarUrl = avatar;
        PhotoUrl = photo;
    }
}

/// <summary>
///     Lookup of the known bosses by Valheim prefab name (locale-independent), and text helpers shared by the client
///     and the server for boss announcements.
/// </summary>
internal static partial class BossCatalog
{
    private const string CenterPhotoOptions = "&w=800&h=600&fit=contain&cbg=00000000&output=png";

    private const string FightKeyPrefix = "fight:";
    private static readonly Regex AnyTag = new("<[^>]*>", RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, BossInfo> ByPrefab = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Discord embeds have no image alignment: a large image is drawn left-aligned, and only fills the width (so
    ///     looks centred) when its own canvas is wide. This way the picture is served through the wsrv.nl image proxy,
    ///     which letterboxes it onto a transparent 4:3 canvas with the boss photo in the middle. Set to false to use
    ///     the original image URL directly.
    /// </summary>
    private static readonly bool CenterPhoto = true;

    /// <summary>
    ///     Bosses that fight in several phases, each phase being its own prefab and its own object that dies when the
    ///     phase ends. Only the death of the final phase is a real boss kill. Key: prefab-name prefix shared by all
    ///     phases; value: the prefab of the final phase.
    /// </summary>
    private static readonly Dictionary<string, string> MultiPhaseBosses = new(StringComparer.OrdinalIgnoreCase)
    {
        { "FrozenKing", "FrozenKing_p3" }
    };

    static BossCatalog()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"BossCatalog.BossCatalog: filling the catalog on thread {Thread.CurrentThread.ManagedThreadId}");
        }

        Add("Eikthyr", "Eikthyr",
            "https://valheim.weirdgloop.org/images/Boss1Eikthyr_unlocked.jpg?44822",
            "https://www.valheim.tools/renders/creatures/Eikthyr.png");

        Add("gd_king", "The Elder",
            "https://valheim.weirdgloop.org/images/Boss2Elder_unlocked.jpg?9180f",
            "https://www.valheim.tools/renders/creatures/gd_king.png");

        Add("Bonemass", "Bonemass",
            "https://valheim.weirdgloop.org/images/Boss3Bonemass_unlocked.jpg?44822",
            "https://www.valheim.tools/renders/creatures/Bonemass.png");

        Add("Dragon", "Moder",
            "https://valheim.weirdgloop.org/images/Boss4Moder_unlocked.jpg?44822",
            "https://www.valheim.tools/renders/creatures/Dragon.png");

        Add("GoblinKing", "Yagluth",
            "https://valheim.weirdgloop.org/images/Boss5Yagluth_unlocked.jpg?9180f",
            "https://www.valheim.tools/renders/creatures/GoblinKing.png");

        Add("SeekerQueen", "The Queen",
            "https://valheim.weirdgloop.org/images/Boss6Queen_unlocked.jpg?9180f",
            "https://www.valheim.tools/renders/creatures/SeekerQueen.png");

        Add("Fader", "Fader",
            "https://valheim.weirdgloop.org/images/Boss7Fader_unlocked.jpg?9180f",
            "https://www.valheim.tools/renders/creatures/Fader.png");

        // Kall fights in three phases; only the death of the final phase (FrozenKing_p3) is announced (see
        // MultiPhaseBosses below).
        Add("FrozenKing_p3", "Kall Fimbulbringer",
            "https://valheim.weirdgloop.org/images/Boss8FrozenKing_unlocked.jpg?9180f",
            "https://www.valheim.tools/renders/creatures/FrozenKing.png");
    }

    private static void Add(string prefab, string displayName, string avatar, string photo)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.Add", LogSeconds,
                $"BossCatalog.Add(prefab={prefab}, displayName={displayName}, avatar={avatar}, photo={photo})");
        }

        ByPrefab[prefab] = new BossInfo(prefab, displayName, avatar, photo);
    }

    /// <summary>
    ///     Returns the URL to put in the embed's large image so the boss appears centred.
    /// </summary>
    /// <param name="photo">The boss's original render URL.</param>
    internal static string CenteredPhoto(string photo)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.CenteredPhoto", LogSeconds,
                $"BossCatalog.CenteredPhoto(photo={photo})");
        }

        if (!CenterPhoto || string.IsNullOrEmpty(photo))
        {
            string centeredPhotoUrl = photo;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.CenteredPhoto:105", LogSeconds,
                    $"BossCatalog.CenteredPhoto: returns {centeredPhotoUrl} (line 105)");
            }

            return centeredPhotoUrl;
        }

        return "https://wsrv.nl/?url=" + Uri.EscapeDataString(photo) + CenterPhotoOptions;
    }

    /// <summary>
    ///     The key that identifies ONE boss for the weekly report's per-boss numbers (players it killed, highest hit it
    ///     received): the boss object's own key, so a boss that is fought again after a wipe is still the same boss. A
    ///     multi-phase boss (Kall Fimbulbringer) is a different object in every phase, so its object key cannot tie the
    ///     phases together. All phases share one key per boss type instead ("fight:frozenking"); the numbers collected
    ///     under it are handed to the boss kill when the final phase dies, and the key is free again after that.
    /// </summary>
    /// <param name="prefab">
    ///     The boss's prefab name (may carry "(Clone)"); may be null when only the object key is known.
    /// </param>
    /// <param name="objectKey">The key of the boss object (BossAnnouncer.MakeKey).</param>
    internal static string InstanceKey(string prefab, string objectKey)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.InstanceKey", LogSeconds,
                $"BossCatalog.InstanceKey(prefab={prefab}, objectKey={objectKey})");
        }

        string family = PhaseFamilyOfPrefab(prefab);
        {
            string instanceKey = family == null ? objectKey : FightKeyPrefix + family.ToLowerInvariant();
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.InstanceKey:134", LogSeconds,
                    $"BossCatalog.InstanceKey: returns {instanceKey} (line 134)");
            }

            return instanceKey;
        }
    }

    /// <summary>
    ///     Same as <see cref="InstanceKey(string,string)" /> for the final kill, where the server knows the boss's
    ///     display name ("Kall Fimbulbringer") and not the prefab.
    /// </summary>
    internal static string InstanceKeyForName(string bossDisplayName, string objectKey)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.InstanceKeyForName", LogSeconds,
                $"BossCatalog.InstanceKeyForName(bossDisplayName={bossDisplayName}, objectKey={objectKey})");
        }

        string name = StripTags(bossDisplayName);
        if (name.Length == 0)
        {
            string instanceKeyForName = objectKey;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.InstanceKeyForName:146", LogSeconds,
                    $"BossCatalog.InstanceKeyForName: returns {instanceKeyForName} (line 146)");
            }

            return instanceKeyForName;
        }

        foreach (KeyValuePair<string, string> boss in MultiPhaseBosses)
        {
            BossInfo info;
            if (ByPrefab.TryGetValue(boss.Value, out info) &&
                string.Equals(info.DisplayName, name, StringComparison.OrdinalIgnoreCase))
            {
                string instanceKeyForNameResult = FightKeyPrefix + boss.Key.ToLowerInvariant();
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("BossCatalog.InstanceKeyForName:153", LogSeconds,
                        $"BossCatalog.InstanceKeyForName: returns {instanceKeyForNameResult} (line 153)");
                }

                return instanceKeyForNameResult;
            }
        }

        {
            string instanceKeyForNameValue = objectKey;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.InstanceKeyForName:156", LogSeconds,
                    $"BossCatalog.InstanceKeyForName: returns {instanceKeyForNameValue} (line 156)");
            }

            return instanceKeyForNameValue;
        }
    }

    private static string PhaseFamilyOfPrefab(string prefab)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.PhaseFamilyOfPrefab", LogSeconds,
                $"BossCatalog.PhaseFamilyOfPrefab(prefab={prefab})");
        }

        if (string.IsNullOrWhiteSpace(prefab))
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.PhaseFamilyOfPrefab:165", LogSeconds,
                    $"BossCatalog.PhaseFamilyOfPrefab: returns null (line 165) - inputs (prefab={prefab})");
            }

            return null;
        }

        string name = CleanPrefabName(prefab);
        foreach (string prefix in MultiPhaseBosses.Keys)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string phaseFamilyOfPrefab = prefix;
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("BossCatalog.PhaseFamilyOfPrefab:171", LogSeconds,
                        $"BossCatalog.PhaseFamilyOfPrefab: returns {phaseFamilyOfPrefab} (line 171)");
                }

                return phaseFamilyOfPrefab;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.PhaseFamilyOfPrefab:174", LogSeconds,
                    $"BossCatalog.PhaseFamilyOfPrefab: returns null (line 174) - inputs (prefab={prefab})");
            }

            return null;
        }
    }

    /// <summary>
    ///     True if the prefab is a phase of a multi-phase boss that is NOT the last one (e.g. FrozenKing_p1 / _p2), so
    ///     its death must not be announced.
    /// </summary>
    internal static bool IsIntermediatePhase(string prefab)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.IsIntermediatePhase", LogSeconds,
                $"BossCatalog.IsIntermediatePhase(prefab={prefab})");
        }

        if (string.IsNullOrWhiteSpace(prefab))
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.IsIntermediatePhase:185", LogSeconds,
                    $"BossCatalog.IsIntermediatePhase: returns false (line 185) - inputs (prefab={prefab})");
            }

            return false;
        }

        string name = CleanPrefabName(prefab);
        foreach (KeyValuePair<string, string> boss in MultiPhaseBosses)
        {
            if (name.StartsWith(boss.Key, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(name, boss.Value, StringComparison.OrdinalIgnoreCase))
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("BossCatalog.IsIntermediatePhase:192", LogSeconds,
                        $"BossCatalog.IsIntermediatePhase: returns true (line 192) - inputs (prefab={prefab})");
                }

                return true;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.IsIntermediatePhase:195", LogSeconds,
                    $"BossCatalog.IsIntermediatePhase: returns false (line 195) - inputs (prefab={prefab})");
            }

            return false;
        }
    }

    /// <summary>
    ///     True if both prefabs are phases of the same multi-phase boss (used to merge the damage of all phases).
    /// </summary>
    internal static bool IsSamePhaseFamily(string prefabA, string prefabB)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.IsSamePhaseFamily", LogSeconds,
                $"BossCatalog.IsSamePhaseFamily(prefabA={prefabA}, prefabB={prefabB})");
        }

        // Stryker disable once Logical : a blank prefab cleans to "" which matches no phase family, so && and || both
        // return false (equivalent mutant)
        if (string.IsNullOrWhiteSpace(prefabA) || string.IsNullOrWhiteSpace(prefabB))
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.IsSamePhaseFamily:206", LogSeconds,
                    $"BossCatalog.IsSamePhaseFamily: returns false (line 206) - inputs (prefabA={prefabA}, " +
                    $"prefabB={prefabB})");
            }

            return false;
        }

        string a = CleanPrefabName(prefabA);
        string b = CleanPrefabName(prefabB);
        foreach (string prefix in MultiPhaseBosses.Keys)
        {
            if (a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                b.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("BossCatalog.IsSamePhaseFamily:214", LogSeconds,
                        $"BossCatalog.IsSamePhaseFamily: returns true (line 214) - inputs (prefabA={prefabA}, " +
                        $"prefabB={prefabB})");
                }

                return true;
            }
        }

        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.IsSamePhaseFamily:217", LogSeconds,
                    $"BossCatalog.IsSamePhaseFamily: returns false (line 217) - inputs (prefabA={prefabA}, " +
                    $"prefabB={prefabB})");
            }

            return false;
        }
    }

    internal static bool TryGet(string prefab, out BossInfo info)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.TryGet", LogSeconds, $"BossCatalog.TryGet(prefab={prefab})");
        }

        info = null;
        if (string.IsNullOrWhiteSpace(prefab))
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.TryGet:225", LogSeconds,
                    $"BossCatalog.TryGet: returns false (line 225) - inputs (prefab={prefab})");
            }

            return false;
        }

        {
            bool getValue = ByPrefab.TryGetValue(CleanPrefabName(prefab), out info);
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.TryGet:227", LogSeconds, $"BossCatalog.TryGet: returns {getValue} (line " +
                                                                    $"227)");
            }

            return getValue;
        }
    }

    /// <summary>
    ///     Removes Unity's "(Clone)" suffix from an instantiated object's name.
    /// </summary>
    internal static string CleanPrefabName(string name)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("BossCatalog.CleanPrefabName", LogSeconds, $"BossCatalog.CleanPrefabName(name={name})");
        }

        if (string.IsNullOrEmpty(name))
        {
            string cleanPrefabName = string.Empty;
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.CleanPrefabName:237", LogSeconds,
                    $"BossCatalog.CleanPrefabName: returns {cleanPrefabName} (line 237)");
            }

            return cleanPrefabName;
        }

        int index = name.IndexOf("(Clone)", StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            name = name.Substring(0, index);
        }

        {
            string trim = name.Trim();
            if (RuleLog.IsOn())
            {
                RuleLog.Every("BossCatalog.CleanPrefabName:243", LogSeconds,
                    $"BossCatalog.CleanPrefabName: returns {trim} (line 243)");
            }

            return trim;
        }
    }
}
