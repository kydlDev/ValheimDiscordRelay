// WallClock.cs - The one place that reads the wall clock; tests replace it to run on a fixed time

using System;

namespace ValheimDiscordRelay.Core;

/// <summary>
///     The wall clock of the mod. All code asks this class for the time (never DateTime.Now / UtcNow directly), so the
///     unit and integration tests can set a fixed time through <see cref="Source" /> and the report, rate limit and
///     capture code stay testable.
/// </summary>
internal static class WallClock
{
    /// <summary>Where the time comes from. The default reads the system clock; tests assign a fixed time.</summary>
    internal static Func<DateTimeOffset> Source { get; set; } = ReadSystemClock;

    /// <summary>Expected outcome: the current time as UTC (offset zero).</summary>
    internal static DateTimeOffset UtcNow
    {
        get
        {
            DateTimeOffset now = Source().ToUniversalTime();
            RuleLog.Verbose($"WallClock.UtcNow: returns {now:O}");
            return now;
        }
    }

    /// <summary>Expected outcome: the current time in the player's local time zone.</summary>
    internal static DateTimeOffset Now
    {
        get
        {
            DateTimeOffset now = Source().ToLocalTime();
            RuleLog.Verbose($"WallClock.Now: returns {now:O}");
            return now;
        }
    }

    private static DateTimeOffset ReadSystemClock()
    {
        DateTimeOffset system = DateTimeOffset.UtcNow;
        RuleLog.Verbose($"WallClock.ReadSystemClock: returns {system:O}");
        return system;
    }
}
