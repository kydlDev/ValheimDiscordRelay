using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using BepInEx;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Video;

internal static class WebPTool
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
            RuleLog.Every("WebPTool.IsAvailable", 2d, $"WebPTool.IsAvailable: _toolPath={_toolPath}");
        }

        EnsureTool();
        {
            bool isAvailable = !string.IsNullOrWhiteSpace(_toolPath) && File.Exists(_toolPath);
            if (RuleLog.IsOn())
            {
                RuleLog.Every("WebPTool.IsAvailable:37", 2d, $"WebPTool.IsAvailable: returns {isAvailable} (line 37)");
            }

            return isAvailable;
        }
    }

    internal static string GetStatus()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.GetStatus", 2d,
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
        if (WebPProcessRunner.Cancelled)
        {
            return false;
        }

        if (!IsAvailable())
        {
            RelayDiagnostics.Error("Cannot encode WebP because the encoder is unavailable. " + GetStatus());
            return false;
        }

        if (frames == null || frames.Count == 0)
        {
            RelayDiagnostics.Error("Cannot encode WebP because no frames were supplied.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(output))
        {
            RelayDiagnostics.Error("Cannot encode WebP because the output path is empty.");
            return false;
        }

        try
        {
            WebPFrameFiles.ValidateFrames(frames);

            string outputDirectory = Path.GetDirectoryName(output);
            if (string.IsNullOrWhiteSpace(outputDirectory))
            {
                outputDirectory = Directory.GetCurrentDirectory();
            }

            Directory.CreateDirectory(outputDirectory);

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
                return false;
            }

            int safeQuality = Mathf.Clamp(quality, 0, 100);
            int safeMethod = Mathf.Clamp(method, 0, 6);

            string frameDirectory = Path.GetDirectoryName(frames[0].FilePath);
            if (string.IsNullOrWhiteSpace(frameDirectory))
            {
                frameDirectory = Directory.GetCurrentDirectory();
            }

            foreach (StagedFrame frame in frames)
            {
                string directory = Path.GetDirectoryName(frame.FilePath);
                if (!string.Equals(directory, frameDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    RelayDiagnostics.Error(
                        $"Cannot encode WebP because staged frames are not in one directory. " +
                        $"Frame='{frame.FilePath}'.");
                    return false;
                }
            }

            if (string.IsNullOrWhiteSpace(Path.GetFileName(output)))
            {
                RelayDiagnostics.Error("Cannot encode WebP because the output filename is empty.");
                return false;
            }

            // One encoder process per chunk of consecutive frames, never more than WebPProcessRunner.MaxEncoderThreads
            // at once (that budget is shared by every encode in the game, see EncoderSlots), and never so many that a
            // chunk gets too short to be worth its own key frame.
            int chunkCount = Math.Max(1,
                Math.Min(WebPProcessRunner.MaxEncoderThreads, frames.Count / MinFramesPerChunk));

            RelayDiagnostics.Info(
                $"WebP encode starting. Executable='{_toolPath}', Frames={frames.Count}, " +
                $"PlaybackMs={WebPAnimationCheck.TotalDurationMs(frames)}, " +
                $"Quality={safeQuality}, Method={safeMethod}, Workers={chunkCount} " +
                $"(thread budget {WebPProcessRunner.MaxEncoderThreads} of {Environment.ProcessorCount} logical " +
                $"processors), Output='{output}'.");

            if (chunkCount > 1)
            {
                bool mergeFailed;
                if (EncodeInParallel(frames, output, frameDirectory, chunkCount,
                        new EncodeSettings(safeQuality, safeMethod), out mergeFailed))
                {
                    return VerifyOutput(output, frames);
                }

                if (WebPProcessRunner.Cancelled || !mergeFailed)
                {
                    SafeDelete(output);
                    return false;
                }

                // Every chunk encoded but they could not be joined: redo it as one piece rather than lose the clip.
                RelayDiagnostics.Warning(
                    "Joining the parallel WebP chunks failed; re-encoding the clip in a single piece.");
                SafeDelete(output);
            }

            string commandLine = BuildArguments(frames, output, new EncodeSettings(safeQuality, safeMethod));
            RelayDiagnostics.Info("WebP encoder command: " + commandLine);

            if (!WebPProcessRunner.RunEncoder(_toolPath, commandLine, frameDirectory, output, "single"))
            {
                SafeDelete(output);
                return false;
            }

            return VerifyOutput(output, frames);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPTool.164: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("WebP encoder exception.", ex);
            SafeDelete(output);
            return false;
        }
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

        string outputDirectory = Path.GetDirectoryName(output);
        string stem = Path.GetFileNameWithoutExtension(output);

        var parts = new List<string>();
        var threads = new Thread[chunkCount];
        bool[] results = new bool[chunkCount];

        int perChunk = frames.Count / chunkCount;
        int remainder = frames.Count % chunkCount;
        int start = 0;

        try
        {
            for (int i = 0; i < chunkCount; i++)
            {
                int count = perChunk + (i < remainder ? 1 : 0);
                List<StagedFrame> slice = frames.GetRange(start, count);
                start += count;

                string part = Path.Combine(outputDirectory,
                    stem + ".part" + i.ToString(CultureInfo.InvariantCulture) + ".webp");
                SafeDelete(part);
                parts.Add(part);

                string args = BuildArguments(slice, part, settings);
                string label = "chunk " + (i + 1) + "/" + chunkCount + " (" + count + " frames)";
                int index = i;

                threads[i] = new Thread(() =>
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
                threads[i].IsBackground = true;
                threads[i].Name = "ValheimDiscordRelay.WebP." + i.ToString(CultureInfo.InvariantCulture);
                threads[i].Start();
            }

            // Every worker is bounded by the per-process timeout, and returns at once when the game is quitting.
            for (int i = 0; i < chunkCount; i++)
            {
                threads[i].Join();
            }

            if (WebPProcessRunner.Cancelled)
            {
                return false;
            }

            for (int i = 0; i < chunkCount; i++)
            {
                if (!results[i])
                {
                    RelayDiagnostics.Error("WebP chunk " + (i + 1) + "/" + chunkCount +
                                           " failed; the clip was not encoded.");
                    return false;
                }
            }

            string mergeError;
            if (!WebPAnimationMerger.TryMerge(parts, output, out mergeError))
            {
                RelayDiagnostics.Error("Could not join the WebP chunks: " + mergeError);
                mergeFailed = true;
                return false;
            }

            return true;
        }
        finally
        {
            foreach (string part in parts)
            {
                SafeDelete(part);
            }
        }
    }

    private static string BuildArguments(List<StagedFrame> frames, string output, EncodeSettings settings)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"EncodeSettings.BuildArguments(frames={frames}, output={output}, settings={settings})");
        }

        int quality = settings.Quality, method = settings.Method;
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
            RuleLog.Every("EncodeSettings.SafeDelete", 2d, $"EncodeSettings.SafeDelete(path={path})");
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

    private static void EnsureTool()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("EncodeSettings.EnsureTool", 2d,
                $"EncodeSettings.EnsureTool: _initialized={_initialized}, _toolDirectory={_toolDirectory}");
        }

        lock (Sync)
        {
            if (_initialized)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("EncodeSettings.EnsureTool:340", 2d,
                        $"EncodeSettings.EnsureTool: returns (line 340) - when _initialized: " +
                        $"_initialized={_initialized}");
                }

                return;
            }

            _initialized = true;

            try
            {
                string root = Path.Combine(
                    Paths.CachePath,
                    "ValheimDiscordRelay",
                    "WebPTool");

                Directory.CreateDirectory(root);
                _toolDirectory = root;

                Assembly assembly = typeof(WebPTool).Assembly;
                string prefix = "ValheimDiscordRelay.EmbeddedWebP.";
                string[] resources = assembly.GetManifestResourceNames();

                RelayDiagnostics.Info(
                    "WebP embedded resources found: " +
                    string.Join(", ", resources));

                foreach (string resourceName in resources)
                {
                    if (!resourceName.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string fileName = resourceName.Substring(prefix.Length);
                    if (string.IsNullOrWhiteSpace(fileName))
                    {
                        continue;
                    }

                    string destination = Path.Combine(root, fileName);

                    using (Stream input = assembly.GetManifestResourceStream(resourceName))
                    {
                        if (input == null)
                        {
                            RelayDiagnostics.Error("Could not open embedded WebP resource: " + resourceName);
                            continue;
                        }

                        bool write = true;
                        if (File.Exists(destination))
                        {
                            var existing = new FileInfo(destination);
                            if (existing.Length == input.Length)
                            {
                                write = false;
                            }
                        }

                        if (write)
                        {
                            using (FileStream output = File.Create(destination))
                            {
                                input.CopyTo(output);
                            }
                        }
                    }
                }

                string path = Path.Combine(root, "img2webp.exe");
                if (!File.Exists(path))
                {
                    _initializationError =
                        "Embedded img2webp.exe was not found after extraction. Expected: " + path;
                    RelayDiagnostics.Error(_initializationError);
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Every("EncodeSettings.EnsureTool:403", 2d,
                                $"EncodeSettings.EnsureTool: returns (line 403) - when !File.Exists(path): " +
                                $"path={path}");
                        }

                        return;
                    }
                }

                _toolPath = path;
                RelayDiagnostics.Info("WebP encoder extracted to: " + _toolPath);

                var probeInfo = new ProcessStartInfo
                {
                    FileName = _toolPath,
                    Arguments = "-version",
                    WorkingDirectory = _toolDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };

                using (var probe = new Process())
                {
                    probe.StartInfo = probeInfo;
                    if (!probe.Start())
                    {
                        _initializationError = "img2webp process could not be started during startup probe.";
                        RelayDiagnostics.Error(_initializationError);
                        {
                            if (RuleLog.IsOn())
                            {
                                RuleLog.Every("EncodeSettings.EnsureTool:427", 2d,
                                    $"EncodeSettings.EnsureTool: returns (line 427) - state: " +
                                    $"_initializationError={_initializationError}");
                            }

                            return;
                        }
                    }

                    string stdout = probe.StandardOutput.ReadToEnd();
                    string stderr = probe.StandardError.ReadToEnd();
                    probe.WaitForExit(10000);

                    RelayDiagnostics.Info(
                        "WebP encoder startup probe completed. ExitCode=" + probe.ExitCode +
                        "\nSTDOUT:\n" + (string.IsNullOrWhiteSpace(stdout) ? "[no output]" : stdout.TrimEnd()) +
                        "\nSTDERR:\n" + (string.IsNullOrWhiteSpace(stderr) ? "[no output]" : stderr.TrimEnd()));
                }
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPTool.444: caught {ex.GetType().FullName}: {ex.Message}");
                }

                _initializationError = ex.ToString();
                RelayDiagnostics.Error("Could not initialize WebP encoder.", ex);
            }
        }
    }

    /// <summary>
    ///     The img2webp quality and effort method of one encode (the frame durations come with the frames).
    /// </summary>
    private readonly struct EncodeSettings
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
