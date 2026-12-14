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
    internal static bool IsTrackableBoss(Character character)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.IsTrackableBoss", 2d, $"HitState.IsTrackableBoss(character={character})");
        }

        if (character == null || character is Player)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.IsTrackableBoss:256", 2d,
                    $"HitState.IsTrackableBoss: returns false (line 256) - inputs (character={character})");
            }

            return false;
        }

        if (!BossConfig.ClientOn || !BossConfig.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.IsTrackableBoss:259", 2d,
                    $"HitState.IsTrackableBoss: returns false (line 259) - inputs (character={character})");
            }

            return false;
        }

        try
        {
            {
                bool isBoss = character.IsBoss() && character.IsOwner() && !character.IsDead();
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.IsTrackableBoss:263", 2d,
                        $"HitState.IsTrackableBoss: returns {isBoss} (line 263)");
                }

                return isBoss;
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossIdentity.264: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.IsTrackableBoss:267", 2d,
                        $"HitState.IsTrackableBoss: returns false (line 267) - inputs (character={character})");
                }

                return false;
            }
        }
    }

    internal static bool IsServerProcess()
    {
        {
            bool isServerProcess = ZNet.instance != null && ZNet.instance.IsServer();
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.IsServerProcess:274", 2d,
                    $"HitState.IsServerProcess: returns {isServerProcess} (line 274)");
            }

            return isServerProcess;
        }
    }

    internal static bool TryGetIdentity(Character boss, out string key, out long user, out long id, out string prefab)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.TryGetIdentity", 2d, $"HitState.TryGetIdentity(boss={boss})");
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
                    ModLog.Every("HitState.TryGetIdentity:289", 2d,
                        $"HitState.TryGetIdentity: returns false (line 289) - inputs (boss={boss})");
                }

                return false;
            }

            ZDO zdo = view.GetZDO();
            if (zdo == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.TryGetIdentity:293", 2d,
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
                    ModLog.Every("HitState.TryGetIdentity:300", 2d,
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
                    ModLog.Every("HitState.TryGetIdentity:305", 2d,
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
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ResolvePlayerAttacker", 2d, $"HitState.ResolvePlayerAttacker(hit={hit})");
        }

        if (hit == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.ResolvePlayerAttacker:316", 2d,
                    $"HitState.ResolvePlayerAttacker: returns null (line 316) - inputs (hit={hit})");
            }

            return null;
        }

        try
        {
            if (!hit.HaveAttacker())
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ResolvePlayerAttacker:321", 2d,
                        $"HitState.ResolvePlayerAttacker: returns null (line 321) - inputs (hit={hit})");
                }

                return null;
            }

            var player = hit.GetAttacker() as Player;
            if (player != null)
            {
                string resolvePlayerAttacker = CleanPlayerName(player.GetPlayerName());
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ResolvePlayerAttacker:325", 2d,
                        $"HitState.ResolvePlayerAttacker: returns {resolvePlayerAttacker} (line 325)");
                }

                return resolvePlayerAttacker;
            }

            // The attacker's object may not be loaded on this machine; players also store their name in their ZDO.
            ZDOMan zdoMan = ZDOMan.instance;
            if (zdoMan == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ResolvePlayerAttacker:330", 2d,
                        $"HitState.ResolvePlayerAttacker: returns null (line 330) - inputs (hit={hit})");
                }

                return null;
            }

            ZDO zdo = zdoMan.GetZDO(hit.m_attacker);
            if (zdo == null)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ResolvePlayerAttacker:334", 2d,
                        $"HitState.ResolvePlayerAttacker: returns null (line 334) - inputs (hit={hit})");
                }

                return null;
            }

            {
                string cleanPlayerName = CleanPlayerName(zdo.GetString(ZDOVars.s_playerName, string.Empty));
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ResolvePlayerAttacker:336", 2d,
                        $"HitState.ResolvePlayerAttacker: returns {cleanPlayerName} (line 336)");
                }

                return cleanPlayerName;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossIdentity.338: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Debug("Could not resolve boss attacker: " + ex.Message);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.ResolvePlayerAttacker:341", 2d,
                        $"HitState.ResolvePlayerAttacker: returns null (line 341) - inputs (hit={hit})");
                }

                return null;
            }
        }
    }

    internal static string CleanPlayerName(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.CleanPlayerName", 2d, $"HitState.CleanPlayerName(name={name})");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.CleanPlayerName:349", 2d,
                    $"HitState.CleanPlayerName: returns null (line 349) - inputs (name={name})");
            }

            return null;
        }

        string cleaned = ClientTextUtils.SanitizeUsername(BossCatalog.StripTags(name));
        {
            string cleanPlayerName = string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.CleanPlayerName:352", 2d,
                    $"HitState.CleanPlayerName: returns {cleanPlayerName} (line 352)");
            }

            return cleanPlayerName;
        }
    }
}
