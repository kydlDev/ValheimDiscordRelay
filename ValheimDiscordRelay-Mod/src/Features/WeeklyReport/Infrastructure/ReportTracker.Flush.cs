// ReportTracker.Flush.cs - Report Tracker

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
internal static partial class ReportTracker
{
    private const double Number2 = 2d;

    private static void FlushActivity()
    {
        if (Pending.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.FlushActivity:16", Number2,
                    $"ReportTracker.FlushActivity: returns (line 16) - when Pending.Count == 0: " +
                    $"Pending.Count={Pending.Count}");
            }

            return;
        }

        // No connection to a server right now (loading screen, reconnecting): keep the batch and try again at the next
        // flush instead of throwing the numbers away. It is dropped when a new connection begins (ResetBestHitMemory),
        // because by then it would be credited to another server.
        if (!HasServerConnection())
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.FlushActivity:22", Number2,
                    $"ReportTracker.FlushActivity: returns (line 22) - no server connection: " +
                    $"connected={HasServerConnection()}");
            }

            return;
        }

        var batch = new List<KeyValuePair<string, PendingActivity>>(Pending);
        Pending.Clear();

        try
        {
            var package = new ZPackage();
            package.Write(ReportProtocol.ProtocolVersion);
            package.Write(batch.Count);

            foreach (KeyValuePair<string, PendingActivity> entry in batch)
            {
                package.Write(entry.Key);
                package.Write(entry.Value.Damage);
                package.Write(entry.Value.Kills);
            }

            SendToServer(ReportProtocol.ActivityRpcName, package);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportTracker.Flush.41: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("[Report] Could not send the activity batch.", ex);
        }
    }

    /// <summary>
    ///     Sends at most one highest-hit event per player (the best since the last flush), and remembers what was sent.
    /// </summary>
    private static void FlushHighestHits()
    {
        if (PendingHits.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.FlushHighestHits:55", Number2,
                    $"ReportTracker.FlushHighestHits: returns (line 55) - when PendingHits.Count == 0: " +
                    $"PendingHits.Count={PendingHits.Count}");
            }

            return;
        }

        var batch = new List<KeyValuePair<string, PendingHit>>(PendingHits);
        PendingHits.Clear();

        foreach (KeyValuePair<string, PendingHit> entry in batch)
        {
            try
            {
                if (!SendHighestHit(entry.Key, entry.Value.Damage, entry.Value.Weapon, entry.Value.Enemy))
                {
                    continue;
                }

                // Only a hit that really left this game counts as known to the server.
                if (SentBestHit.Count >= MaxRememberedBestHits && !SentBestHit.ContainsKey(entry.Key))
                {
                    SentBestHit.Clear();
                }

                SentBestHit[entry.Key] = entry.Value.Damage;
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportTracker.Flush.72: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Could not send a highest hit.", ex);
            }
        }
    }

    /// <summary>
    ///     Sends the best hit of every boss that has one waiting, and remembers what was sent. Also called right before
    ///     a boss kill is reported, so the server has the boss's best hit when it records the kill.
    /// </summary>
    private static void FlushBossHits()
    {
        if (PendingBossHits.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.FlushBossHits:88", Number2,
                    $"ReportTracker.FlushBossHits: returns (line 88) - when PendingBossHits.Count == 0: " +
                    $"PendingBossHits.Count={PendingBossHits.Count}");
            }

            return;
        }

        var batch = new List<KeyValuePair<string, PendingBossHit>>(PendingBossHits);
        PendingBossHits.Clear();

        foreach (KeyValuePair<string, PendingBossHit> entry in batch)
        {
            try
            {
                if (!SendBossHit(entry.Key, entry.Value.Damage, entry.Value.Weapon, entry.Value.Player))
                {
                    continue;
                }

                // Only a hit that really left this game counts as known to the server.
                if (SentBossBest.Count >= MaxRememberedBestHits && !SentBossBest.ContainsKey(entry.Key))
                {
                    SentBossBest.Clear();
                }

                SentBossBest[entry.Key] = entry.Value.Damage;
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportTracker.Flush.105: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Could not send a boss's highest hit.", ex);
            }
        }
    }

    /// <summary>
    ///     Sends the best hit of every (player, kind of mob) that has one waiting, and remembers what was sent.
    /// </summary>
    private static void FlushMobHits()
    {
        if (PendingMobHits.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportTracker.FlushMobHits:120", Number2,
                    $"ReportTracker.FlushMobHits: returns (line 120) - when PendingMobHits.Count == 0: " +
                    $"PendingMobHits.Count={PendingMobHits.Count}");
            }

            return;
        }

        var batch = new List<KeyValuePair<string, PendingMobHit>>(PendingMobHits);
        PendingMobHits.Clear();

        foreach (KeyValuePair<string, PendingMobHit> entry in batch)
        {
            try
            {
                PendingMobHit hit = entry.Value;
                if (!SendMobHit(hit.Prefab, hit.Enemy, hit.Player, hit.Damage))
                {
                    continue;
                }

                // Only a hit that really left this game counts as known to the server.
                if (SentMobBest.Count >= MaxRememberedMobHits && !SentMobBest.ContainsKey(entry.Key))
                {
                    SentMobBest.Clear();
                }

                SentMobBest[entry.Key] = hit.Damage;
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ReportTracker.Flush.138: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("[Report] Could not send a mob hit.", ex);
            }
        }
    }
}
