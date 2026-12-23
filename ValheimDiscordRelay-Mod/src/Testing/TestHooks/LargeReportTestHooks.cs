// LargeReportTestHooks.cs - TEST ONLY: thousands of hits and a report of a hundred players, what does it cost?

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;
using ValheimDiscordRelay.Presentation.Report;

namespace ValheimDiscordRelay.Testing.TestHooks;

/// <summary>
///     TEST ONLY (user 2026-12-23: every mod gets tests with large amounts). Hits every creature near the player once
///     per frame, as the weekly report counts every hit, and builds the report of a very full server. Nothing is sent
///     to Discord.
/// </summary>
internal static class LargeReportTestHooks
{
    private const float SearchMetres = 60f;
    private const float PhaseSeconds = 5f;
    private const float HitDamage = 0.1f;
    private const float MillisecondsPerSecond = 1000f;
    private const int KillsPerMob = 25;
    private const int DeathsPerCause = 3;
    private const int MobHitDamage = 40;
    private static readonly List<float> Before = new();
    private static readonly List<float> During = new();
    private static readonly List<float> After = new();
    private static List<Character> _creatures = new();
    private static bool _running;
    private static int _hits;

    /// Starts the hits. Expected outcome: "started with N creature(s)".
    [TestHook("valheimdiscordrelay.large.hits")]
    private static string BeginHits(int hits)
    {
        Player player = Player.m_localPlayer;
        string text = "Failed: no player or already running";
        if (!_running && player != null)
        {
            Vector3 centre = player.transform.position;
            _creatures = Character.GetAllCharacters()
                .Where(c => !c.IsPlayer() && !c.IsDead() &&
                            Vector3.Distance(c.transform.position, centre) < SearchMetres)
                .ToList();
            Before.Clear();
            During.Clear();
            After.Clear();
            _hits = 0;
            _running = true;
            player.StartCoroutine(Run(player, hits));
            text = $"started with {_creatures.Count} creature(s)";
        }

        ModLog.Info("LargeReport: " + text);
        return text;
    }

    /// Is the test over?
    [TestHook("valheimdiscordrelay.large.done")]
    private static bool Done()
    {
        bool done = !_running && After.Count > 0;
        ModLog.Verbose($"LargeReport.Done: returns {done}");
        return done;
    }

    /// The frame times in milliseconds before, during and after the hits.
    [TestHook("valheimdiscordrelay.large.result")]
    private static string Result()
    {
        string text = $"{_hits} hits; before {Describe(Before)}; during {Describe(During)}; after {Describe(After)}";
        ModLog.Info("LargeReport result, frame ms: " + text);
        return text;
    }

    /// Builds the window data, the network package and the Discord messages of a full server. Nothing is sent.
    [TestHook("valheimdiscordrelay.large.report")]
    private static string Report(int players, int mobs)
    {
        string withLog = TimeReport(players, mobs);
        Func<bool> debugOn = RuleLog.DebugOn;
        string withoutLog;
        try
        {
            // Players have the debug log off: this is what they pay.
            RuleLog.DebugOn = () => false;
            withoutLog = TimeReport(players, mobs);
        }
        finally
        {
            RuleLog.DebugOn = debugOn;
        }

        string text = $"debug log on: {withLog}; debug log off: {withoutLog}";
        ModLog.Info("LargeReport: " + text);
        return text;
    }

    private static string TimeReport(int players, int mobs)
    {
        ReportSnapshot snapshot = FullServer(players, mobs);
        var watch = Stopwatch.StartNew();
        ReportWindowData data = ReportSnapshotCodec.FromSnapshot(snapshot, "Large", snapshot.EndUtc);
        double window = watch.Elapsed.TotalMilliseconds;
        var package = new ZPackage();
        ReportSnapshotCodec.Write(package, data);
        double write = watch.Elapsed.TotalMilliseconds - window;
        int bytes = package.Size();
        package.SetPos(0);
        ReportSnapshotCodec.Read(package);
        double read = watch.Elapsed.TotalMilliseconds - window - write;
        List<string> messages = ReportEmbedBuilder.BuildMessages(snapshot, "Large", true);
        double discord = watch.Elapsed.TotalMilliseconds - window - write - read;
        string text = string.Format(CultureInfo.InvariantCulture,
            "{0} players, {1} mobs: window {2:0.0} ms, write {3:0.0} ms, {4} bytes, read {5:0.0} ms, {6} messages " +
            "{7:0.0} ms", players, mobs, window, write, bytes, read, messages.Count, discord);
        ModLog.Verbose("LargeReport.TimeReport: returns " + text);
        return text;
    }

    private static ReportSnapshot FullServer(int players, int mobs)
    {
        const int daysOfAReport = 7;
        DateTimeOffset now = KyClock.UtcNow;
        var snapshot = new ReportSnapshot { EndUtc = now, StartUtc = now.AddDays(-daysOfAReport) };
        for (int i = 0; i < players; i++)
        {
            var player = new ReportPlayer
            {
                Name = "Player " + i,
                Joined = true,
                Damage = i * MobHitDamage,
                Deaths = DeathsPerCause * mobs,
                MobKills = KillsPerMob * mobs,
                HighestHitDamage = MobHitDamage + i,
                HighestHitEnemy = "Mob 1"
            };
            for (int k = 0; k < mobs; k++)
            {
                string mob = "Mob " + k;
                player.MobKillsByType[mob] = KillsPerMob + i;
                player.MobBestHits[mob] = MobHitDamage + i + k;
                player.DeathsByMob[mob] = DeathsPerCause;
                player.DeathCauses[mob] = DeathsPerCause;
                player.DeathCauseHits[mob] = new ReportDeathHit { Damage = MobHitDamage + k, Type = "Slash" };
                snapshot.MobKillsByType[mob] = KillsPerMob * players;
                snapshot.DeathsByMob[mob] = DeathsPerCause * players;
                snapshot.DeathCauses[mob] = DeathsPerCause * players;
            }

            snapshot.Players.Add(player);
        }

        ModLog.Verbose($"LargeReport.FullServer: returns {snapshot.Players.Count} players");
        return snapshot;
    }

    private static IEnumerator Run(Player player, int hits)
    {
        yield return Watch(Before);
        while (_hits < hits && _creatures.Count > 0)
        {
            foreach (Character creature in _creatures.Where(c => c != null && !c.IsDead()))
            {
                var hit = new HitData
                {
                    m_damage = new HitData.DamageTypes { m_damage = HitDamage },
                    m_point = creature.GetCenterPoint()
                };
                hit.SetAttacker(player);
                creature.Damage(hit);
                _hits++;
            }

            yield return null;
            During.Add(Time.unscaledDeltaTime * MillisecondsPerSecond);
            if (During.Count > hits)
            {
                break; // every creature died: no hit is counted any more
            }
        }

        yield return Watch(After);
        _running = false;
        ModLog.Info($"LargeReport: over after {_hits} hits");
    }

    private static IEnumerator Watch(List<float> frames)
    {
        ModLog.Verbose($"LargeReport.Watch: {PhaseSeconds} s");
        float end = Time.unscaledTime + PhaseSeconds;
        while (Time.unscaledTime < end)
        {
            yield return null;
            frames.Add(Time.unscaledDeltaTime * MillisecondsPerSecond);
        }
    }

    private static string Describe(List<float> frames)
    {
        string text = frames.Count == 0
            ? "no frames"
            : string.Format(CultureInfo.InvariantCulture, "{0:0.00} (longest {1:0.0})", frames.Average(), frames.Max());
        ModLog.Verbose($"LargeReport.Describe: returns {text}");
        return text;
    }
}
