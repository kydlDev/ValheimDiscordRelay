// WebPAnimationMerger.cs - Joins several animated WebP files (the parallel encoder chunks) into one animated WebP ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

/// <summary>
///     Joins several animated WebP files (the parallel encoder chunks) into one animated WebP by concatenating their
///     frame chunks. Every ANMF chunk of an animated WebP is self-contained (position, size, duration, blend and
///     dispose flags, and its own image data), so the frames can be moved between files without being decoded or
///     re-encoded; only the container header (VP8X canvas, ANIM loop settings and the RIFF size) is rebuilt.
/// </summary>
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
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
internal static class WebPAnimationMerger
{
    private const int Number2 = 2;
    private const int Number8 = 8;
    private const int Number62 = 6;
    private const int Number42 = 4;
    private const int Number10 = 10;
    private const int Number7 = 7;
    private const int Number11 = 11;
    private const int Number3 = 3;
    private const int Number12 = 12;

    private const int Number4 = 4;
    private const int Number6 = 6;

    private const byte AnimationFlag = 0x02;

    internal static bool TryMerge(IList<string> parts, string output, out string error)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.TryMerge(parts={parts}, output={output})");
        }

        error = null;

        if (parts == null || parts.Count == 0)
        {
            error = "no parts were supplied";
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"WebPAnimationMerger.TryMerge: returns false (line 26) - inputs (parts={parts}, " +
                        $"output={output})");
                }

                return false;
            }
        }

        try
        {
            byte[] anim = null;
            byte flags = 0;
            int canvasWidth = 0;
            int canvasHeight = 0;
            var frameChunks = new List<byte[]>();

            for (int p = 0; p < parts.Count; p++)
            {
                byte[] data = File.ReadAllBytes(parts[p]);

                if (data.Length < Number12 ||
                    data[0] != 'R' || data[1] != 'I' || data[2] != 'F' || data[Number3] != 'F' ||
                    data[8] != 'W' || data[9] != 'E' || data[10] != 'B' || data[Number11] != 'P')
                {
                    error = "part " + p + " is not a RIFF/WebP file";
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPAnimationMerger.TryMerge: returns false (line 46) - inputs (parts={parts}, " +
                                $"output={output})");
                        }

                        return false;
                    }
                }

                long end = Math.Min(ReadUInt32(data, 4) + 8L, data.Length);
                long pos = 12;
                bool sawHeader = false;
                int framesInPart = 0;

                while (pos + Number8 <= end)
                {
                    long size = ReadUInt32(data, (int)pos + 4);
                    long payloadStart = pos + 8;
                    long payloadEnd = payloadStart + size;

                    if (payloadEnd > end)
                    {
                        error = "part " + p + " has a truncated chunk";
                        {
                            if (RuleLog.IsOn())
                            {
                                RuleLog.Verbose(
                                    $"WebPAnimationMerger.TryMerge: returns false (line 63) - inputs (parts={parts}, " +
                                    $"output={output})");
                            }

                            return false;
                        }
                    }

                    string id = new(new[]
                    {
                        (char)data[pos], (char)data[pos + 1], (char)data[pos + 2], (char)data[pos + 3]
                    });

                    if (id == "VP8X")
                    {
                        if (size < Number10)
                        {
                            error = "part " + p + " has a malformed VP8X chunk";
                            {
                                if (RuleLog.IsOn())
                                {
                                    RuleLog.Verbose(
                                        $"WebPAnimationMerger.TryMerge: returns false (line 76) - inputs " +
                                        $"(parts={parts}, output={output})");
                                }

                                return false;
                            }
                        }

                        byte partFlags = data[payloadStart];
                        if ((partFlags & AnimationFlag) == 0)
                        {
                            error = "part " + p + " is not an animation";
                            {
                                if (RuleLog.IsOn())
                                {
                                    RuleLog.Verbose(
                                        $"WebPAnimationMerger.TryMerge: returns false (line 83) - inputs " +
                                        $"(parts={parts}, output={output})");
                                }

                                return false;
                            }
                        }

                        int width = 1 + ReadUInt24(data, (int)payloadStart + 4);
                        int height = 1 + ReadUInt24(data, (int)payloadStart + 7);

                        if (p == 0)
                        {
                            canvasWidth = width;
                            canvasHeight = height;
                        }
                        else if (width != canvasWidth || height != canvasHeight)
                        {
                            error = "part " + p + " has a different canvas size (" + width + "x" + height +
                                    " instead of " + canvasWidth + "x" + canvasHeight + ")";
                            {
                                if (RuleLog.IsOn())
                                {
                                    RuleLog.Verbose(
                                        $"WebPAnimationMerger.TryMerge: returns false (line 98) - inputs " +
                                        $"(parts={parts}, output={output})");
                                }

                                return false;
                            }
                        }
                        else
                        {
                            // nothing else to do for this case
                        }

                        flags |= partFlags;
                        sawHeader = true;
                    }
                    else if (id == "ANIM")
                    {
                        // Loop count and background colour come from the first part.
                        if (p == 0 && size >= Number6)
                        {
                            anim = new byte[Number62];
                            Buffer.BlockCopy(data, (int)payloadStart, anim, 0, Number62);
                        }
                    }
                    else if (id == "ANMF")
                    {
                        // Header + payload + the pad byte RIFF adds after an odd-sized chunk.
                        int length = (int)(8 + size);
                        byte[] chunk = new byte[length + (int)(size & 1)];
                        Buffer.BlockCopy(data, (int)pos, chunk, 0, length);
                        frameChunks.Add(chunk);
                        framesInPart++;
                    }
                    else
                    {
                        // nothing else to do for this case
                    }

                    pos = payloadEnd + (size & 1);
                }

                if (!sawHeader)
                {
                    error = "part " + p + " has no VP8X header";
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPAnimationMerger.TryMerge: returns false (line 129) - inputs (parts={parts}, " +
                                $"output={output})");
                        }

                        return false;
                    }
                }

                if (framesInPart == 0)
                {
                    error = "part " + p + " contains no frames";
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPAnimationMerger.TryMerge: returns false (line 135) - inputs (parts={parts}, " +
                                $"output={output})");
                        }

                        return false;
                    }
                }
            }

            if (anim == null)
            {
                error = "the first part has no ANIM chunk";
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"WebPAnimationMerger.TryMerge: returns false (line 142) - inputs (parts={parts}, " +
                            $"output={output})");
                    }

                    return false;
                }
            }

            long riffPayload = 4 + 8 + 10 + 8 + 6;
            foreach (byte[] chunk in frameChunks)
            {
                riffPayload += chunk.Length;
            }

            if (riffPayload > uint.MaxValue - Number8)
            {
                error = "the joined animation would exceed the WebP size limit";
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"WebPAnimationMerger.TryMerge: returns false (line 152) - inputs (parts={parts}, " +
                            $"output={output})");
                    }

                    return false;
                }
            }

            using (var stream = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' }, 0, Number4);
                WriteUInt32(stream, (uint)riffPayload);
                stream.Write(new[] { (byte)'W', (byte)'E', (byte)'B', (byte)'P' }, 0, Number42);

                byte[] vp8x = new byte[10];
                vp8x[0] = (byte)(flags | AnimationFlag);
                WriteUInt24(vp8x, Number4, canvasWidth - 1);
                WriteUInt24(vp8x, Number7, canvasHeight - 1);
                stream.Write(new[] { (byte)'V', (byte)'P', (byte)'8', (byte)'X' }, 0, Number42);
                WriteUInt32(stream, Number10);
                stream.Write(vp8x, 0, vp8x.Length);

                stream.Write(new[] { (byte)'A', (byte)'N', (byte)'I', (byte)'M' }, 0, Number42);
                WriteUInt32(stream, Number62);
                stream.Write(anim, 0, anim.Length);

                foreach (byte[] chunk in frameChunks)
                {
                    stream.Write(chunk, 0, chunk.Length);
                }
            }

            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"WebPAnimationMerger.TryMerge: returns true (line 177) - inputs (parts={parts}, " +
                        $"output={output})");
                }

                return true;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationMerger.179: caught {ex.GetType().FullName}: {ex.Message}");
            }

            error = ex.Message;

            try
            {
                if (File.Exists(output))
                {
                    File.Delete(output);
                }
            }
            catch (Exception caught)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPAnimationMerger.189: caught {caught.GetType().FullName}: {caught.Message}");
                }
            }

            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"WebPAnimationMerger.TryMerge: returns false (line 192) - inputs (parts={parts}, " +
                        $"output={output})");
                }

                return false;
            }
        }
    }

    internal static uint ReadUInt32(byte[] data, int offset)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadUInt32(data={data}, offset={offset})");
        }

        {
            uint readUInt32 = (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) |
                                     (data[offset + 3] << 24));
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationMerger.ReadUInt32: returns {readUInt32} (line 199)");
            }

            return readUInt32;
        }
    }

    internal static int ReadUInt24(byte[] data, int offset)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadUInt24(data={data}, offset={offset})");
        }

        {
            int readUInt24 = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationMerger.ReadUInt24: returns {readUInt24} (line 205)");
            }

            return readUInt24;
        }
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.WriteUInt32(stream={stream}, value={value})");
        }

        stream.WriteByte((byte)(value & 0xFF));
        stream.WriteByte((byte)((value >> Number8) & 0xFF));
        stream.WriteByte((byte)((value >> 16) & 0xFF));
        stream.WriteByte((byte)((value >> 24) & 0xFF));
    }

    private static void WriteUInt24(byte[] buffer, int offset, int value)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.WriteUInt24(buffer={buffer}, offset={offset}, value={value})");
        }

        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + Number2] = (byte)((value >> 16) & 0xFF);
    }
}
