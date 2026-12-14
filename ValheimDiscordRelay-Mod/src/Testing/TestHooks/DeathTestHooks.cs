// DeathTestHooks.cs - Hooks of the death TestLab suites: they kill the local player (or a boss) through the ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ClientCaptureService = ValheimDiscordRelay.Shared.Capture.ClientCaptureService;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Testing.TestHooks;

/// <summary>
///     Hooks of the death TestLab suites: they kill the local player (or a boss) through the game's own damage code, so
///     the mod's real patches, death detection and message builder run exactly as in a normal game.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class DeathTestHooks
{
    private const float Number1000000 = 1000000f;
    private const float Number5 = 5f;
    private const float Number4 = 4f;

    /// <summary>
    ///     Seconds without a player after a test death before the respawn wait is a warning (a normal respawn takes
    ///     about 10-15 s).
    /// </summary>
    private const float RespawnWarnSeconds = 20f;

    private static GameObject _spawned;

    /// <summary>
    ///     Instance id of the player that was just struck: the next player counts as alive only when it is a different
    ///     object (the respawn).
    /// </summary>
    private static int _struckId;

    private static float _readyAt;
    private static float _struckAt;

    private static float _readySince = -1f;

    private static float _nextStateLog;

    /// <summary>
    ///     Spawns a creature of this level next to the player and lets it deal the killing hit. Returns "PASS: ..." or
    ///     "FAIL: ...".
    /// </summary>
    [TestHook("valheimdiscordrelay.killPlayerBy")]
    private static string KillPlayerBy(string prefab, int level)
    {
        Player player = Player.m_localPlayer;
        if (player == null || player.IsDead())
        {
            return "FAIL: no living local player";
        }

        Character creature = Spawn(prefab, level, player.transform.position + player.transform.forward * 3f);
        if (creature == null)
        {
            return "FAIL: could not spawn " + prefab;
        }

        var hit = new HitData { m_attacker = creature.GetZDOID(), m_hitType = HitData.HitType.EnemyHit };
        return Strike(player, hit, "killed by " + prefab + " level " + level);
    }

    /// <summary>The killing hit has no attacker and this hit type (Fall, Drowning, AshlandsOcean, Tree...).</summary>
    [TestHook("valheimdiscordrelay.killPlayerEnv")]
    private static string KillPlayerEnv(string hitType)
    {
        Player player = Player.m_localPlayer;
        if (player == null || player.IsDead())
        {
            return "FAIL: no living local player";
        }

        HitData.HitType type;
        try
        {
            type = (HitData.HitType)Enum.Parse(typeof(HitData.HitType), hitType);
        }
        catch (ArgumentException caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"DeathTestHooks.45: caught {caught.GetType().FullName}: {caught.Message}");
            }

            return "FAIL: unknown hit type " + hitType;
        }

        return Strike(player, new HitData { m_hitType = type }, "killed by " + hitType);
    }

    /// <summary>
    ///     Spawns a boss and lets the local player kill it with one hit (the boss tracker sees the player as the
    ///     attacker).
    /// </summary>
    [TestHook("valheimdiscordrelay.killBoss")]
    private static string KillBoss(string prefab)
    {
        Player player = Player.m_localPlayer;
        if (player == null || player.IsDead())
        {
            return "FAIL: no living local player";
        }

        Character boss = Spawn(prefab, 1, player.transform.position + player.transform.forward * 6f);
        if (boss == null)
        {
            return "FAIL: could not spawn " + prefab;
        }

        var hit = new HitData
        {
            m_attacker = player.GetZDOID(),
            m_hitType = HitData.HitType.PlayerHit,
            m_point = boss.GetCenterPoint()
        };
        hit.m_damage.m_slash = Number1000000;
        boss.Damage(hit);
        // The damage is applied a frame later, so the test checks the log instead.
        return "PASS: hit sent to " + prefab + " (health " + boss.GetHealth() + ")";
    }

    /// <summary>True when a living local player exists (after the respawn).</summary>
    [TestHook("valheimdiscordrelay.playerAlive")]
    private static bool PlayerAlive()
    {
        Player player = Player.m_localPlayer;
        if (player == null)
        {
            LogRespawnBlockers();
            return player != null;
        }

        if (_struckId != 0)
        {
            if (player.GetInstanceID() == _struckId)
            {
                return false;
            }

            _struckId = 0;
            _readyAt = 0f;
        }

        bool ready = !player.IsDead() && !player.IsTeleporting() && !player.InCutscene() &&
                     Time.unscaledTime >= _readyAt;
        if (!ready && Time.unscaledTime >= _nextStateLog)
        {
            _nextStateLog = Time.unscaledTime + Number5;
            ModLog.Info("[Test] player not ready: dead=" + player.IsDead() + " teleporting=" + player.IsTeleporting() +
                        " cutscene=" + player.InCutscene() + " waitSeconds=" +
                        (_readyAt - Time.unscaledTime).ToString("0.0"));
        }

        return ready;
    }

    /// <summary>
    ///     1 when a living local player exists after the respawn, otherwise 0 (for a "wait until" step, which compares
    ///     numbers).
    /// </summary>
    [TestHook("valheimdiscordrelay.playerReady")]
    private static int PlayerReady()
    {
        // The respawn is not over the moment a new player exists: the cutscene can start a moment later and ignores
        // hits. So the player must stay ready for a few seconds in a row.
        if (!PlayerAlive())
        {
            _readySince = -1f;
            return 0;
        }

        if (_readySince < 0f)
        {
            _readySince = Time.unscaledTime;
        }

        return Time.unscaledTime - _readySince >= Number4 ? 1 : 0;
    }

    /// <summary>
    ///     While there is no local player after a test death: the game respawns only when ZNetScene.IsAreaReady(spawn
    ///     point) is true, i.e. every saved object in the spawn zone and its 8 neighbours has a live instance. Logs
    ///     (every 5 s) the objects there WITHOUT one - the ones the respawn waits for (2026-11-14: VDR after
    ///     ComfortMagicBubbles in one session never respawned).
    /// </summary>
    private static void LogRespawnBlockers()
    {
        if (Time.unscaledTime < _nextStateLog || ZoneSystem.instance == null || ZDOMan.instance == null ||
            ZNetScene.instance == null)
        {
            return;
        }

        _nextStateLog = Time.unscaledTime + Number5;
        if (!ZoneSystem.instance.GetLocationIcon(Game.instance != null ? Game.instance.m_StartLocation : "StartTemple",
                out Vector3 spawn))
        {
            ModLog.Warn(
                "[Test] no local player, and the start location has no icon - the game cannot find a spawn point");
            return;
        }

        var zdos = new List<ZDO>();
        Vector2s zone = ZoneSystem.GetZone(spawn);
        for (int x = -1; x <= 1; x++)
        {
            for (int y = -1; y <= 1; y++)
            {
                ZDOMan.instance.FindSectorObjects(new Vector2s((short)(zone.x + x), (short)(zone.y + y)),
                    new SimulationDistance(0, 0), zdos);
            }
        }

        var missing = new Dictionary<string, int>();
        foreach (ZDO zdo in zdos)
        {
            if (zdo == null || ZNetScene.instance.FindInstance(zdo) != null)
            {
                continue;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
            string name = (prefab != null ? prefab.name : "hash " + zdo.GetPrefab()) +
                          (zdo.Persistent ? "" : " (not persistent)");
            missing[name] = (missing.TryGetValue(name, out int n) ? n : 0) + 1;
        }

        var parts = new List<string>();
        foreach (KeyValuePair<string, int> kv in missing)
        {
            parts.Add(kv.Key + " x" + kv.Value);
        }

        float since = Time.unscaledTime - _struckAt;
        string line = "[Test] no local player " + since.ToString("0") + " s after the strike; spawn point " +
                      spawn.ToString("F0") + ", area ready "
                      + ZNetScene.instance.IsAreaReady(spawn) + "; " + zdos.Count +
                      " saved object(s) around it, without an instance: " +
                      (parts.Count == 0 ? "none" : string.Join(", ", parts.ToArray()));
        // a normal respawn (death animation + loading) takes about 10-15 s; only a longer wait is unexpected
        if (since >= RespawnWarnSeconds)
        {
            ModLog.Warn(line);
        }
        else
        {
            ModLog.Verbose(line);
        }
    }

    /// <summary>Removes the creature spawned by the last kill hook and gives the player the god mode back.</summary>
    [TestHook("valheimdiscordrelay.cleanup")]
    private static string Cleanup()
    {
        if (_spawned != null && ZNetScene.instance != null)
        {
            ZNetScene.instance.Destroy(_spawned);
        }

        _spawned = null;
        if (Player.m_localPlayer != null)
        {
            Player.m_localPlayer.SetGodMode(true);
        }

        return "ok";
    }

    /// <summary>How many deaths the mod has reported in this game.</summary>
    [TestHook("valheimdiscordrelay.deathCount")]
    private static int DeathCount()
    {
        return ClientCaptureService.DeathCount;
    }

    /// <summary>The last reported death: "killer=Boar;level=2;boss=False;cause=;text=...".</summary>
    [TestHook("valheimdiscordrelay.lastDeath")]
    private static string LastDeath()
    {
        return ClientCaptureService.LastDeathSummary;
    }

    /// <summary>
    ///     The lab starts a respawned player in the debug fly mode, where the game ignores every hit: land before the
    ///     strike.
    /// </summary>
    private static void StopFlying(Player player)
    {
        if (player.IsDebugFlying())
        {
            player.ToggleDebugFly();
        }
    }

    private static void MarkStruck(Player player)
    {
        _struckId = player.GetInstanceID();
        _struckAt = Time.unscaledTime;
        _readySince = -1f;
    }

    private static Character Spawn(string prefab, int level, Vector3 position)
    {
        GameObject prefabObject = ZNetScene.instance == null ? null : ZNetScene.instance.GetPrefab(prefab);
        if (prefabObject == null)
        {
            return null;
        }

        _spawned = Object.Instantiate(prefabObject, position, Quaternion.identity);
        Character character = _spawned.GetComponent<Character>();
        if (character != null && level > 1)
        {
            character.SetLevel(level);
        }

        return character;
    }

    private static string Strike(Player player, HitData hit, string what)
    {
        hit.m_damage.m_damage = Number1000000;
        hit.m_point = player.GetCenterPoint();
        hit.m_dir = player.transform.forward;

        string before = "god=" + player.InGodMode() + " teleporting=" + player.IsTeleporting() + " cutscene=" +
                        player.InCutscene() + " health=" + player.GetHealth();
        player.SetGodMode(false);
        StopFlying(player);
        player.Damage(hit);
        string effects = string.Join(",", player.GetSEMan().GetStatusEffects().ConvertAll(e => e.name).ToArray());
        ModLog.Info("[Test] strike (" + what + "): before " + before + ", after health=" + player.GetHealth() +
                    " dead=" + player.IsDead() +
                    " godNow=" + player.InGodMode() + " ghost=" + player.InGhostMode() + " debugFly=" +
                    player.IsDebugFlying() +
                    " owner=" + player.IsOwner() + " attacker=" +
                    (hit.GetAttacker() != null ? hit.GetAttacker().name : "none") + " effects=" + effects);

        // The game applies a hit through a routed RPC, so the death may only follow a frame later: the test waits for
        // the respawn (playerAlive) and then checks that the mod reported the death.
        MarkStruck(player);
        return "PASS: " + what + " (hit sent, health " + player.GetHealth() + ")";
    }
}
