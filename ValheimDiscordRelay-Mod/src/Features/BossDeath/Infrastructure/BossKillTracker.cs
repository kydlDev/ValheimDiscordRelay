// BossKillTracker.cs - Runs in the game that currently OWNS a boss (Valheim only executes damage and death on ...

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
            ModLog.Every("HitState.BeginDamage", LogSeconds, $"HitState.BeginDamage(character={character}, hit={hit})");
        }

        _current = null;

        if (!BossIdentity.IsTrackableBoss(character))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.BeginDamage:94", LogSeconds,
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
            ModLog.Every("HitState.EndDamage", LogSeconds, $"HitState.EndDamage(boss={boss})");
        }

        HitState state = _current;
        _current = null;

        if (state == null || state.Finalized || !ReferenceEquals(state.Boss, boss))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.EndDamage:115", LogSeconds,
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
        HitState state = _current;
        bool creature = character != null && !(character is Player);
        bool ownHit = creature && IsOpenHitOn(state, character);
        if (ownHit)
        {
            state.Finalized = true;
            ProcessHit(state, true);
        }

        bool watching = BossConfig.ClientOn && BossConfig.On;
        bool otherDeath = creature && !ownHit && watching;
        bool reported = otherDeath && IsOwnBoss(character) && ReportOwnBoss(character);
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.OnNativeDeath", LogSeconds,
                $"HitState.OnNativeDeath(character={character}): own hit={ownHit}, reported={reported}");
        }
    }

    /// <summary>Expected outcome: true when the hit that is worked on right now is the one that killed it.</summary>
    private static bool IsOpenHitOn(HitState state, Character character)
    {
        bool open = state != null && !state.Finalized && ReferenceEquals(state.Boss, character) &&
                    state.Frame == Time.frameCount;
        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.IsOpenHitOn", LogSeconds, $"HitState.IsOpenHitOn(character={character}): {open}");
        }

        return open;
    }

    /// <summary>Expected outcome: true for a boss this game owns; false when it cannot be asked any more.</summary>
    private static bool IsOwnBoss(Character character)
    {
        bool own;
        try
        {
            own = character.IsBoss() && character.IsOwner();
        }
        catch (Exception caught)
        {
            RuleLog.Verbose($"BossKillTracker.IsOwnBoss: caught {caught.GetType().FullName}: {caught.Message}");
            own = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.IsOwnBoss", LogSeconds, $"HitState.IsOwnBoss(character={character}): returns {own}");
        }

        return own;
    }

    /// <summary>Expected outcome: true when the boss has an identity and its death was reported.</summary>
    private static bool ReportOwnBoss(Character character)
    {
        string key;
        long user;
        long id;
        string prefab;
        bool known = BossIdentity.TryGetIdentity(character, out key, out user, out id, out prefab);
        if (known)
        {
            ReportDeath(character, key, user, id, prefab);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ReportOwnBoss", LogSeconds,
                $"HitState.ReportOwnBoss(character={character}): returns {known} (key={key})");
        }

        return known;
    }

    /// <summary>
    ///     Credits the health this hit removed to the attacking player and reports the death if the boss died.
    /// </summary>
    /// <param name="state">The hit being applied.</param>
    /// <param name="dying">True when called from the OnDeath patch, i.e. the boss is certainly dying.</param>
    private static void ProcessHit(HitState state, bool dying)
    {
        string key;
        long user;
        long id;
        string prefab;
        bool known = BossIdentity.TryGetIdentity(state.Boss, out key, out user, out id, out prefab);
        if (known)
        {
            float healthAfter = state.Boss.GetHealth();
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

            NoteAttackerOf(state, key, player, dealt > 0f || dying);
            if (dying || healthAfter <= 0f)
            {
                ReportDeath(state.Boss, key, user, id, prefab);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.ProcessHit", LogSeconds,
                $"HitState.ProcessHit(state={state}, dying={dying}): known={known}, key={key}");
        }
    }

    private static void NoteAttackerOf(HitState state, string key, string player, bool counts)
    {
        if (player != null && counts)
        {
            NoteLastAttacker(key, player, state.Hit);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("HitState.NoteAttackerOf", LogSeconds,
                $"HitState.NoteAttackerOf(key={key}, player={player}, counts={counts})");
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
                ModLog.Every("HitState.Tick:206", LogSeconds,
                    $"HitState.Tick: returns (line 206) - when Pending.Count == 0: Pending.Count={Pending.Count}");
            }

            return;
        }

        float now = Time.unscaledTime;
        if (now < _nextFlushTime)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.Tick:210", LogSeconds,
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
            ModLog.Every("HitState.ReleaseDeath", LogSeconds, $"HitState.ReleaseDeath(key={key})");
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
            ModLog.Every("HitState.ReleaseDeath", LogSeconds,
                $"HitState.ReleaseDeath(key={key}, remoteOwner={remoteOwner})");
        }

        if (string.IsNullOrEmpty(key))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("HitState.ReleaseDeath:242", LogSeconds,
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
            ModLog.Every("HitState.AddDamage", LogSeconds,
                $"HitState.AddDamage(key={key}, user={user}, id={id}, prefab={prefab}, player={player}, " +
                $"dealt={dealt})");
        }

        if (BossIdentity.IsServerProcess())
        {
            BossAnnouncer.AddDamage(key, prefab, player, dealt);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("HitState.AddDamage:361", LogSeconds,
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
