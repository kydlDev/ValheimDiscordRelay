// RelayPropertyTests.cs - Property tests (FsCheck): text limits, chat limit and quote picker hold for any input

using System;
using System.Collections.Generic;
using System.Linq;
using FsCheck;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Chat.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Domain;
using Random = System.Random;

namespace ValheimDiscordRelay.Tests.Unit;

/// <summary>
///     Property tests (FsCheck): a cut text fits and never holds half an emoji, no player sends more chat lines than
///     the limit allows, and a quote does not come back too soon.
/// </summary>
[TestFixture]
public class RelayPropertyTests
{
    private const int Player = 7;
    private static readonly string[] Pieces = { "a", " ", "é", "\n", "\U0001F480", "\U0001F525", "ß" };

    private static readonly Gen<string> Texts = Gen.ArrayOf(Gen.Elements(Pieces)).Select(p => string.Concat(p));

    private static bool HasHalfAnEmoji(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    [Test]
    public void ACutText_Fits_StartsLikeTheText_AndHasNoHalfEmoji()
    {
        Props.Check(Prop.ForAll(Texts.ToArbitrary(), Gen.Choose(2, 40).ToArbitrary(), (text, max) =>
        {
            string cut = TextLimit.WithEllipsis(text, max);
            bool start = cut == text || (cut.EndsWith("\u2026", StringComparison.Ordinal) &&
                                         text.StartsWith(cut.Substring(0, cut.Length - 1), StringComparison.Ordinal));
            return cut.Length <= max && start && !HasHalfAnEmoji(cut);
        }));
    }

    [Test]
    public void ChatLines_NeverExceedTheBurstPlusOnePerSecond()
    {
        var pauses = Gen.ArrayOf(200, Gen.Choose(0, 1500));
        Props.Check(Prop.ForAll(pauses.ToArbitrary(), waits =>
        {
            ChatRateLimiter.Reset();
            var start = DateTimeOffset.FromUnixTimeSeconds(1_000_000);
            DateTimeOffset now = start;
            int sent = 0;
            foreach (int wait in waits)
            {
                now = now.AddMilliseconds(wait);
                sent += ChatRateLimiter.Allow(Player, "Player", now, _ => { }) ? 1 : 0;
            }

            return sent >= Math.Min(10, waits.Length) && sent <= 10 + (now - start).TotalSeconds + 0.001;
        }));
    }

    [Test]
    public void AQuote_DoesNotComeBackBeforeSevenOthers()
    {
        Props.Check(Prop.ForAll(Gen.Choose(1, 40).ToArbitrary(), Arb.Default.Int32(), (count, seed) =>
        {
            var random = new Random(seed);
            var picker = new RecentPicker();
            var picks = new List<int>();
            for (int i = 0; i < 100; i++)
            {
                picks.Add(picker.Next(count, random));
            }

            int apart = Math.Min(RecentPicker.Window, count - 1);
            return picks.All(p => p >= 0 && p < count) &&
                   picks.Select((p, i) => picks.Skip(i + 1).Take(apart).All(next => next != p)).All(ok => ok);
        }));
    }
}
