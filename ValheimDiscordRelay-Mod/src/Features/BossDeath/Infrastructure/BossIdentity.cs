// BossIdentity.cs - Which bosses are tracked and who they are (split out of BossKillTracker, release gate G04)

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Domain;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

/// <summary>Which bosses are tracked and who they are (split out of BossKillTracker, release gate G04).</summary>
internal static class BossIdentity
{
    private const double LogSeconds = 2d;

    internal static bool IsTrackableBoss(Character character)
    {
        bool isBoss = false;

        if (character != null && character is not Player && BossConfig.ClientOn && BossConfig.On)
        {
            try
            {
                isBoss = character.IsBoss() && character.IsOwner() && !character.IsDead();
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossIdentity.IsTrackableBoss:60", LogSeconds,
                        $"BossIdentity.IsTrackableBoss: caught {caught.GetType().FullName}: {caught.Message}");
                }
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossIdentity.IsTrackableBoss", LogSeconds,
                $"BossIdentity.IsTrackableBoss: returns {isBoss} (line 50) - character={character}");
        }

        return isBoss;
    }

    internal static bool IsServerProcess()
    {
        {
            bool isServerProcess = ZNet.instance != null && ZNet.instance.IsServer();
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.IsServerProcess:274", LogSeconds,
                    $"HitState.IsServerProcess: returns {isServerProcess} (line 274)");
            }

            return isServerProcess;
        }
    }

    internal static bool TryGetIdentity(Character boss, out string key, out long user, out long id, out string prefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.TryGetIdentity", LogSeconds, $"HitState.TryGetIdentity(boss={boss})");
        }

        key = null;
        user = 0;
        id = 0;
        prefab = null;

        try
        {
            ZNetView view = boss.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.TryGetIdentity:289", LogSeconds,
                        $"HitState.TryGetIdentity: returns false (line 289) - inputs (boss={boss})");
                }

                return false;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.TryGetIdentity:293", LogSeconds,
                        $"HitState.TryGetIdentity: returns false (line 293) - inputs (boss={boss})");
                }

                return false;
            }

            ZDOID zdoId = zdo.m_uid;
            user = zdoId.UserID;
            id = zdoId.ID;
            prefab = BossCatalog.CleanPrefabName(boss.gameObject.name);
            key = BossAnnouncer.MakeKey(user, id);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.TryGetIdentity:300", LogSeconds,
                        $"HitState.TryGetIdentity: returns true (line 300) - inputs (boss={boss})");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossIdentity.301: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not read boss identity: " + ex.Message);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.TryGetIdentity:305", LogSeconds,
                        $"HitState.TryGetIdentity: returns false (line 305) - inputs (boss={boss})");
                }

                return false;
            }
        }
    }

    /// <summary>
    ///     Returns the attacking player's character name, or null if the hit did not come from a player.
    /// </summary>
    internal static string ResolvePlayerAttacker(HitData hit)
    {
        string attacker = null;

        if (hit != null)
        {
            try
            {
                attacker = AttackerName(hit);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("BossIdentity.ResolvePlayerAttacker:249", LogSeconds,
                        $"BossIdentity.ResolvePlayerAttacker: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Debug("Could not resolve boss attacker: " + ex.Message);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossIdentity.ResolvePlayerAttacker", LogSeconds,
                $"BossIdentity.ResolvePlayerAttacker: returns {attacker} (line 203)");
        }

        return attacker;
    }

    private static string AttackerName(HitData hit)
    {
        string name = null;

        if (hit.HaveAttacker())
        {
            var player = hit.GetAttacker() as Player;
            name = player != null ? CleanPlayerName(player.GetPlayerName()) : NameFromZdo(hit);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossIdentity.AttackerName", LogSeconds,
                $"BossIdentity.AttackerName: returns {name} (line 200)");
        }

        return name;
    }

    /// <summary>
    ///     The attacker's object may not be loaded on this machine; players also store their name in their ZDO.
    /// </summary>
    private static string NameFromZdo(HitData hit)
    {
        ZDOMan zdoMan = ZDOMan.instance;
        ZDO zdo = zdoMan != null ? zdoMan.GetZDO(hit.m_attacker) : null;
        string name = zdo != null ? CleanPlayerName(zdo.GetString(ZDOVars.s_playerName, string.Empty)) : null;

        if (RuleLog.IsOn())
        {
            ModLog.Every("BossIdentity.NameFromZdo", LogSeconds,
                $"BossIdentity.NameFromZdo: returns {name} (line 214)");
        }

        return name;
    }

    internal static string CleanPlayerName(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.CleanPlayerName", LogSeconds, $"HitState.CleanPlayerName(name={name})");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.CleanPlayerName:349", LogSeconds,
                    $"HitState.CleanPlayerName: returns null (line 349) - inputs (name={name})");
            }

            return null;
        }

        string cleaned = ClientTextUtils.SanitizeUsername(BossCatalog.StripTags(name));
        {
            string cleanPlayerName = string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.CleanPlayerName:352", LogSeconds,
                    $"HitState.CleanPlayerName: returns {cleanPlayerName} (line 352)");
            }

            return cleanPlayerName;
        }
    }
}
