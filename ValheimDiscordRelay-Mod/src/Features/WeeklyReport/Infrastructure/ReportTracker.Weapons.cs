// ReportTracker.Weapons.cs - The weapon of the attacking player, as a name for the report: English when this game ...

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class ReportTracker
{
    /// <summary>
    ///     The weapon of the attacking player, as a name for the report: English when this game can say it in English,
    ///     otherwise the item's key, which the server turns into English when it records the hit (see EnglishNames).
    ///     Character.RPC_Damage runs on the game that owns the creature, and the attacker is often another player. The
    ///     equipment of a player is only loaded on that player's own game; on any other game the player's object has no
    ///     weapon in hand, so asking it (GetCurrentWeapon) would always answer "unarmed". For another player the game
    ///     reads what that player's game published in the player's ZDO instead: the items in the right and left hand.
    /// </summary>
    private static string ResolveHitWeapon(HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveHitWeapon", Number2, $"ReportTracker.ResolveHitWeapon(hit={hit})");
        }

        try
        {
            if (hit == null || !hit.HaveAttacker())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportTracker.ResolveHitWeapon:27", Number2,
                        $"ReportTracker.ResolveHitWeapon: returns \"Unknown weapon\" (line 27) - inputs (hit={hit})");
                }

                return "Unknown weapon";
            }

            var attacker = hit.GetAttacker() as Player;

            // The attacker is this game's own player: the game knows exactly what is held.
            if (attacker != null && ReferenceEquals(attacker, Player.m_localPlayer))
            {
                ItemDrop.ItemData weapon = attacker.GetCurrentWeapon();
                if (weapon != null && weapon.m_shared != null)
                {
                    string prefab = null;
                    try
                    {
                        prefab = weapon.m_dropPrefab != null ? weapon.m_dropPrefab.name : null;
                    }
                    catch (Exception caught)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"ReportTracker.Weapons.39: caught {caught.GetType().FullName}: {caught.Message}");
                        }
                    }

                    string name = EnglishNames.FromGame(weapon.m_shared.m_name, prefab);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        string resolveHitWeapon = name;
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ReportTracker.ResolveHitWeapon:43", Number2,
                                $"ReportTracker.ResolveHitWeapon: returns {resolveHitWeapon} (line 43)");
                        }

                        return resolveHitWeapon;
                    }
                }
            }
            else
            {
                string name = ResolveWeaponFromZdo(hit.m_attacker);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    string resolveHitWeaponResult = name;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportTracker.ResolveHitWeapon:50", Number2,
                            $"ReportTracker.ResolveHitWeapon: returns {resolveHitWeaponResult} (line 50)");
                    }

                    return resolveHitWeaponResult;
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Weapons.53: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveHitWeapon:54", Number2,
                    $"ReportTracker.ResolveHitWeapon: returns \"Unknown weapon\" (line 54) - inputs (hit={hit})");
            }

            return "Unknown weapon";
        }
    }

    /// <summary>
    ///     The weapon another player holds, read from the item hashes that player's game keeps in the player's ZDO (the
    ///     same values the game uses to show the item in the player's hands). Like Humanoid.GetCurrentWeapon, the right
    ///     hand counts first, then the left (a bow is held in the left hand); with no weapon in either hand the player
    ///     is fighting with the fists. Returns null when the player or the items cannot be found.
    /// </summary>
    private static string ResolveWeaponFromZdo(ZDOID attackerId)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveWeaponFromZdo", Number2,
                $"ReportTracker.ResolveWeaponFromZdo(attackerId={attackerId})");
        }

        ZDOMan zdoMan = ZDOMan.instance;
        if (zdoMan == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveWeaponFromZdo:68", Number2,
                    $"ReportTracker.ResolveWeaponFromZdo: returns null (line 68) - inputs (attackerId={attackerId})");
            }

            return null;
        }

        ZDO zdo = zdoMan.GetZDO(attackerId);
        if (zdo == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveWeaponFromZdo:72", Number2,
                    $"ReportTracker.ResolveWeaponFromZdo: returns null (line 72) - inputs (attackerId={attackerId})");
            }

            return null;
        }

        int right = zdo.GetInt(ZDOVars.s_rightItem);
        int left = zdo.GetInt(ZDOVars.s_leftItem);

        string name = WeaponNameFromHash(right);
        if (name == null)
        {
            name = WeaponNameFromHash(left);
        }

        if (name != null)
        {
            string resolveWeaponFromZdo = name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveWeaponFromZdo:82", Number2,
                    $"ReportTracker.ResolveWeaponFromZdo: returns {resolveWeaponFromZdo} (line 82)");
            }

            return resolveWeaponFromZdo;
        }

        // Something is held but the item is not known here (a modded item, or the item database is not ready): do not
        // call it fists.
        if (right != 0 || left != 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveWeaponFromZdo:87", Number2,
                    $"ReportTracker.ResolveWeaponFromZdo: returns null (line 87) - inputs (attackerId={attackerId})");
            }

            return null;
        }

        {
            string fromGame = EnglishNames.FromGame(UnarmedKey, null);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.ResolveWeaponFromZdo:89", Number2,
                    $"ReportTracker.ResolveWeaponFromZdo: returns {fromGame} (line 89)");
            }

            return fromGame;
        }
    }

    /// <summary>
    ///     The report name of the weapon whose prefab has this stable hash, or null when the hash is 0, unknown, or an
    ///     item that is not a weapon (a shield, for example).
    /// </summary>
    private static string WeaponNameFromHash(int hash)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.WeaponNameFromHash", Number2, $"ReportTracker.WeaponNameFromHash(hash={hash})");
        }

        if (hash == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.WeaponNameFromHash:100", Number2,
                    $"ReportTracker.WeaponNameFromHash: returns null (line 100) - inputs (hash={hash})");
            }

            return null;
        }

        ObjectDB db = ObjectDB.instance;
        if (db == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.WeaponNameFromHash:104", Number2,
                    $"ReportTracker.WeaponNameFromHash: returns null (line 104) - inputs (hash={hash})");
            }

            return null;
        }

        GameObject prefab = db.GetItemPrefab(hash);
        if (prefab == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.WeaponNameFromHash:108", Number2,
                    $"ReportTracker.WeaponNameFromHash: returns null (line 108) - inputs (hash={hash})");
            }

            return null;
        }

        ItemDrop drop = prefab.GetComponent<ItemDrop>();
        if (drop == null || drop.m_itemData == null || drop.m_itemData.m_shared == null || !drop.m_itemData.IsWeapon())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.WeaponNameFromHash:112", Number2,
                    $"ReportTracker.WeaponNameFromHash: returns null (line 112) - inputs (hash={hash})");
            }

            return null;
        }

        string name = EnglishNames.FromGame(drop.m_itemData.m_shared.m_name, prefab.name);
        {
            string weaponNameFromHash = string.IsNullOrWhiteSpace(name) ? null : name;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.WeaponNameFromHash:115", Number2,
                    $"ReportTracker.WeaponNameFromHash: returns {weaponNameFromHash} (line 115)");
            }

            return weaponNameFromHash;
        }
    }
}
