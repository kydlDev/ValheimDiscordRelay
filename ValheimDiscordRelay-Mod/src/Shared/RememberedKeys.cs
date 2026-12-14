// RememberedKeys.cs - A small "already handled" memory for the server: the keys of boss objects whose death ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared;

/// <summary>
///     A small "already handled" memory for the server: the keys of boss objects whose death was already announced or
///     counted, so the same death reported twice (for example again after a server restart) is not handled twice. It
///     keeps the newest <c>capacity</c> keys, remembers when each one was added, and gives the entries back oldest
///     first so the owner can save them to disk and load them again. A key older than <c>maxAge</c> is not loaded
///     again: a repeated report of a death only makes sense shortly after the death, and a key must not silence a boss
///     for ever when a world is restored from an older backup (the boss object then has the same key again). Not
///     thread-safe: the owner locks around every call, as it does for its other data.
/// </summary>
[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed class RememberedKeys
{
    private const double Number2 = 2d;

    /// <summary>The longest key accepted when loading from disk.</summary>
    private const int MaxKeyChars = 128;

    private readonly int _capacity;
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private readonly TimeSpan _maxAge;
    private readonly Queue<KeyValuePair<string, DateTime>> _order = new();

    /// <param name="capacity">How many keys to keep; the oldest is forgotten first.</param>
    /// <param name="maxAge">Keys older than this are not loaded back from disk.</param>
    internal RememberedKeys(int capacity, TimeSpan maxAge)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"RememberedKeys.RememberedKeys(capacity={capacity}, maxAge={maxAge})");
        }

        _capacity = Math.Max(1, capacity);
        _maxAge = maxAge;
    }

    /// <summary>The keys in memory, oldest first, each with the UTC time it was added.</summary>
    internal IEnumerable<KeyValuePair<string, DateTime>> Entries => _order;

    internal bool Contains(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RememberedKeys.Contains", Number2, $"RememberedKeys.Contains(key={key})");
        }

        {
            bool contains = key != null && _keys.Contains(key);
            if (RuleLog.IsOn())
            {
                ModLog.Every("RememberedKeys.Contains:48", Number2,
                    $"RememberedKeys.Contains: returns {contains} (line 48)");
            }

            return contains;
        }
    }

    /// <summary>Remembers a key as of now.</summary>
    /// <returns>
    ///     True if the key was new; false if it was already remembered (the caller should then do nothing).
    /// </returns>
    internal bool Add(string key)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RememberedKeys.Add", Number2, $"RememberedKeys.Add(key={key})");
        }

        {
            bool add = Add(key, DateTime.UtcNow);
            if (RuleLog.IsOn())
            {
                ModLog.Every("RememberedKeys.Add:56", Number2, $"RememberedKeys.Add: returns {add} (line 56)");
            }

            return add;
        }
    }

    private bool Add(string key, DateTime whenUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RememberedKeys.Add", Number2, $"RememberedKeys.Add(key={key}, whenUtc={whenUtc})");
        }

        if (string.IsNullOrEmpty(key) || !_keys.Add(key))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RememberedKeys.Add:63", Number2,
                    $"RememberedKeys.Add: returns false (line 63) - inputs (key={key}, whenUtc={whenUtc})");
            }

            return false;
        }

        _order.Enqueue(new KeyValuePair<string, DateTime>(key, whenUtc));
        while (_order.Count > _capacity)
        {
            _keys.Remove(_order.Dequeue().Key);
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("RememberedKeys.Add:69", Number2,
                    $"RememberedKeys.Add: returns true (line 69) - inputs (key={key}, whenUtc={whenUtc})");
            }

            return true;
        }
    }

    internal void Clear()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RememberedKeys.Clear", Number2, $"RememberedKeys.Clear: _keys={_keys}, _order={_order}");
        }

        _keys.Clear();
        _order.Clear();
    }

    /// <summary>
    ///     Loads one saved entry. Call it for the saved entries in file order (oldest first).
    /// </summary>
    /// <param name="key">The key as saved.</param>
    /// <param name="timeText">
    ///     The time the key was added, in the round-trip ("O") format written by <see cref="FormatTime" />.
    /// </param>
    /// <returns>
    ///     True if the entry was loaded; false if it is empty, too long, unreadable, too old, or already known.
    /// </returns>
    internal bool TryLoad(string key, string timeText)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"RememberedKeys.TryLoad(key={key}, timeText={timeText})");
        }

        if (string.IsNullOrEmpty(key) || key.Length > MaxKeyChars)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"RememberedKeys.TryLoad: returns false (line 89) - inputs (key={key}, timeText={timeText})");
            }

            return false;
        }

        DateTime when;
        if (!DateTime.TryParse(
                timeText == null ? null : timeText.Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out when))
        {
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Verbose(
                        $"RememberedKeys.TryLoad: returns false (line 98) - inputs (key={key}, timeText={timeText})");
                }

                return false;
            }
        }

        DateTime now = DateTime.UtcNow;
        if (when > now)
        {
            when = now; // the clock went back: count the entry as added now
        }

        if (now - when > _maxAge)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Verbose(
                    $"RememberedKeys.TryLoad: returns false (line 106) - inputs (key={key}, timeText={timeText})");
            }

            return false;
        }

        {
            bool add = Add(key, when);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"RememberedKeys.TryLoad: returns {add} (line 108)");
            }

            return add;
        }
    }

    /// <summary>The text written to disk for a time, read back by <see cref="TryLoad" />.</summary>
    internal static string FormatTime(DateTime whenUtc)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RememberedKeys.FormatTime", Number2, $"RememberedKeys.FormatTime(whenUtc={whenUtc})");
        }

        {
            string formatTime = whenUtc.ToString("O", CultureInfo.InvariantCulture);
            if (RuleLog.IsOn())
            {
                ModLog.Every("RememberedKeys.FormatTime:115", Number2,
                    $"RememberedKeys.FormatTime: returns {formatTime} (line 115)");
            }

            return formatTime;
        }
    }
}
