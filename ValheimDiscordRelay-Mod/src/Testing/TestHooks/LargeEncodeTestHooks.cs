// LargeEncodeTestHooks.cs - TEST ONLY: what does encoding video frames and a screenshot cost the main thread?

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Shared.Capture;
using Random = System.Random;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Testing.TestHooks;

/// <summary>
///     TEST ONLY (user 2026-12-23: every mod gets tests with large amounts). Encodes many video frames the old way (on
///     the main thread, through a texture) and the way the mod does it now (on a worker thread), and one picture of the
///     whole screen as PNG. Compares the result of both ways. Nothing is sent to Discord.
/// </summary>
internal static class LargeEncodeTestHooks
{
    private const int Width = 960;
    private const int Height = 540;
    private const int JpegQuality = 85;
    private const int Channels = 3;
    private const int NoiseRange = 24;
    private const int NoiseShift = 65536;
    private const uint NoiseFactor = 1103515245;
    private const float GiveUpSeconds = 30f;
    private static readonly List<double> OldMs = new();
    private static readonly List<double> NewMs = new();
    private static string _result = string.Empty;
    private static int _stored;
    private static int _released;
    private static int _storedBytes;

    /// Starts encoding this many frames, one per game frame. Expected outcome: "started".
    [TestHook("valheimdiscordrelay.encode.start")]
    private static string Begin(int frames)
    {
        Player player = Player.m_localPlayer;
        string text = "Failed: no player";
        if (player != null)
        {
            OldMs.Clear();
            NewMs.Clear();
            _result = string.Empty;
            _stored = 0;
            _released = 0;
            _storedBytes = 0;
            player.StartCoroutine(Run(frames));
            text = "started";
        }

        ModLog.Info("LargeEncode: " + text);
        return text;
    }

    /// Is the test over?
    [TestHook("valheimdiscordrelay.encode.done")]
    private static bool Done()
    {
        bool done = _result.Length > 0;
        ModLog.Verbose($"LargeEncode.Done: returns {done}");
        return done;
    }

    /// The main-thread milliseconds per frame, and whether every frame arrived.
    [TestHook("valheimdiscordrelay.encode.result")]
    private static string Result()
    {
        ModLog.Info("LargeEncode result: " + _result);
        return _result;
    }

    private static IEnumerator Run(int frames)
    {
        byte[] pixels = Picture(Width, Height);
        var texture = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        int oldBytes = 0;
        for (int i = 0; i < frames; i++)
        {
            yield return null;
            var watch = Stopwatch.StartNew();
            texture.LoadRawTextureData(pixels);
            texture.Apply(false, false);
            oldBytes = texture.EncodeToJPG(JpegQuality).Length;
            OldMs.Add(watch.Elapsed.TotalMilliseconds);
        }

        Object.Destroy(texture);
        for (int i = 0; i < frames; i++)
        {
            yield return null;
            var watch = Stopwatch.StartNew();
            FrameEncoder.QueueJpeg(pixels, Width, Height, Store, () => Interlocked.Increment(ref _released));
            NewMs.Add(watch.Elapsed.TotalMilliseconds);
        }

        float giveUp = Time.unscaledTime + GiveUpSeconds;
        while (Volatile.Read(ref _released) < frames && Time.unscaledTime < giveUp)
        {
            yield return null;
        }

        string png = ScreenPng();
        bool complete = _stored == frames && _released == frames && _storedBytes == oldBytes;
        _result = string.Format(CultureInfo.InvariantCulture,
            "{0} frames of {1}x{2}, main thread ms per frame: before {3:0.00} (longest {4:0.0}), now {5:0.00} " +
            "(longest {6:0.0}); {7}; same pictures {8}", frames, Width, Height, OldMs.Average(), OldMs.Max(),
            NewMs.Average(), NewMs.Max(), png, complete);
        ModLog.Info("LargeEncode: over, " + _result);
    }

    private static void Store(byte[] jpg)
    {
        Interlocked.Increment(ref _stored);
        Interlocked.Exchange(ref _storedBytes, jpg.Length);
        ModLog.Every("LargeEncode.Store", 1, $"LargeEncode.Store: bytes={jpg.Length}");
    }

    /// How long one PNG of the whole screen takes on whichever thread encodes it.
    private static string ScreenPng()
    {
        byte[] pixels = Picture(Screen.width, Screen.height);
        var watch = Stopwatch.StartNew();
        byte[] png = FrameEncoder.EncodePng(pixels, Screen.width, Screen.height);
        string text = string.Format(CultureInfo.InvariantCulture, "PNG of {0}x{1}: {2:0} ms, {3} bytes",
            Screen.width, Screen.height, watch.Elapsed.TotalMilliseconds, png.Length);
        ModLog.Verbose("LargeEncode.ScreenPng: returns " + text);
        return text;
    }

    /// A gradient with noise, so the encoders have about as much to do as with a picture of the game.
    private static byte[] Picture(int width, int height)
    {
        uint noise = 1;
        byte[] pixels = new byte[width * height * Channels];
        for (int i = 0; i < pixels.Length; i++)
        {
            noise = unchecked(noise * NoiseFactor + 1);
            int position = i / Channels;
            int shade = (position % width + position / width) * byte.MaxValue / (width + height);
            pixels[i] = (byte)Math.Min(shade + noise / NoiseShift % NoiseRange, byte.MaxValue);
        }

        ModLog.Verbose($"LargeEncode.Picture: returns {pixels.Length} bytes");
        return pixels;
    }
}
