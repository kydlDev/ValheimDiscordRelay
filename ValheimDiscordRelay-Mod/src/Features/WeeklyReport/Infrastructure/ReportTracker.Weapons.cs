// ReportTracker.Weapons.cs - The weapon of the attacking player, as a name for the report: English when this game ...

using System;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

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
        string weapon = null;

        try
        {
            if (hit != null && hit.HaveAttacker())
            {
                weapon = ResolveAttackerWeapon(hit);
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Weapons.53: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        string resolved = string.IsNullOrWhiteSpace(weapon) ? "Unknown weapon" : weapon;

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveHitWeapon", LogSeconds,
                $"ReportTracker.ResolveHitWeapon: returns {resolved} (line 43) - inputs (hit={hit})");
        }

        return resolved;
    }

    private static string ResolveAttackerWeapon(HitData hit)
    {
        var attacker = hit.GetAttacker() as Player;

        // The attacker is this game's own player: the game knows exactly what is held.
        string name = attacker != null && ReferenceEquals(attacker, Player.m_localPlayer)
            ? LocalWeaponName(attacker)
            : ResolveWeaponFromZdo(hit.m_attacker);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveAttackerWeapon", LogSeconds,
                $"ReportTracker.ResolveAttackerWeapon: returns {name} (line 70) - inputs (hit={hit})");
        }

        return name;
    }

    private static string LocalWeaponName(Player attacker)
    {
        string name = null;
        ItemDrop.ItemData weapon = attacker.GetCurrentWeapon();

        if (weapon != null && weapon.m_shared != null)
        {
            name = EnglishNames.FromGame(weapon.m_shared.m_name, WeaponPrefabName(weapon));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.LocalWeaponName", LogSeconds,
                $"ReportTracker.LocalWeaponName: returns {name} (line 92) - inputs (attacker={attacker})");
        }

        return name;
    }

    private static string WeaponPrefabName(ItemDrop.ItemData weapon)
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.WeaponPrefabName", LogSeconds,
                $"ReportTracker.WeaponPrefabName: returns {prefab} (line 115)");
        }

        return prefab;
    }

    /// <summary>
    ///     The weapon another player holds, read from the item hashes that player's game keeps in the player's ZDO (the
    ///     same values the game uses to show the item in the player's hands). Like Humanoid.GetCurrentWeapon, the right
    ///     hand counts first, then the left (a bow is held in the left hand); with no weapon in either hand the player
    ///     is fighting with the fists. Returns null when the player or the items cannot be found.
    /// </summary>
    private static string ResolveWeaponFromZdo(ZDOID attackerId)
    {
        ZDOMan zdoMan = ZDOMan.instance;
        ZDO zdo = zdoMan == null ? null : zdoMan.GetZDO(attackerId);
        string weapon = zdo == null ? null : WeaponHeldIn(zdo);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.ResolveWeaponFromZdo", LogSeconds,
                $"ReportTracker.ResolveWeaponFromZdo: returns {weapon} (line 82) - inputs (attackerId={attackerId})");
        }

        return weapon;
    }

    private static string WeaponHeldIn(ZDO zdo)
    {
        int right = zdo.GetInt(ZDOVars.s_rightItem);
        int left = zdo.GetInt(ZDOVars.s_leftItem);
        string name = WeaponNameFromHash(right) ?? WeaponNameFromHash(left);

        // Something is held but the item is not known here (a modded item, or the item database is not ready): do not
        // call it fists.
        if (name == null && right == 0 && left == 0)
        {
            name = EnglishNames.FromGame(UnarmedKey, null);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.WeaponHeldIn", LogSeconds,
                $"ReportTracker.WeaponHeldIn: returns {name} (line 150) - right={right}, left={left}");
        }

        return name;
    }

    /// <summary>
    ///     The report name of the weapon whose prefab has this stable hash, or null when the hash is 0, unknown, or an
    ///     item that is not a weapon (a shield, for example).
    /// </summary>
    private static string WeaponNameFromHash(int hash)
    {
        string weapon = hash == 0 ? null : WeaponNameOfPrefab(hash);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.WeaponNameFromHash", LogSeconds,
                $"ReportTracker.WeaponNameFromHash: returns {weapon} (line 115) - inputs (hash={hash})");
        }

        return weapon;
    }

    private static string WeaponNameOfPrefab(int hash)
    {
        string weapon = null;
        ObjectDB db = ObjectDB.instance;
        GameObject prefab = db == null ? null : db.GetItemPrefab(hash);
        ItemDrop drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();

        if (IsWeaponDrop(drop))
        {
            string name = EnglishNames.FromGame(drop.m_itemData.m_shared.m_name, prefab.name);
            weapon = string.IsNullOrWhiteSpace(name) ? null : name;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.WeaponNameOfPrefab", LogSeconds,
                $"ReportTracker.WeaponNameOfPrefab: returns {weapon} (line 175) - inputs (hash={hash})");
        }

        return weapon;
    }

    private static bool IsWeaponDrop(ItemDrop drop)
    {
        bool weapon = drop != null && drop.m_itemData != null && drop.m_itemData.m_shared != null &&
                      drop.m_itemData.IsWeapon();

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportTracker.IsWeaponDrop", LogSeconds,
                $"ReportTracker.IsWeaponDrop: returns {weapon} (line 192) - inputs (drop={drop})");
        }

        return weapon;
    }
}
