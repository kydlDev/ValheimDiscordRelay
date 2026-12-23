// WebPFrameFiles.cs - Web PFrame Files

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Video;

internal static class WebPFrameFiles
{
    private const int EscapedSlashes = 2;
    private static readonly string EmptyArgument = "\"\"";
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] JpgSignature = { 0xFF, 0xD8, 0xFF };

    internal static void ValidateFrames(IReadOnlyList<StagedFrame> frames)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPFrameFiles.ValidateFrames(frames={frames})");
        }

        for (int i = 0; i < frames.Count; i++)
        {
            string frame = frames[i].FilePath;

            if (string.IsNullOrWhiteSpace(frame))
            {
                throw new InvalidDataException("Frame " + i + " has an empty path.");
            }

            if (!File.Exists(frame))
            {
                throw new FileNotFoundException("Frame " + i + " does not exist.", frame);
            }

            var info = new FileInfo(frame);
            if (info.Length <= 0)
            {
                throw new InvalidDataException("Frame " + i + " is empty: " + frame);
            }

            if (!IsSupportedImageFile(frame))
            {
                throw new InvalidDataException("Frame " + i + " has an unsupported image extension: " + frame);
            }

            if (!HasValidImageSignature(frame))
            {
                throw new InvalidDataException("Frame " + i + " does not have a valid JPEG/PNG signature: " + frame);
            }
        }
    }

    private static bool IsSupportedImageFile(string path)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPFrameFiles.IsSupportedImageFile(path={path})");
        }

        string extension = Path.GetExtension(path);
        return string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase);
    }

    private static bool StartsWith(byte[] header, byte[] signature)
    {
        bool same = header.Length >= signature.Length;
        for (int i = 0; i < signature.Length && same; i++)
        {
            same = header[i] == signature[i];
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPFrameFiles.StartsWith(signature of {signature.Length} bytes): returns {same}");
        }

        return same;
    }

    private static bool HasValidImageSignature(string path)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPFrameFiles.HasValidImageSignature(path={path})");
        }

        byte[] header = new byte[PngSignature.Length];
        using (FileStream stream = File.OpenRead(path))
        {
            int total = 0;
            while (total < header.Length)
            {
                int read = stream.Read(header, total, header.Length - total);
                if (read <= 0)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"WebPFrameFiles.HasValidImageSignature: returns false (line 56) - inputs (path={path})");
                    }

                    return false;
                }

                total += read;
            }
        }

        bool png = StartsWith(header, PngSignature);
        bool jpg = StartsWith(header, JpgSignature);
        {
            bool hasValidImageSignature = png || jpg;
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPFrameFiles.HasValidImageSignature: returns {hasValidImageSignature} (line 66)");
            }

            return hasValidImageSignature;
        }
    }

    internal static string QuoteArgument(string value)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPFrameFiles.QuoteArgument(value={value})");
        }

        if (value == null)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPFrameFiles.QuoteArgument: returns {EmptyArgument} (line 73)");
            }

            return EmptyArgument;
        }

        var result = new StringBuilder();
        result.Append('"');
        int backslashes = 0;

        foreach (char c in value)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            if (c == '"')
            {
                result.Append('\\', backslashes * EscapedSlashes + 1);
                result.Append('"');
                backslashes = 0;
                continue;
            }

            result.Append('\\', backslashes);
            backslashes = 0;
            result.Append(c);
        }

        result.Append('\\', backslashes * EscapedSlashes);
        result.Append('"');
        {
            string quoteArgumentResult = result.ToString();
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPFrameFiles.QuoteArgument: returns {quoteArgumentResult} (line 102)");
            }

            return quoteArgumentResult;
        }
    }
}
