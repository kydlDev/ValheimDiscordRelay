// WebPTool.Parallel.cs - Encodes one long animation in several pieces at the same time

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Video;

internal static partial class WebPTool
{
    /// <summary>
    ///     Encodes the frames as <paramref name="chunkCount" /> separate animations at the same time (one img2webp
    ///     process each) and joins them into <paramref name="output" />. Each chunk starts with its own key frame,
    ///     which costs a little size compared to one continuous encode but makes the whole encode roughly that many
    ///     times faster.
    /// </summary>
    private static bool EncodeInParallel(
        List<StagedFrame> frames,
        string output,
        string frameDirectory,
        int chunkCount,
        EncodeSettings settings,
        out bool mergeFailed)
    {
        mergeFailed = false;
        bool joined = false;
        var parts = new List<string>();

        try
        {
            bool[] results = RunChunkEncoders(frames, output, frameDirectory, chunkCount, settings, parts);

            if (!WebPProcessRunner.Cancelled)
            {
                int failed = Array.IndexOf(results, false);

                if (failed >= 0)
                {
                    RelayDiagnostics.Error("WebP chunk " + (failed + 1) + "/" + chunkCount +
                                           " failed; the clip was not encoded.");
                }
                else
                {
                    joined = JoinParts(parts, output);
                    mergeFailed = !joined;
                }
            }
        }
        finally
        {
            foreach (string part in parts)
            {
                SafeDelete(part);
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.EncodeInParallel: returns {joined} (line 270) - chunks={chunkCount}");
        }

        return joined;
    }

    private static bool JoinParts(List<string> parts, string output)
    {
        string mergeError;
        bool joined = WebPAnimationMerger.TryMerge(parts, output, out mergeError);
        if (!joined)
        {
            RelayDiagnostics.Error("Could not join the WebP chunks: " + mergeError);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.JoinParts: returns {joined} - {parts.Count} part(s)");
        }

        return joined;
    }

    /// <summary>
    ///     Starts one encoder thread per chunk of consecutive frames and waits for all of them. Every worker is bounded
    ///     by the per-process timeout, and returns at once when the game is quitting. The part files that were made are
    ///     added to <paramref name="parts" />.
    /// </summary>
    private static bool[] RunChunkEncoders(List<StagedFrame> frames, string output, string frameDirectory,
        int chunkCount, EncodeSettings settings, List<string> parts)
    {
        string outputDirectory = Path.GetDirectoryName(output);
        string stem = Path.GetFileNameWithoutExtension(output);

        var threads = new Thread[chunkCount];
        bool[] results = new bool[chunkCount];

        int perChunk = frames.Count / chunkCount;
        int remainder = frames.Count % chunkCount;
        int start = 0;

        for (int i = 0; i < chunkCount; i++)
        {
            int count = perChunk + (i < remainder ? 1 : 0);
            List<StagedFrame> slice = frames.GetRange(start, count);
            start += count;

            string part = Path.Combine(outputDirectory,
                stem + ".part" + i.ToString(CultureInfo.InvariantCulture) + ".webp");
            SafeDelete(part);
            parts.Add(part);

            string label = "chunk " + (i + 1) + "/" + chunkCount + " (" + count + " frames)";
            string args = BuildArguments(slice, part, settings);
            threads[i] = StartChunkThread(args, frameDirectory, part, label, results, i);
        }

        for (int i = 0; i < chunkCount; i++)
        {
            threads[i].Join();
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.RunChunkEncoders: returns {results.Length} results (line 250) - " +
                            $"chunks={chunkCount}");
        }

        return results;
    }

    private static Thread StartChunkThread(string args, string frameDirectory, string part, string label,
        bool[] results, int index)
    {
        var thread = new Thread(() =>
        {
            try
            {
                results[index] = WebPProcessRunner.RunEncoder(_toolPath, args, frameDirectory, part, label);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPTool.229: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("WebP encoder worker " + label + " failed.", ex);
                results[index] = false;
            }
        });

        thread.IsBackground = true;
        thread.Name = "ValheimDiscordRelay.WebP." + index.ToString(CultureInfo.InvariantCulture);
        thread.Start();

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.StartChunkThread: returns {thread.Name} (line 235) - label={label}");
        }

        return thread;
    }
}
