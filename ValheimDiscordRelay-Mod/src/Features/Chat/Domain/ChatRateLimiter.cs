// ChatRateLimiter.cs - A player may send a burst of this many chat lines to Discord

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.Chat.Domain;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
internal static class ChatRateLimiter
{
    private const double Number30 = 30.0;
    private const double Number2 = 2d;

    /// <summary>A player may send a burst of this many chat lines to Discord ...</summary>
    private const double ChatBurst = 10.0;

    /// <summary>... and then this many per second on average (normal typing never gets near it).</summary>
    private const double ChatRefillPerSecond = 1.0;

    private const int MaxRememberedChatPeers = 128;

    // Only touched from the game's main thread (RPC handlers), so no lock is needed.
    private static readonly Dictionary<long, ChatBucket> ChatBuckets = new();

    /// <summary>Forgets every player's bucket (server shutdown).</summary>
    internal static void Reset()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("ChatRateLimiter.Reset", Number2,
                $"ChatRateLimiter.Reset: {ChatBuckets.Count} bucket(s) cleared");
        }

        ChatBuckets.Clear();
    }

    /// <summary>
    ///     Token-bucket limit per connected player (RPC path only; the host's own chat is not limited). Dropped lines
    ///     are logged at most once every 30 seconds per player.
    /// </summary>
    /// <param name="sender">The sending peer's uid.</param>
    /// <param name="playerName">The sender's character name, for the log line.</param>
    /// <returns>True if this chat line may be relayed.</returns>
    internal static bool Allow(long sender, string playerName)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"ChatBucket.Allow(sender={sender}, playerName={playerName})");
        }

        {
            bool allow = Allow(sender, playerName, DateTime.UtcNow, RelayDiagnostics.Warning);
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ChatBucket.Allow: returns {allow} (line 44)");
            }

            return allow;
        }
    }

    /// <summary>The same with the clock and the warning sink passed in (unit tests).</summary>
    internal static bool Allow(long sender, string playerName, DateTime now, Action<string> warn)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"ChatBucket.Allow(sender={sender}, playerName={playerName}, now={now}, warn={warn})");
        }

        ChatBucket bucket;
        if (!ChatBuckets.TryGetValue(sender, out bucket))
        {
            // Players come and go all week: start over rather than let the table grow without limit.
            if (ChatBuckets.Count >= MaxRememberedChatPeers)
            {
                ChatBuckets.Clear();
            }

            bucket = new ChatBucket();
            bucket.LastUtc = now;
            ChatBuckets[sender] = bucket;
        }

        double elapsed = Math.Max(0.0, (now - bucket.LastUtc).TotalSeconds);
        bucket.LastUtc = now;
        // Stryker disable once Arithmetic : the refill rate is 1.0 token per second, so * and / give the same number
        // (equivalent mutant)
        bucket.Tokens = Math.Min(ChatBurst, bucket.Tokens + elapsed * ChatRefillPerSecond);

        if (bucket.Tokens >= 1.0)
        {
            bucket.Tokens -= 1.0;
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"ChatBucket.Allow: returns true (line 72) - inputs (sender={sender}, " +
                        $"playerName={playerName}, now={now}, warn={warn})");
                }

                return true;
            }
        }

        if ((now - bucket.LastWarnUtc).TotalSeconds >= Number30)
        {
            bucket.LastWarnUtc = now;
            warn("Chat relay from '" + playerName + "' (" + sender +
                 ") is sending too fast; extra lines are not sent to Discord.");
        }

        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ChatBucket.Allow: returns false (line 81) - inputs (sender={sender}, playerName={playerName}, " +
                    $"now={now}, warn={warn})");
            }

            return false;
        }
    }

    private sealed class ChatBucket
    {
        internal DateTime LastUtc = DateTime.UtcNow;
        internal DateTime LastWarnUtc = DateTime.MinValue;
        internal double Tokens = ChatBurst;
    }
}
