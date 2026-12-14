// BossKillTracker.cs - Runs in the game that currently OWNS a boss (Valheim only executes damage and death on ...

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared.Capture;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

/// <summary>
///     Runs in the game that currently OWNS a boss (Valheim only executes damage and death on the owner). Measures how
///     much health each player took from the boss, batches that to the server, and reports the death. When the owner is
///     the server process itself (dedicated server or the local host), the reports are handed straight to BossAnnouncer
///     instead of going over an RPC. The death report is what makes the server post the "{Boss} has fallen!" embed.
///     When this client is also going to upload a boss video, the report is held back until the video is encoded and
///     about to upload, so the announcement and the video show up in Discord together instead of seconds apart. With
///     [Boss Death] Server - Video Source = Last Attacker, the video is recorded by the player who landed the last hit
///     instead (see BossVideoRpc). This client then only remembers who that was, asks that player's game to record, and
///     holds the announcement until that game reports the video is ready. This client's own clip is kept as the
///     fallback and is only used when the last attacker cannot or does not answer in time.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static partial class BossKillTracker
{
    private const float FlushIntervalSeconds = 1f;
    private const int MaxHandledRemembered = 32;

    /// <summary>
    ///     Longest the announcement is held back. Covers the post-death recording (up to 4 s) plus frame staging and
    ///     WebP encoding with a wide margin; if the video is not ready by then the announcement goes out without it.
    /// </summary>
    private const float DeferredDeathTimeoutSeconds = 75f;

    private static readonly Dictionary<string, DeferredDeath> Deferred = new(StringComparer.Ordinal);

    /// <summary>Keys released by the video worker thread; drained on the main thread in Tick.</summary>
    private static readonly ConcurrentQueue<string> Released = new();

    private static readonly Dictionary<string, PendingBoss> Pending = new(StringComparer.Ordinal);
    private static readonly HashSet<string> Handled = new(StringComparer.Ordinal);
    private static readonly Queue<string> HandledOrder = new();
    private static float _nextFlushTime;

    private static HitState _current;

    // ---------------------------------------------------------------- hooks called by the Harmony patches

    /// <summary>
    ///     Called before Character.RPC_Damage: remembers the boss's health so the damage can be measured afterwards.
    ///     Does nothing for characters that are not a tracked boss.
    /// </summary>
    internal static void BeginDamage(Character character, HitData hit)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.BeginDamage", Number2, $"HitState.BeginDamage(character={character}, hit={hit})");
        }

        _current = null;

        if (!BossIdentity.IsTrackableBoss(character))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.BeginDamage:94", Number2,
                    $"HitState.BeginDamage: returns (line 94) - inputs (character={character}, hit={hit})");
            }

            return;
        }

        _current = new HitState
        {
            Boss = character,
            Hit = hit,
            HealthBefore = character.GetHealth(),
            Frame = Time.frameCount
        };
    }

    /// <summary>
    ///     Called after Character.RPC_Damage.
    /// </summary>
    internal static void EndDamage(Character boss)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.EndDamage", Number2, $"HitState.EndDamage(boss={boss})");
        }

        HitState state = _current;
        _current = null;

        if (state == null || state.Finalized || !ReferenceEquals(state.Boss, boss))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.EndDamage:115", Number2,
                    $"HitState.EndDamage: returns (line 115) - inputs (boss={boss})");
            }

            return;
        }

        state.Finalized = true;
        ProcessHit(state, false);
    }

    /// <summary>
    ///     Called when a character is about to die. For a boss killed by the hit that is being applied right now, this
    ///     counts that killing blow and reports the death; otherwise it is a safety net for deaths that do not come
    ///     through RPC_Damage.
    /// </summary>
    internal static void OnNativeDeath(Character character)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.OnNativeDeath", Number2, $"HitState.OnNativeDeath(character={character})");
        }

        if (character == null || character is Player)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.OnNativeDeath:130", Number2,
                    $"HitState.OnNativeDeath: returns (line 130) - inputs (character={character})");
            }

            return;
        }

        HitState state = _current;
        if (state != null && !state.Finalized && ReferenceEquals(state.Boss, character) &&
            state.Frame == Time.frameCount)
        {
            state.Finalized = true;
            ProcessHit(state, true);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.OnNativeDeath:137", Number2,
                        $"HitState.OnNativeDeath: returns (line 137) - inputs (character={character})");
                }

                return;
            }
        }

        if (!BossConfig.ClientOn || !BossConfig.On)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.OnNativeDeath:141", Number2,
                    $"HitState.OnNativeDeath: returns (line 141) - inputs (character={character})");
            }

            return;
        }

        bool isBoss;
        try
        {
            isBoss = character.IsBoss() && character.IsOwner();
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"BossKillTracker.145: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.OnNativeDeath:145", Number2,
                        $"HitState.OnNativeDeath: returns (line 145) - inputs (character={character})");
                }

                return;
            }
        }

        if (!isBoss)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.OnNativeDeath:148", Number2,
                    $"HitState.OnNativeDeath: returns (line 148) - inputs (character={character})");
            }

            return;
        }

        string key;
        long user;
        long id;
        string prefab;
        if (!BossIdentity.TryGetIdentity(character, out key, out user, out id, out prefab))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.OnNativeDeath:155", Number2,
                    $"HitState.OnNativeDeath: returns (line 155) - inputs (character={character})");
            }

            return;
        }

        ReportDeath(character, key, user, id, prefab);
    }

    /// <summary>
    ///     Credits the health this hit removed to the attacking player and reports the death if the boss died.
    /// </summary>
    /// <param name="state">The hit being applied.</param>
    /// <param name="dying">True when called from the OnDeath patch, i.e. the boss is certainly dying.</param>
    private static void ProcessHit(HitState state, bool dying)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ProcessHit", Number2, $"HitState.ProcessHit(state={state}, dying={dying})");
        }

        Character boss = state.Boss;

        string key;
        long user;
        long id;
        string prefab;
        if (!BossIdentity.TryGetIdentity(boss, out key, out user, out id, out prefab))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.ProcessHit:175", Number2,
                    $"HitState.ProcessHit: returns (line 175) - inputs (state={state}, dying={dying})");
            }

            return;
        }

        float healthAfter = boss.GetHealth();

        ClientCaptureService capture = ValheimDiscordRelayPlugin.CaptureService;
        if (capture != null)
        {
            capture.NoteBossEngaged();
        }

        string player = BossIdentity.ResolvePlayerAttacker(state.Hit);
        float dealt = Mathf.Max(0f, state.HealthBefore - Mathf.Max(0f, healthAfter));

        if (player != null && dealt > 0f)
        {
            AddDamage(key, user, id, prefab, player, dealt);
        }

        if (player != null && (dealt > 0f || dying))
        {
            NoteLastAttacker(key, player, state.Hit);
        }

        if (dying || healthAfter <= 0f)
        {
            ReportDeath(boss, key, user, id, prefab);
        }
    }

    /// <summary>
    ///     Sends batched damage to the server about once per second.
    /// </summary>
    internal static void Tick()
    {
        ProcessDeferredDeaths();
        ProcessRemoteRequests();

        if (Pending.Count == 0)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.Tick:206", Number2,
                    $"HitState.Tick: returns (line 206) - when Pending.Count == 0: Pending.Count={Pending.Count}");
            }

            return;
        }

        float now = Time.unscaledTime;
        if (now < _nextFlushTime)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.Tick:210", Number2,
                    $"HitState.Tick: returns (line 210) - when now < _nextFlushTime: now={now}, " +
                    $"_nextFlushTime={_nextFlushTime}");
            }

            return;
        }

        _nextFlushTime = now + FlushIntervalSeconds;

        var batch = new List<PendingBoss>(Pending.Values);
        Pending.Clear();

        foreach (PendingBoss pending in batch)
        {
            SendDamage(pending);
        }
    }

    /// <summary>
    ///     Tells the tracker the boss video is ready (or will never be), so the held-back death report can go out. Safe
    ///     to call from any thread, and more than once; the report itself is sent on the main thread.
    /// </summary>
    /// <param name="key">Boss identity the video belongs to.</param>
    internal static void ReleaseDeath(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ReleaseDeath", Number2, $"HitState.ReleaseDeath(key={key})");
        }

        ReleaseDeath(key, 0);
    }

    /// <summary>
    ///     Same, for a video recorded here on request of a boss owner (remoteOwner != 0): instead of releasing a local
    ///     announcement, tells that owner the video is ready so it can release its own.
    /// </summary>
    /// <param name="key">Boss identity the video belongs to.</param>
    /// <param name="remoteOwner">Peer id of the boss owner, or 0 when the boss is owned by this client.</param>
    internal static void ReleaseDeath(string key, long remoteOwner)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ReleaseDeath", Number2,
                $"HitState.ReleaseDeath(key={key}, remoteOwner={remoteOwner})");
        }

        if (string.IsNullOrEmpty(key))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.ReleaseDeath:242", Number2,
                    $"HitState.ReleaseDeath: returns (line 242) - inputs (key={key}, remoteOwner={remoteOwner})");
            }

            return;
        }

        if (remoteOwner != 0)
        {
            ReadyToSend.Enqueue(new KeyValuePair<long, string>(remoteOwner, key));
        }
        else
        {
            Released.Enqueue(key);
        }
    }

    // ---------------------------------------------------------------- internals

    private static void AddDamage(string key, long user, long id, string prefab, string player, float dealt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.AddDamage", Number2,
                $"HitState.AddDamage(key={key}, user={user}, id={id}, prefab={prefab}, player={player}, " +
                $"dealt={dealt})");
        }

        if (BossIdentity.IsServerProcess())
        {
            BossAnnouncer.AddDamage(key, prefab, player, dealt);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.AddDamage:361", Number2,
                        $"HitState.AddDamage: returns (line 361) - inputs (key={key}, user={user}, id={id}, " +
                        $"prefab={prefab}, player={player}, dealt={dealt})");
                }

                return;
            }
        }

        PendingBoss pending;
        if (!Pending.TryGetValue(key, out pending))
        {
            pending = new PendingBoss { User = user, Id = id, Prefab = prefab };
            Pending[key] = pending;
        }

        float existing;
        pending.Damage.TryGetValue(player, out existing);
        pending.Damage[player] = existing + dealt;
    }

    private sealed class PendingBoss
    {
        internal readonly Dictionary<string, float> Damage = new(StringComparer.Ordinal);
        internal long Id;
        internal string Prefab;
        internal long User;
    }

    /// <summary>A boss death whose report is waiting for the boss video to be ready.</summary>
    private sealed class DeferredDeath
    {
        internal float Deadline;
        internal string HoverName;
        internal long Id;
        internal string Prefab;
        internal long User;
    }

    /// <summary>
    ///     The hit currently being applied to a tracked boss (between the RPC_Damage prefix and postfix). Killing a
    ///     boss can destroy its object inside RPC_Damage, after which its health/ZDO can no longer be read, so the
    ///     OnDeath patch finishes the job from this state when that happens.
    /// </summary>
    private sealed class HitState
    {
        internal Character Boss;
        internal bool Finalized;
        internal int Frame;
        internal float HealthBefore;
        internal HitData Hit;
    }
}
