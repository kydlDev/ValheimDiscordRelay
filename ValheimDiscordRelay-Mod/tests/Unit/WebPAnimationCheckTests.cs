// WebPAnimationCheckTests.cs - The planned length of a clip, which the finished animation is checked against

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Tests.Unit;

/// <summary>The planned length of a clip, which the finished animation is checked against.</summary>
[TestFixture]
public class WebPAnimationCheckTests
{
    [Test]
    public void ThePlannedLength_IsTheSumOfTheFrameDurations()
    {
        var frames = new List<StagedFrame>
        {
            new("a.jpg", 33),
            new("b.jpg", 66),
            new("c.jpg", 500)
        };

        Assert.That(WebPAnimationCheck.TotalDurationMs(frames), Is.EqualTo(599));
    }

    [Test]
    public void NoFrames_HaveNoLength()
    {
        Assert.That(WebPAnimationCheck.TotalDurationMs(new List<StagedFrame>()), Is.Zero);
    }

    [Test]
    public void ALongClip_DoesNotOverflow()
    {
        var frames = new List<StagedFrame>();
        for (int i = 0; i < 50000; i++)
        {
            frames.Add(new StagedFrame("f.jpg", FrameTiming.MaxFrameDurationMs));
        }

        Assert.That(WebPAnimationCheck.TotalDurationMs(frames), Is.EqualTo(25_000_000L));
    }

    // every text is new: the log writes the same line only once within some seconds
    private static int _nextDuration = 200;

    private static string File(params int[] durations)
    {
        var body = new List<byte>(Encoding.ASCII.GetBytes("WEBP"));
        foreach (int duration in durations)
        {
            body.AddRange(Encoding.ASCII.GetBytes("ANMF"));
            body.AddRange(BitConverter.GetBytes(16u));
            body.AddRange(new byte[12]);
            body.AddRange(BitConverter.GetBytes((uint)duration)); // three bytes of duration, one flag byte
        }

        var file = new List<byte>(Encoding.ASCII.GetBytes("RIFF"));
        file.AddRange(BitConverter.GetBytes((uint)body.Count));
        file.AddRange(body);
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N") + ".webp");
        System.IO.File.WriteAllBytes(path, file.ToArray());
        return path;
    }

    [TestCase(0, true)]
    [TestCase(5, true)]
    [TestCase(-5, true)]
    [TestCase(6, false)]
    [TestCase(-6, false)]
    public void TheWrittenFile_IsAsLongAsPlanned_WithinFiveMilliseconds(int off, bool confirmed)
    {
        int planned = _nextDuration++;
        string path = File(planned, planned + off);
        try
        {
            using var log = new RelayLogCapture();
            var frames = new List<StagedFrame> { new("a.jpg", planned), new("b.jpg", planned) };

            bool result = WebPAnimationCheck.CheckLength(path, frames);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result, Is.EqualTo(confirmed));
                Assert.That(log.Lines, Has.Some.Contains("read back: frames=2 of 2, length=" + (2 * planned + off))
                    .And.Some.Contains("expected " + 2 * planned + " ms"));
                // a check that is right is written once in half a minute only
                Assert.That(confirmed || log.Lines.Exists(line => line.Contains("OFF: WebP animation length = " +
                                                                                (2 * planned + off) + " ms")),
                    Is.True, string.Join("\n", log.Lines));
            }
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Test]
    public void AMissingFile_IsNotConfirmed_AndSaidInTheLog()
    {
        using var log = new RelayLogCapture();
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N") + ".webp");

        bool result = WebPAnimationCheck.CheckLength(path, new List<StagedFrame>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.False);
            Assert.That(log.Lines, Has.Some.Contains("Could not read the WebP animation back"));
        }
    }

    [Test]
    public void AFileThatCannotBeOpened_IsNotConfirmed_AndSaidInTheLog()
    {
        using var log = new RelayLogCapture();
        // a folder cannot be opened as a file
        string folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            bool result = WebPAnimationCheck.CheckLength(folder, new List<StagedFrame>());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(result, Is.False);
                Assert.That(log.Lines, Has.Some.Contains("Could not open the WebP animation"));
            }
        }
        finally
        {
            Directory.Delete(folder);
        }
    }
}
