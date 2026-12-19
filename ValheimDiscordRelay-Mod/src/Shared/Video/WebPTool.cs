// WebPTool.cs - Never fewer frames than this per parallel chunk: every chunk costs one extra key frame

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Video;

internal static partial class WebPTool
{
    /// <summary>Never fewer frames than this per parallel chunk: every chunk costs one extra key frame.</summary>
    private const int MinFramesPerChunk = 16;

    private static readonly object Sync = new();
    private static string _toolPath;
    private static string _toolDirectory;
    private static string _initializationError;
    private static bool _initialized;

    /// <summary>Kills every running encoder (the game is quitting); see <see cref="WebPProcessRunner" />.</summary>
    internal static void CancelActive()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.CancelActive: tool path '{_toolPath}'");
        }

        WebPProcessRunner.CancelActive();
    }

    internal static bool IsAvailable()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.IsAvailable", Number2, $"WebPTool.IsAvailable: _toolPath={_toolPath}");
        }

        EnsureTool();
        {
            bool isAvailable = !string.IsNullOrWhiteSpace(_toolPath) && File.Exists(_toolPath);
            if (RuleLog.IsOn())
            {
                RuleLog.Every("WebPTool.IsAvailable:37", Number2,
                    $"WebPTool.IsAvailable: returns {isAvailable} (line 37)");
            }

            return isAvailable;
        }
    }

    internal static string GetStatus()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.GetStatus", Number2,
                $"WebPTool.GetStatus: _toolPath={_toolPath}, _toolDirectory={_toolDirectory}");
        }

        EnsureTool();
        return "toolPath=" + (_toolPath ?? "<null>") +
               ", toolDirectory=" + (_toolDirectory ?? "<null>") +
               ", initialized=" + _initialized +
               ", error=" + (_initializationError ?? "<none>");
    }

    /// <summary>
    ///     Encodes the frames into one animated WebP. Every frame is shown for its own
    ///     <see cref="StagedFrame.DurationMs" />, so the animation plays at the speed the footage was captured at.
    /// </summary>
    internal static bool EncodeAnimation(
        List<StagedFrame> frames,
        string output,
        int quality,
        int method)
    {
        bool encoded = false;

        if (!WebPProcessRunner.Cancelled && InputIsUsable(frames, output))
        {
            try
            {
                encoded = EncodePrepared(frames, output, quality, method);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPTool.164: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("WebP encoder exception.", ex);
                SafeDelete(output);
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.EncodeAnimation: returns {encoded} (line 170) - output={output}");
        }

        return encoded;
    }

    /// <summary>Is there an encoder, at least one frame and an output path? The first missing one is reported.</summary>
    private static bool InputIsUsable(List<StagedFrame> frames, string output)
    {
        string problem = null;

        if (!IsAvailable())
        {
            problem = "Cannot encode WebP because the encoder is unavailable. " + GetStatus();
        }
        else if (frames == null || frames.Count == 0)
        {
            problem = "Cannot encode WebP because no frames were supplied.";
        }
        else if (string.IsNullOrWhiteSpace(output))
        {
            problem = "Cannot encode WebP because the output path is empty.";
        }
        else
        {
            // Nothing is missing.
        }

        if (problem != null)
        {
            RelayDiagnostics.Error(problem);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.InputIsUsable: returns {problem == null} (line 90) - problem={problem}");
        }

        return problem == null;
    }

    private static bool EncodePrepared(List<StagedFrame> frames, string output, int quality, int method)
    {
        bool encoded = false;

        WebPFrameFiles.ValidateFrames(frames);

        string outputDirectory = Path.GetDirectoryName(output);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = Directory.GetCurrentDirectory();
        }

        Directory.CreateDirectory(outputDirectory);

        if (RemoveExistingOutput(output))
        {
            string frameDirectory = Path.GetDirectoryName(frames[0].FilePath);
            if (string.IsNullOrWhiteSpace(frameDirectory))
            {
                frameDirectory = Directory.GetCurrentDirectory();
            }

            if (InputsAreConsistent(frames, output, frameDirectory))
            {
                var settings = new EncodeSettings(Mathf.Clamp(quality, 0, 100), Mathf.Clamp(method, 0, 6));
                encoded = EncodeFrames(frames, output, frameDirectory, settings);
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.EncodePrepared: returns {encoded} (line 120) - output={output}");
        }

        return encoded;
    }

    private static bool RemoveExistingOutput(string output)
    {
        bool removed = true;

        try
        {
            if (File.Exists(output))
            {
                File.Delete(output);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPTool.95: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not remove existing WebP output '" + output + "'.", ex);
            removed = false;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.RemoveExistingOutput: returns {removed} (line 100) - output={output}");
        }

        return removed;
    }

    /// <summary>The frames must share one directory (the encoder runs there) and the output needs a name.</summary>
    private static bool InputsAreConsistent(List<StagedFrame> frames, string output, string frameDirectory)
    {
        bool consistent = true;

        foreach (StagedFrame frame in frames)
        {
            string directory = Path.GetDirectoryName(frame.FilePath);
            if (!string.Equals(directory, frameDirectory, StringComparison.OrdinalIgnoreCase))
            {
                RelayDiagnostics.Error(
                    $"Cannot encode WebP because staged frames are not in one directory. " +
                    $"Frame='{frame.FilePath}'.");
                consistent = false;
                break;
            }
        }

        if (consistent && string.IsNullOrWhiteSpace(Path.GetFileName(output)))
        {
            RelayDiagnostics.Error("Cannot encode WebP because the output filename is empty.");
            consistent = false;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPTool.InputsAreConsistent: returns {consistent} (line 125) - frameDirectory={frameDirectory}");
        }

        return consistent;
    }

    private static bool EncodeFrames(List<StagedFrame> frames, string output, string frameDirectory,
        EncodeSettings settings)
    {
        bool encoded = false;
        bool singlePiece = true;

        // One encoder process per chunk of consecutive frames, never more than WebPProcessRunner.MaxEncoderThreads
        // at once (that budget is shared by every encode in the game, see EncoderSlots), and never so many that a
        // chunk gets too short to be worth its own key frame.
        int chunkCount = Math.Max(1,
            Math.Min(WebPProcessRunner.MaxEncoderThreads, frames.Count / MinFramesPerChunk));

        RelayDiagnostics.Info(
            $"WebP encode starting. Executable='{_toolPath}', Frames={frames.Count}, " +
            $"PlaybackMs={WebPAnimationCheck.TotalDurationMs(frames)}, " +
            $"Quality={settings.Quality}, Method={settings.Method}, Workers={chunkCount} " +
            $"(thread budget {WebPProcessRunner.MaxEncoderThreads} of {Environment.ProcessorCount} logical " +
            $"processors), Output='{output}'.");

        if (chunkCount > 1)
        {
            bool mergeFailed;
            if (EncodeInParallel(frames, output, frameDirectory, chunkCount, settings, out mergeFailed))
            {
                encoded = VerifyOutput(output, frames);
                singlePiece = false;
            }
            else if (WebPProcessRunner.Cancelled || !mergeFailed)
            {
                SafeDelete(output);
                singlePiece = false;
            }
            else
            {
                // Every chunk encoded but they could not be joined: redo it as one piece rather than lose the clip.
                RelayDiagnostics.Warning(
                    "Joining the parallel WebP chunks failed; re-encoding the clip in a single piece.");
                SafeDelete(output);
            }
        }

        if (singlePiece)
        {
            encoded = EncodeSinglePiece(frames, output, frameDirectory, settings);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.EncodeFrames: returns {encoded} (line 160) - chunks={chunkCount}");
        }

        return encoded;
    }

    private static bool EncodeSinglePiece(List<StagedFrame> frames, string output, string frameDirectory,
        EncodeSettings settings)
    {
        string commandLine = BuildArguments(frames, output, settings);
        RelayDiagnostics.Info("WebP encoder command: " + commandLine);

        bool encoded = WebPProcessRunner.RunEncoder(_toolPath, commandLine, frameDirectory, output, "single");

        if (encoded)
        {
            encoded = VerifyOutput(output, frames);
        }
        else
        {
            SafeDelete(output);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPTool.EncodeSinglePiece: returns {encoded} (line 155) - output={output}");
        }

        return encoded;
    }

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
                    string mergeError;
                    joined = WebPAnimationMerger.TryMerge(parts, output, out mergeError);

                    if (!joined)
                    {
                        RelayDiagnostics.Error("Could not join the WebP chunks: " + mergeError);
                        mergeFailed = true;
                    }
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

    /// <summary>
    ///     Starts one encoder thread per chunk of consecutive frames and waits for all of them. Every worker is
    ///     bounded by the per-process timeout, and returns at once when the game is quitting. The part files that were
    ///     made are added to <paramref name="parts" />.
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

    private static string BuildArguments(List<StagedFrame> frames, string output, EncodeSettings settings)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"EncodeSettings.BuildArguments(frames={frames}, output={output}, settings={settings})");
        }

        int quality = settings.Quality;
        int method = settings.Method;
        var args = new StringBuilder();
        args.Append("-loop 1 -min_size ");

        foreach (StagedFrame frame in frames)
        {
            args.Append("-lossy -q ")
                .Append(quality.ToString(CultureInfo.InvariantCulture))
                .Append(" -m ")
                .Append(method.ToString(CultureInfo.InvariantCulture))
                .Append(" -d ")
                .Append(frame.DurationMs.ToString(CultureInfo.InvariantCulture))
                .Append(" ")
                .Append(WebPFrameFiles.QuoteArgument(Path.GetFileName(frame.FilePath)))
                .Append(" ");
        }

        args.Append("-o ").Append(WebPFrameFiles.QuoteArgument(output));
        {
            string toString = args.ToString();
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"EncodeSettings.BuildArguments: returns {toString} (line 292)");
            }

            return toString;
        }
    }

    private static bool VerifyOutput(string output, List<StagedFrame> frames)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"EncodeSettings.VerifyOutput(output={output}, frames={frames})");
        }

        long length = File.Exists(output) ? new FileInfo(output).Length : -1;

        if (length < 0)
        {
            RelayDiagnostics.Error($"img2webp returned success but did not create the output file: '{output}'.");
        }
        else if (length == 0)
        {
            RelayDiagnostics.Error($"img2webp created an empty output file: '{output}'.");
            SafeDelete(output);
        }
        else
        {
            RelayDiagnostics.Info($"WebP encode completed successfully. OutputBytes={length}, Output='{output}'.");
            WebPAnimationCheck.CheckLength(output, frames);
        }

        {
            bool verifyOutput = length > 0;
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"EncodeSettings.VerifyOutput: returns {verifyOutput} (line 315)");
            }

            return verifyOutput;
        }
    }

    internal static void SafeDelete(string path)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("EncodeSettings.SafeDelete", Number2, $"EncodeSettings.SafeDelete(path={path})");
        }

        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPTool.331: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not delete WebP file '" + path + "'.", ex);
        }
    }

    /// <summary>
    ///     The img2webp quality and effort method of one encode (the frame durations come with the frames).
    /// </summary>
    private sealed class EncodeSettings
    {
        internal EncodeSettings(int quality, int method)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPTool.EncodeSettings: quality={quality}, method={method}");
            }

            Quality = quality;
            Method = method;
        }

        internal int Quality { get; }
        internal int Method { get; }
    }
}
