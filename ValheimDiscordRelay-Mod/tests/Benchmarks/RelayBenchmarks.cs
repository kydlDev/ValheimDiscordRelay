using System;
using BenchmarkDotNet.Attributes;
using ValheimDiscordRelay.Features.Chat.Domain;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;

namespace ValheimDiscordRelay.Benchmarks;

/// <summary>Relay rules that run per chat line, per death, and per captured frame of a clip.</summary>
// Runs: every frame
[MemoryDiagnoser]
public class RelayBenchmarks
{
    private static readonly Action<string> _noWarn = s => { };
    private DateTimeOffset _now;
    private RecentPicker _picker;
    private Random _random;
    private CaptureScheduler _scheduler;
    private double _t;
    private float[] _times;

    [Params(12, 200)] public int Quotes { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _picker = new RecentPicker();
        _random = new Random(5);
        _scheduler = new CaptureScheduler();
        _now = new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);
        _times = new float[90];
        for (int i = 0; i < _times.Length; i++)
        {
            _times[i] = i / 30f;
        }
    }

    [Benchmark]
    public int PickQuote()
    {
        return _picker.Next(Quotes, _random);
    }

    [Benchmark]
    public bool ChatAllow()
    {
        _now = _now.AddSeconds(2); // the sender stays within its allowance
        return ChatRateLimiter.Allow(42, "Kydl", _now, _noWarn);
    }

    [Benchmark]
    public bool CaptureBeginEnd()
    {
        _t += 0.05;
        bool ok = _scheduler.TryBegin(_t, 20);
        if (ok)
        {
            _scheduler.End();
        }

        return ok;
    }

    [Benchmark]
    public int ClipDurations()
    {
        return FrameTiming.ComputeDurationsMs(_times, 30).Length;
    }
}
