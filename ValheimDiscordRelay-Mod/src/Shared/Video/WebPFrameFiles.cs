// WebPFrameFiles.cs - Web PFrame Files

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Video;

[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1067:Expressions should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class WebPFrameFiles
{
    private const int Number2 = 2;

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

    private static bool HasValidImageSignature(string path)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPFrameFiles.HasValidImageSignature(path={path})");
        }

        byte[] header = new byte[8];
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

        bool png = header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E &&
                   header[3] == 0x47 && header[4] == 0x0D && header[5] == 0x0A &&
                   header[6] == 0x1A && header[7] == 0x0A;

        bool jpg = header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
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
            string quoteArgument = "\"\"";
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPFrameFiles.QuoteArgument: returns {quoteArgument} (line 73)");
            }

            return quoteArgument;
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
                result.Append('\\', backslashes * Number2 + 1);
                result.Append('"');
                backslashes = 0;
                continue;
            }

            result.Append('\\', backslashes);
            backslashes = 0;
            result.Append(c);
        }

        result.Append('\\', backslashes * Number2);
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
