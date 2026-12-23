// WebPAnimationMerger.cs - Joins several animated WebP files (the parallel encoder chunks) into one animated WebP ...

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

/// <summary>
///     Joins several animated WebP files (the parallel encoder chunks) into one animated WebP by concatenating their
///     frame chunks. Every ANMF chunk of an animated WebP is self-contained (position, size, duration, blend and
///     dispose flags, and its own image data), so the frames can be moved between files without being decoded or
///     re-encoded; only the container header (VP8X canvas, ANIM loop settings and the RIFF size) is rebuilt.
/// </summary>
internal static class WebPAnimationMerger
{
    private const int ThirdByte = 2;
    private const int FieldOffset = 4;
    private const int LoopChunkBytes = 6;
    private const int HeightOffset = 7;
    private const int ChunkHeaderBytes = 8;
    private const int BitsPerByte = 8;
    private const int CanvasChunkBytes = 10;
    private const int FileHeaderBytes = 12;
    private const int BitsPerTwoBytes = 16;
    private const int BitsPerThreeBytes = 24;
    private const int ByteMask = 0xFF;

    // Bytes of the joined file that do not depend on the frames: "WEBP" + VP8X chunk + ANIM chunk.
    private const long FixedBytes = 4 + 8 + 10 + 8 + 6;

    private const byte AnimationFlag = 0x02;

    internal static bool TryMerge(IList<string> parts, string output, out string error)
    {
        bool ok;
        try
        {
            error = MergeAll(parts, output);
            ok = error == null;
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPAnimationMerger.82: caught {ex.GetType().FullName}: {ex.Message}");
            }

            error = ex.Message;
            DeleteQuietly(output);
            ok = false;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPAnimationMerger.TryMerge: returns {ok} (line 94) - inputs (parts={parts}, output={output}, " +
                $"error={error})");
        }

