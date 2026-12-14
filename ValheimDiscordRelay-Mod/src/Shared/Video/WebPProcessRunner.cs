// WebPProcessRunner.cs - At most a quarter of the machine's logical processors (at least one) may run encoder ...

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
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
internal static class WebPProcessRunner
{
    private const int Number5000 = 5000;
    private const int Number250 = 250;

    /// <summary>
    ///     At most a quarter of the machine's logical processors (at least one) may run encoder threads at the same
    ///     time: enough to be much faster on a big CPU, while a small one keeps its other threads for the game.
    /// </summary>
    private const int EncoderTimeoutMilliseconds = 120000;

    internal static readonly int MaxEncoderThreads = Math.Max(1, Environment.ProcessorCount / 4);

    /// <summary>The shared encoder thread budget; every img2webp process holds one slot while it runs.</summary>
    private static readonly SemaphoreSlim EncoderSlots = new(MaxEncoderThreads, MaxEncoderThreads);

    /// <summary>Set when the game is quitting: running encodes are killed and new ones refuse to start.</summary>
    private static volatile bool _cancelled;

    private static readonly object ActiveSync = new();
    private static readonly List<Process> ActiveProcesses = new();

    /// <summary>True once the game is quitting.</summary>
    internal static bool Cancelled => _cancelled;

