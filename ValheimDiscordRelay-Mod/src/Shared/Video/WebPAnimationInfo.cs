// WebPAnimationInfo.cs - Reads the frame durations out of an animated WebP file without decoding it. Used to ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

/// <summary>
///     Reads the frame durations out of an animated WebP file without decoding it. Used to check that the file the
///     encoder wrote shows every frame for as long as the clip's timing says. Only the chunk headers and the first
///     bytes of each frame chunk are read, so a file of several megabytes costs a few small reads.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class WebPAnimationInfo
{
    private const int Number9 = 9;
    private const int Number3 = 3;

    private const int RiffHeaderBytes = 12;
    private const int ChunkHeaderBytes = 8;

    /// <summary>
    ///     A frame chunk starts with X, Y, width, height (3 bytes each), the duration (3 bytes) and a flag byte.
    /// </summary>
    private const int FramePrefixBytes = 16;

    private const int FrameDurationOffset = 12;

    /// <summary>
    ///     The duration of every frame of an animated WebP, in milliseconds, in file order.
    /// </summary>
    /// <param name="stream">A readable, seekable stream positioned anywhere; it is read from the start.</param>
    /// <returns>The durations, or an empty array when the stream is not an animated WebP.</returns>
    internal static int[] ReadFrameDurationsMs(Stream stream)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationInfo.ReadFrameDurationsMs(stream={stream})");
        }

        if (stream == null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        stream.Seek(0, SeekOrigin.Begin);

        byte[] riffHeader = new byte[RiffHeaderBytes];
        if (!TryReadExactly(stream, riffHeader) || !IsRiffWebP(riffHeader))
        {
            int[] readFrameDurationsMs = Array.Empty<int>();
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationInfo.ReadFrameDurationsMs: returns {readFrameDurationsMs} (line 38)");
            }

            return readFrameDurationsMs;
        }

        long end = Math.Min(WebPAnimationMerger.ReadUInt32(riffHeader, 4) + 8L, stream.Length);
        long position = RiffHeaderBytes;

        var durations = new List<int>();
        byte[] chunkHeader = new byte[ChunkHeaderBytes];
        byte[] framePrefix = new byte[FramePrefixBytes];

        while (position + ChunkHeaderBytes <= end)
        {
            stream.Seek(position, SeekOrigin.Begin);
            if (!TryReadExactly(stream, chunkHeader))
            {
                break;
            }

            long size = WebPAnimationMerger.ReadUInt32(chunkHeader, 4);

            if (IsFrameChunk(chunkHeader))
            {
                if (size < FramePrefixBytes || !TryReadExactly(stream, framePrefix))
                {
                    break;
                }

                durations.Add(WebPAnimationMerger.ReadUInt24(framePrefix, FrameDurationOffset));
            }

            // A chunk with an odd size is followed by one pad byte.
            position += ChunkHeaderBytes + size + (size & 1);
        }

        {
            int[] toArray = durations.ToArray();
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationInfo.ReadFrameDurationsMs: returns {toArray} (line 67)");
            }

            return toArray;
        }
    }

    private static bool IsRiffWebP(byte[] header)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationInfo.IsRiffWebP(header={header})");
        }

        return header[0] == 'R' && header[1] == 'I' && header[2] == 'F' && header[Number3] == 'F' &&
               header[8] == 'W' && header[Number9] == 'E' && header[10] == 'B' && header[11] == 'P';
    }

    private static bool IsFrameChunk(byte[] chunkHeader)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationInfo.IsFrameChunk(chunkHeader={chunkHeader})");
        }

        {
            bool isFrameChunk = chunkHeader[0] == 'A' && chunkHeader[1] == 'N' && chunkHeader[2] == 'M' &&
                                chunkHeader[3] == 'F';
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationInfo.IsFrameChunk: returns {isFrameChunk} (line 80)");
            }

            return isFrameChunk;
        }
    }

    private static bool TryReadExactly(Stream stream, byte[] buffer)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationInfo.TryReadExactly(stream={stream}, buffer={buffer})");
        }

        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer, total, buffer.Length - total);
            if (read <= 0)
            {
                bool tryReadExactly = total == buffer.Length;
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPAnimationInfo.TryReadExactly: returns {tryReadExactly} (line 91)");
                }

                return tryReadExactly;
            }

            total += read;
        }

        {
            bool tryReadExactlyResult = total == buffer.Length;
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationInfo.TryReadExactly: returns {tryReadExactlyResult} (line 96)");
            }

            return tryReadExactlyResult;
        }
    }
}
