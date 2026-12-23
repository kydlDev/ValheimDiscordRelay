// WebPAnimationMergerTests.cs - Joining the parallel encoder's parts into one animated WebP: the exact bytes of the ...

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Linq;
using System.Text;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Tests.Unit;

/// <summary>
///     Joining the parallel encoder's parts into one animated WebP: the exact bytes of the joined file, and the reason
///     for every part that is refused. The parts are built by hand (RIFF container, VP8X, ANIM and ANMF chunks).
/// </summary>
[TestFixture]
public class WebPAnimationMergerTests
{
    [SetUp]
    public void MakeFolder()
    {
        _folder = Path.Combine(TestContext.CurrentContext.WorkDirectory, "webp-merge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
    }

    [TearDown]
    public void RemoveFolder()
    {
        // a virus scanner may still hold a file that was written a moment ago
        for (int left = 20; Directory.Exists(_folder) && left > 0; left--)
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) when (left > 1)
            {
                Thread.Sleep(50);
            }
        }
    }

    private const byte Animated = 0x02;
    private const byte Alpha = 0x10;
    private static readonly byte[] Loop = { 1, 2, 3, 4, 5, 6 };

    private string _folder;

    private static byte[] Chunk(string id, params byte[] payload)
    {
        IEnumerable<byte> bytes = Encoding.ASCII.GetBytes(id).Concat(BitConverter.GetBytes((uint)payload.Length))
            .Concat(payload);
        return (payload.Length % 2 == 1 ? bytes.Concat(new byte[] { 0 }) : bytes).ToArray();
    }

    /// The canvas is 0x010203 + 1 wide and 0x040506 + 1 high unless a test says otherwise: all three bytes count.
    private static byte[] Header(byte flags = Animated, int width = 0x010204, int height = 0x040507)
    {
        byte[] w = BitConverter.GetBytes(width - 1);
        byte[] h = BitConverter.GetBytes(height - 1);
        return Chunk("VP8X", flags, 0, 0, 0, w[0], w[1], w[2], h[0], h[1], h[2]);
    }

    private static byte[] File(params byte[][] chunks)
    {
        byte[] body = Encoding.ASCII.GetBytes("WEBP").Concat(chunks.SelectMany(c => c)).ToArray();
        return Encoding.ASCII.GetBytes("RIFF").Concat(BitConverter.GetBytes((uint)body.Length)).Concat(body).ToArray();
    }

    private string Output => Path.Combine(_folder, "joined.webp");

    private string Merge(params byte[][] files)
    {
        var paths = new List<string>();
        foreach (byte[] file in files)
        {
            paths.Add(Path.Combine(_folder, "part" + paths.Count + ".webp"));
            System.IO.File.WriteAllBytes(paths[paths.Count - 1], file);
        }

        bool ok = WebPAnimationMerger.TryMerge(paths, Output, out string error);
        Assert.That(ok, Is.EqualTo(error == null), "a reason is given exactly when the merge failed");
        return error;
    }

    [Test]
    public void TwoParts_BecomeOneFileWithEveryFrameInOrder()
    {
        byte[] odd = Chunk("ANMF", 11, 12, 13);
        byte[] even = Chunk("ANMF", 21, 22, 23, 24);
        byte[] last = Chunk("ANMF", 31);

        string error = Merge(File(Header(), Chunk("ANIM", Loop), odd, even),
            File(Header(Animated | Alpha), Chunk("ANIM", 9, 9, 9, 9, 9, 9), Chunk("EXIF", 7, 7, 7), last));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error, Is.Null);
            // the loop settings of the first part, the flags of all parts, no chunk that is not a frame
            Assert.That(System.IO.File.ReadAllBytes(Output),
                Is.EqualTo(File(Header(Animated | Alpha), Chunk("ANIM", Loop), odd, even, last)));
        }
    }

    [Test]
    public void ALongerLoopChunk_IsCutToItsSixBytes()
    {
        byte[] frame = Chunk("ANMF", 1, 2);

        string error = Merge(File(Header(), Chunk("ANIM", 1, 2, 3, 4, 5, 6, 7, 8), frame));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error, Is.Null);
            Assert.That(System.IO.File.ReadAllBytes(Output),
                Is.EqualTo(File(Header(), Chunk("ANIM", Loop), frame)));
        }
    }

    [Test]
    public void BytesAfterTheRiffSize_AreNotRead()
    {
        byte[] part = File(Header(), Chunk("ANIM", Loop), Chunk("ANMF", 1, 2));

        string error = Merge(part.Concat(Chunk("ANMF", 3, 4)).ToArray());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error, Is.Null);
            Assert.That(System.IO.File.ReadAllBytes(Output), Is.EqualTo(part));
        }
    }

    [Test]
    public void NoParts_AreRefused()
    {
        bool none = WebPAnimationMerger.TryMerge(null, Output, out string noneError);
        bool empty = WebPAnimationMerger.TryMerge(Array.Empty<string>(), Output, out string emptyError);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(none || empty, Is.False);
            Assert.That(noneError, Is.EqualTo("no parts were supplied"));
            Assert.That(emptyError, Is.EqualTo("no parts were supplied"));
            Assert.That(System.IO.File.Exists(Output), Is.False);
        }
    }

    [Test]
    public void AFileThatIsNoWebP_IsRefusedWithItsNumber()
    {
        byte[] good = File(Header(), Chunk("ANIM", Loop), Chunk("ANMF", 1, 2));
        byte[] wrongStart = (byte[])good.Clone();
        wrongStart[0] = (byte)'X';
        byte[] wrongKind = (byte[])good.Clone();
        wrongKind[8] = (byte)'X';

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Merge(good, wrongStart), Is.EqualTo("part 1 is not a RIFF/WebP file"));
            Assert.That(Merge(wrongKind), Is.EqualTo("part 0 is not a RIFF/WebP file"));
            Assert.That(Merge(good.Take(11).ToArray()), Is.EqualTo("part 0 is not a RIFF/WebP file"));
            Assert.That(Merge(good.Take(12).ToArray()), Is.EqualTo("part 0 has no VP8X header"));
        }
    }

    [Test]
    public void APartWithAMissingOrBrokenChunk_IsRefusedWithTheReason()
    {
        byte[] loop = Chunk("ANIM", Loop);
        byte[] frame = Chunk("ANMF", 1, 2);
        byte[] whole = File(Header(), loop, frame);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Merge(File(loop, frame)), Is.EqualTo("part 0 has no VP8X header"));
            Assert.That(Merge(File(Header(), loop)), Is.EqualTo("part 0 contains no frames"));
            Assert.That(Merge(File(Header(), frame)), Is.EqualTo("the first part has no ANIM chunk"));
            Assert.That(Merge(File(Header(), Chunk("ANIM", 1, 2, 3, 4), frame)),
                Is.EqualTo("the first part has no ANIM chunk"));
            Assert.That(Merge(File(Header(Alpha), loop, frame)), Is.EqualTo("part 0 is not an animation"));
            Assert.That(Merge(File(Chunk("VP8X", Animated, 0, 0, 0, 1, 0, 0, 1), loop, frame)),
                Is.EqualTo("part 0 has a malformed VP8X chunk"));
            Assert.That(Merge(whole.Take(whole.Length - 1).ToArray()), Is.EqualTo("part 0 has a truncated chunk"));
        }
    }

    [Test]
    public void APartWithAnotherCanvas_IsRefusedWithBothSizes()
    {
        byte[] loop = Chunk("ANIM", Loop);
        byte[] frame = Chunk("ANMF", 1, 2);
        byte[] first = File(Header(Animated, 640, 360), loop, frame);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Merge(first, File(Header(Animated, 641, 360), loop, frame)),
                Is.EqualTo("part 1 has a different canvas size (641x360 instead of 640x360)"));
            Assert.That(Merge(first, File(Header(Animated, 640, 361), loop, frame)),
                Is.EqualTo("part 1 has a different canvas size (640x361 instead of 640x360)"));
        }
    }

    [Test]
    public void APartThatCannotBeRead_GivesTheReasonAndLeavesNoOutput()
    {
        System.IO.File.WriteAllText(Output, "half a file of an earlier try");

        bool ok = WebPAnimationMerger.TryMerge(new[] { Path.Combine(_folder, "missing.webp") }, Output,
            out string error);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("missing.webp"));
            Assert.That(System.IO.File.Exists(Output), Is.False);
        }
    }

    [Test]
    public void AnOutputThatCannotBeRemoved_DoesNotHideTheReason()
    {
        using FileStream held = new(Output, FileMode.Create, FileAccess.Write, FileShare.None);

        bool ok = WebPAnimationMerger.TryMerge(new[] { Path.Combine(_folder, "missing.webp") }, Output,
            out string error);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok, Is.False);
            Assert.That(error, Does.Contain("missing.webp"));
            Assert.That(held.CanWrite, Is.True);
        }
    }
}