        return ok;
    }

    /// <summary>Reads every part and writes the joined file; returns the error text, or null when it worked.</summary>
    private static string MergeAll(IList<string> parts, string output)
    {
        string error = parts == null || parts.Count == 0 ? "no parts were supplied" : null;
        var state = new MergeState();
        for (int p = 0; error == null && p < parts.Count; p++)
        {
            error = ReadPart(File.ReadAllBytes(parts[p]), p, state);
        }

        if (error == null)
        {
            error = state.Anim == null ? "the first part has no ANIM chunk" : CheckSize(state);
        }

        if (error == null)
        {
            WriteFile(output, state);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.MergeAll: returns {error} (line 118) - output={output}");
        }

        return error;
    }

    private static void DeleteQuietly(string output)
    {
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
                RuleLog.Verbose($"WebPAnimationMerger.132: caught {caught.GetType().FullName}: {caught.Message}");
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.DeleteQuietly: output={output}");
        }
    }

    private static string ReadPart(byte[] data, int p, MergeState state)
    {
        string error = HasWebPHeader(data) ? null : "part " + p + " is not a RIFF/WebP file";
        if (error == null)
        {
            error = ReadChunks(data, p, state);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadPart: returns {error} (line 156) - part={p}");
        }

        return error;
    }

    private static bool HasWebPHeader(byte[] data)
    {
        bool valid = data.Length >= FileHeaderBytes && HasTag(data, 0, "RIFF") &&
                     HasTag(data, ChunkHeaderBytes, "WEBP");
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.HasWebPHeader: returns {valid} (line 167) - bytes={data.Length}");
        }

        return valid;
    }

    private static bool HasTag(byte[] data, int offset, string tag)
    {
        bool same = string.Equals(TagAt(data, offset), tag, StringComparison.Ordinal);
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.HasTag: returns {same} (line 177) - offset={offset}, tag={tag}");
        }

        return same;
    }

    private static string TagAt(byte[] data, int offset)
    {
        string tag = new(new[]
        {
            (char)data[offset], (char)data[offset + 1], (char)data[offset + ThirdByte], (char)data[offset + 3]
        });
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.TagAt: returns {tag} (line 190) - offset={offset}");
        }

        return tag;
    }

    /// <summary>Walks the chunks of one part; returns the error text, or null when the part is usable.</summary>
    private static string ReadChunks(byte[] data, int p, MergeState state)
    {
        long end = Math.Min(ReadUInt32(data, FieldOffset) + 8L, data.Length);
        long pos = FileHeaderBytes;
        string error = null;
        var scan = new PartScan();

        while (error == null && pos + ChunkHeaderBytes <= end)
        {
            long size = ReadUInt32(data, (int)pos + FieldOffset);
            long payloadEnd = pos + ChunkHeaderBytes + size;
            if (payloadEnd > end)
            {
                error = "part " + p + " has a truncated chunk";
            }
            else
            {
                error = ReadChunk(data, p, (int)pos, size, state, scan);
                pos = payloadEnd + (size & 1);
            }
        }

        if (error == null && !scan.SawHeader)
        {
            error = "part " + p + " has no VP8X header";
        }

        if (error == null && scan.Frames == 0)
        {
            error = "part " + p + " contains no frames";
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadChunks: returns {error} (line 226) - part={p}");
        }

        return error;
    }

    private static string ReadChunk(byte[] data, int p, int pos, long size, MergeState state, PartScan scan)
    {
        string error = null;
        switch (TagAt(data, pos))
        {
            case "VP8X":
                error = ReadHeaderChunk(data, p, pos + ChunkHeaderBytes, size, state);
                scan.SawHeader = scan.SawHeader || error == null;
                break;
            case "ANIM":
                KeepLoopSettings(data, p, pos + ChunkHeaderBytes, size, state);
                break;
            case "ANMF":
                AddFrame(data, pos, size, state);
                scan.Frames++;
                break;
            default:
                // other chunks (colour profile, metadata) are not needed for the joined clip
                break;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadChunk: returns {error} (line 253) - part={p}, pos={pos}");
        }

        return error;
    }

    private static string ReadHeaderChunk(byte[] data, int p, int payloadStart, long size, MergeState state)
    {
        string error = size < CanvasChunkBytes ? "part " + p + " has a malformed VP8X chunk" : null;
        if (error == null && (data[payloadStart] & AnimationFlag) == 0)
        {
            error = "part " + p + " is not an animation";
        }

        if (error == null)
        {
            error = CheckCanvas(data, p, payloadStart, state);
        }

        if (error == null)
        {
            state.Flags |= data[payloadStart];
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadHeaderChunk: returns {error} (line 277) - part={p}, size={size}");
        }

        return error;
    }

    /// <summary>The first part sets the canvas size; every other part has to match it.</summary>
    private static string CheckCanvas(byte[] data, int p, int payloadStart, MergeState state)
    {
        int width = 1 + ReadUInt24(data, payloadStart + FieldOffset);
        int height = 1 + ReadUInt24(data, payloadStart + HeightOffset);
        string error = null;
        if (p == 0)
        {
            state.CanvasWidth = width;
            state.CanvasHeight = height;
        }
        else if (width != state.CanvasWidth || height != state.CanvasHeight)
        {
            error = "part " + p + " has a different canvas size (" + width + "x" + height +
                    " instead of " + state.CanvasWidth + "x" + state.CanvasHeight + ")";
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.CheckCanvas: returns {error} (line 304) - size={width}x{height}");
        }

        return error;
    }

    /// <summary>Loop count and background colour come from the first part.</summary>
    private static void KeepLoopSettings(byte[] data, int p, int payloadStart, long size, MergeState state)
    {
        bool keep = p == 0 && size >= LoopChunkBytes;
        if (keep)
        {
            state.Anim = new byte[LoopChunkBytes];
            Buffer.BlockCopy(data, payloadStart, state.Anim, 0, LoopChunkBytes);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.KeepLoopSettings: part={p}, size={size}, kept={keep}");
        }
    }

    /// <summary>Header + payload + the pad byte RIFF adds after an odd-sized chunk.</summary>
    private static void AddFrame(byte[] data, int pos, long size, MergeState state)
    {
        int length = (int)(ChunkHeaderBytes + size);
        byte[] chunk = new byte[length + (int)(size & 1)];
        Buffer.BlockCopy(data, pos, chunk, 0, length);
        state.Frames.Add(chunk);
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.AddFrame: pos={pos}, size={size}, frames={state.Frames.Count}");
        }
    }

    private static string CheckSize(MergeState state)
    {
        long riffPayload = FixedBytes;
        foreach (byte[] chunk in state.Frames)
        {
            riffPayload += chunk.Length;
        }

        state.RiffPayload = riffPayload;
        string error = riffPayload > uint.MaxValue - ChunkHeaderBytes
            ? "the joined animation would exceed the WebP size limit"
            : null;
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.CheckSize: returns {error} (line 352) - riffPayload={riffPayload}");
        }

        return error;
    }

    private static void WriteFile(string output, MergeState state)
    {
        using (var stream = new FileStream(output, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            WriteTag(stream, "RIFF");
            WriteUInt32(stream, (uint)state.RiffPayload);
            WriteTag(stream, "WEBP");

            byte[] vp8x = new byte[CanvasChunkBytes];
            vp8x[0] = (byte)(state.Flags | AnimationFlag);
            WriteUInt24(vp8x, FieldOffset, state.CanvasWidth - 1);
            WriteUInt24(vp8x, HeightOffset, state.CanvasHeight - 1);
            WriteTag(stream, "VP8X");
            WriteUInt32(stream, CanvasChunkBytes);
            stream.Write(vp8x, 0, vp8x.Length);

            WriteTag(stream, "ANIM");
            WriteUInt32(stream, LoopChunkBytes);
            stream.Write(state.Anim, 0, state.Anim.Length);

            foreach (byte[] chunk in state.Frames)
            {
                stream.Write(chunk, 0, chunk.Length);
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.WriteFile: output={output}, frames={state.Frames.Count}");
        }
    }

    private static void WriteTag(Stream stream, string tag)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(tag);
        stream.Write(bytes, 0, bytes.Length);
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.WriteTag: tag={tag}");
        }
    }

    internal static uint ReadUInt32(byte[] data, int offset)
    {
        uint readUInt32 = (uint)(data[offset] | (data[offset + 1] << BitsPerByte) |
                                 (data[offset + ThirdByte] << BitsPerTwoBytes) |
                                 (data[offset + 3] << BitsPerThreeBytes));
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadUInt32: returns {readUInt32} (line 405) - offset={offset}");
        }

        return readUInt32;
    }

    internal static int ReadUInt24(byte[] data, int offset)
    {
        int readUInt24 = data[offset] | (data[offset + 1] << BitsPerByte) |
                         (data[offset + ThirdByte] << BitsPerTwoBytes);
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.ReadUInt24: returns {readUInt24} (line 416) - offset={offset}");
        }

        return readUInt24;
    }

    private static void WriteUInt32(Stream stream, uint value)
    {
        stream.WriteByte((byte)(value & ByteMask));
        stream.WriteByte((byte)((value >> BitsPerByte) & ByteMask));
        stream.WriteByte((byte)((value >> BitsPerTwoBytes) & ByteMask));
        stream.WriteByte((byte)((value >> BitsPerThreeBytes) & ByteMask));
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.WriteUInt32: value={value}");
        }
    }

    private static void WriteUInt24(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value & ByteMask);
        buffer[offset + 1] = (byte)((value >> BitsPerByte) & ByteMask);
        buffer[offset + ThirdByte] = (byte)((value >> BitsPerTwoBytes) & ByteMask);
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPAnimationMerger.WriteUInt24: offset={offset}, value={value}");
        }
    }

    /// <summary>What the parts said so far: the loop settings, the canvas and the frame chunks collected.</summary>
    private sealed class MergeState
    {
        internal byte[] Anim { get; set; }

        internal byte Flags { get; set; }

        internal int CanvasWidth { get; set; }

        internal int CanvasHeight { get; set; }

        internal long RiffPayload { get; set; }

        internal List<byte[]> Frames { get; } = new();
    }

    /// <summary>What one part held: whether it had the VP8X header and how many frames.</summary>
    private sealed class PartScan
    {
        internal bool SawHeader { get; set; }

        internal int Frames { get; set; }
    }
}
