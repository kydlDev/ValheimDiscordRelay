// FrameEncoder.cs - Turns captured pixels into JPEG and PNG bytes on a worker thread

using System;
using System.Threading;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Encodes captured RGB24 frames away from the main thread. Unity's array encoders need no texture and may run on
///     any thread. A full-screen PNG takes about a quarter of a second, which was a visible freeze on the main thread.
/// </summary>
internal static class FrameEncoder
{
    private const float LogSeconds = 2f;
    private const int JpegQuality = 85;

    /// <summary>
    ///     Free frame copies kept for the next frame, so a running recording makes no garbage of this size.
    /// </summary>
    private const int MaxSpareBuffers = 6;

    private static readonly byte[][] Spares = new byte[MaxSpareBuffers][];

    /// <summary>
    ///     Copies the frame and encodes the copy as JPEG on a worker thread. The caller may reuse its array at once.
    /// </summary>
    /// <param name="rgb24">Tightly packed RGB24 pixels.</param>
    /// <param name="width">Frame width in pixels.</param>
    /// <param name="height">Frame height in pixels.</param>
    /// <param name="store">Gets the JPEG on the worker thread; not called when encoding gave no data.</param>
    /// <param name="release">Frees the capture slot; called exactly once, whatever happened.</param>
    internal static void QueueJpeg(byte[] rgb24, int width, int height, Action<byte[]> store, Action release)
    {
        byte[] copy = RentBuffer(rgb24.Length);
        Buffer.BlockCopy(rgb24, 0, copy, 0, rgb24.Length);

        RunInBackground("Frame encoding", () =>
        {
            try
            {
                byte[] jpg = ImageConversion.EncodeArrayToJPG(copy, GraphicsFormat.R8G8B8_SRGB, (uint)width,
                    (uint)height, 0, JpegQuality);
                if (jpg != null && jpg.Length > 0)
                {
                    store(jpg);
                }
            }
            finally
            {
                ReturnBuffer(copy);
                release();
            }
        });

        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEncoder.QueueJpeg", LogSeconds,
                $"FrameEncoder.QueueJpeg: {width}x{height}, bytes={rgb24.Length}");
        }
    }

    /// <summary>Encodes a frame as PNG on the calling thread, which should be a worker thread.</summary>
    internal static byte[] EncodePng(byte[] rgb24, int width, int height)
    {
        byte[] png = ImageConversion.EncodeArrayToPNG(rgb24, GraphicsFormat.R8G8B8_SRGB, (uint)width, (uint)height);
        if (png == null || png.Length == 0)
        {
            throw new InvalidOperationException("PNG encoding returned no data.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEncoder.EncodePng", LogSeconds,
                $"FrameEncoder.EncodePng: returns {png.Length} bytes - inputs (width={width}, height={height})");
        }

        return png;
    }

    /// <summary>
    ///     Runs the work on a pool thread. An exception that escapes a pool thread ends the whole game, so every one is
    ///     caught and reported here.
    /// </summary>
    internal static void RunInBackground(string what, Action work)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                work();
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"FrameEncoder.RunInBackground: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error(what + " failed.", ex);
            }
        });

        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEncoder.RunInBackground", LogSeconds, $"FrameEncoder.RunInBackground: what={what}");
        }
    }

    private static byte[] RentBuffer(int length)
    {
        byte[] rented = null;
        for (int i = 0; i < Spares.Length && rented == null; i++)
        {
            byte[] spare = Interlocked.Exchange(ref Spares[i], null);

            // A copy of another size belongs to an earlier resolution and is dropped.
            rented = spare != null && spare.Length == length ? spare : null;
        }

        rented ??= new byte[length];

        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEncoder.RentBuffer", LogSeconds,
                $"FrameEncoder.RentBuffer: returns {rented.Length} bytes");
        }

        return rented;
    }

    private static void ReturnBuffer(byte[] buffer)
    {
        bool kept = false;
        for (int i = 0; i < Spares.Length && !kept; i++)
        {
            kept = Interlocked.CompareExchange(ref Spares[i], buffer, null) == null;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("FrameEncoder.ReturnBuffer", LogSeconds, $"FrameEncoder.ReturnBuffer: kept={kept}");
        }
    }
}