    /// <summary>
    ///     Runs one img2webp process, but only once one of the shared encoder slots is free, so the whole game never
    ///     runs more than <see cref="MaxEncoderThreads" /> encoder threads at the same time (a death clip and a boss
    ///     clip finishing together share the budget instead of doubling it).
    /// </summary>
    internal static bool RunEncoder(string toolPath, string commandLine, string workingDirectory, string output,
        string label)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPProcessRunner.RunEncoder(toolPath={toolPath}, commandLine={commandLine}, " +
                $"workingDirectory={workingDirectory}, output={output}, label={label})");
        }

        while (!EncoderSlots.Wait(Number250))
        {
            if (_cancelled)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"WebPProcessRunner.RunEncoder: returns false (line 23) - inputs (toolPath={toolPath}, " +
                        $"commandLine={commandLine}, workingDirectory={workingDirectory}, output={output}, " +
                        $"label={label})");
                }

                return false;
            }
        }

        try
        {
            if (_cancelled)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose(
                        $"WebPProcessRunner.RunEncoder: returns false (line 29) - inputs (toolPath={toolPath}, " +
                        $"commandLine={commandLine}, workingDirectory={workingDirectory}, output={output}, " +
                        $"label={label})");
                }

                return false;
            }

            {
                bool runEncoderProcess = RunEncoderProcess(toolPath, commandLine, workingDirectory, output, label);
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPProcessRunner.RunEncoder: returns {runEncoderProcess} (line 31)");
                }

                return runEncoderProcess;
            }
        }
        finally
        {
            EncoderSlots.Release();
        }
    }

    private static bool RunEncoderProcess(string toolPath, string commandLine, string workingDirectory, string output,
        string label)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPProcessRunner.RunEncoderProcess(toolPath={toolPath}, commandLine={commandLine}, " +
                $"workingDirectory={workingDirectory}, output={output}, label={label})");
        }

        var psi = new ProcessStartInfo
        {
            FileName = toolPath,
            Arguments = commandLine,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using (var process = new Process())
        {
            process.StartInfo = psi;

            try
            {
                if (!process.Start())
                {
                    RelayDiagnostics.Error("img2webp process could not be started (" + label + ").");
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.RunEncoderProcess: returns false (line 62) - inputs " +
                                $"(toolPath={toolPath}, commandLine={commandLine}, " +
                                $"workingDirectory={workingDirectory}, output={output}, label={label})");
                        }

                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPProcessRunner.65: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Could not start img2webp (" + label + "). Executable='" + toolPath + "'.", ex);
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"WebPProcessRunner.RunEncoderProcess: returns false (line 68) - inputs " +
                            $"(toolPath={toolPath}, commandLine={commandLine}, " +
                            $"workingDirectory={workingDirectory}, output={output}, label={label})");
                    }

                    return false;
                }
            }

            // The game keeps running while a clip encodes (the player respawns and plays on), so the encoder must not
            // take CPU time away from it.
            try
            {
                process.PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPProcessRunner.75: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Debug("Could not lower the img2webp priority: " + ex.Message);
            }

            // Registered so a quit can kill it. Checked under the same lock CancelActive uses, so a quit that lands
            // between Start() and here still kills this process.
            lock (ActiveSync)
            {
                ActiveProcesses.Add(process);

                if (_cancelled)
                {
                    try
                    {
                        process.Kill();
                    }
                    catch (Exception caught)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.86: caught {caught.GetType().FullName}: {caught.Message}");
                        }
                    }
                }
            }

            try
            {
                string stdout = string.Empty;
                string stderr = string.Empty;
                Exception stdoutException = null;
                Exception stderrException = null;

                var stdoutThread = new Thread(() =>
                {
                    try
                    {
                        stdout = process.StandardOutput.ReadToEnd();
                    }
                    catch (Exception ex)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose($"WebPProcessRunner.100: caught {ex.GetType().FullName}: {ex.Message}");
                        }

                        stdoutException = ex;
                    }
                });

                var stderrThread = new Thread(() =>
                {
                    try
                    {
                        stderr = process.StandardError.ReadToEnd();
                    }
                    catch (Exception ex)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose($"WebPProcessRunner.106: caught {ex.GetType().FullName}: {ex.Message}");
                        }

                        stderrException = ex;
                    }
                });

                stdoutThread.IsBackground = true;
                stderrThread.IsBackground = true;
                stdoutThread.Start();
                stderrThread.Start();

                bool exited = process.WaitForExit(EncoderTimeoutMilliseconds);

                if (_cancelled)
                {
                    // The game is quitting and CancelActive killed the encoder. Do not wait for the reader threads
                    // (they are background threads and end on their own).
                    RelayDiagnostics.Info("WebP encode (" + label + ") cancelled because the game is quitting.");
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                    catch (Exception caught)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.122: caught {caught.GetType().FullName}: {caught.Message}");
                        }
                    }

                    WebPTool.SafeDelete(output);
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.RunEncoderProcess: returns false (line 123) - inputs " +
                                $"(toolPath={toolPath}, commandLine={commandLine}, " +
                                $"workingDirectory={workingDirectory}, output={output}, label={label})");
                        }

                        return false;
                    }
                }

                if (!exited)
                {
                    RelayDiagnostics.Error(
                        "img2webp (" + label + ") timed out after " + EncoderTimeoutMilliseconds +
                        " ms. Executable='" + toolPath +
                        "', Output='" + output + "'.");

                    try
                    {
                        process.Kill();
                    }
                    catch (Exception ex)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose($"WebPProcessRunner.135: caught {ex.GetType().FullName}: {ex.Message}");
                        }

                        RelayDiagnostics.Error("Could not terminate timed-out img2webp process.", ex);
                    }

                    stdoutThread.Join(Number5000);
                    stderrThread.Join(Number5000);
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.RunEncoderProcess: returns false (line 138) - inputs " +
                                $"(toolPath={toolPath}, commandLine={commandLine}, " +
                                $"workingDirectory={workingDirectory}, output={output}, label={label})");
                        }

                        return false;
                    }
                }

                stdoutThread.Join(Number5000);
                stderrThread.Join(Number5000);

                int exitCode = process.ExitCode;

                if (stdoutException != null)
                {
                    RelayDiagnostics.Error("Could not read img2webp stdout.", stdoutException);
                }

                if (stderrException != null)
                {
                    RelayDiagnostics.Error("Could not read img2webp stderr.", stderrException);
                }

                if (!string.IsNullOrWhiteSpace(stdout))
                {
                    RelayDiagnostics.Info("img2webp stdout (" + label + "):\n" + stdout.TrimEnd());
                }

                if (!string.IsNullOrWhiteSpace(stderr))
                {
                    RelayDiagnostics.Info("img2webp stderr (" + label + "):\n" + stderr.TrimEnd());
                }

                if (exitCode != 0)
                {
                    RelayDiagnostics.Error(
                        "img2webp failed (" + label + "). ExitCode=" + exitCode +
                        ", Output='" + output + "'.");
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.RunEncoderProcess: returns false (line 161) - inputs " +
                                $"(toolPath={toolPath}, commandLine={commandLine}, " +
                                $"workingDirectory={workingDirectory}, output={output}, label={label})");
                        }

                        return false;
                    }
                }

                if (!File.Exists(output) || new FileInfo(output).Length <= 0)
                {
                    RelayDiagnostics.Error(
                        "img2webp (" + label + ") returned exit code 0 but did not produce a usable output file: '" +
                        output + "'.");
                    WebPTool.SafeDelete(output);
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose(
                                $"WebPProcessRunner.RunEncoderProcess: returns false (line 169) - inputs " +
                                $"(toolPath={toolPath}, commandLine={commandLine}, " +
                                $"workingDirectory={workingDirectory}, output={output}, label={label})");
                        }

                        return false;
                    }
                }

                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose(
                            $"WebPProcessRunner.RunEncoderProcess: returns true (line 172) - inputs " +
                            $"(toolPath={toolPath}, commandLine={commandLine}, " +
                            $"workingDirectory={workingDirectory}, output={output}, label={label})");
                    }

                    return true;
                }
            }
            finally
            {
                lock (ActiveSync)
                {
                    ActiveProcesses.Remove(process);
                }
            }
        }
    }

    /// <summary>
    ///     Kills every running img2webp process and makes any encode that has not started yet return false at once.
    ///     Called when the game is quitting; a worker thread blocked in WaitForExit/ReadToEnd on the encoder would
    ///     otherwise keep the game from shutting down until the encoder (or its 2 minute timeout) finished.
    /// </summary>
    internal static void CancelActive()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.CancelActive: _cancelled={_cancelled}");
        }

        _cancelled = true;

        lock (ActiveSync)
        {
            foreach (Process active in ActiveProcesses)
            {
                try
                {
                    if (!active.HasExited)
                    {
                        active.Kill();
                    }
                }
                catch (Exception ex)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose($"WebPProcessRunner.223: caught {ex.GetType().FullName}: {ex.Message}");
                    }

                    RelayDiagnostics.Debug("Could not terminate img2webp during quit: " + ex.Message);
                }
            }
        }
    }
}
