// WebPProcessRunner.cs - At most a quarter of the machine's logical processors (at least one) may run encoder ...

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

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
        bool success = false;

        using (var process = new Process())
        {
            process.StartInfo = new ProcessStartInfo
            {
                FileName = toolPath,
                Arguments = commandLine,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            if (TryStart(process, toolPath, label))
            {
                LowerPriority(process);
                Register(process);

                try
                {
                    success = AwaitEncoder(process, toolPath, output, label);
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

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPProcessRunner.RunEncoderProcess: returns {success} (line 172) - inputs " +
                $"(toolPath={toolPath}, commandLine={commandLine}, workingDirectory={workingDirectory}, " +
                $"output={output}, label={label})");
        }

        return success;
    }

    private static bool TryStart(Process process, string toolPath, string label)
    {
        bool started = false;

        try
        {
            started = process.Start();

            if (!started)
            {
                RelayDiagnostics.Error("img2webp process could not be started (" + label + ").");
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPProcessRunner.65: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not start img2webp (" + label + "). Executable='" + toolPath + "'.", ex);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.TryStart: returns {started} (line 62) - label={label}");
        }

        return started;
    }

    /// <summary>
    ///     The game keeps running while a clip encodes (the player respawns and plays on), so the encoder must not take
    ///     CPU time away from it.
    /// </summary>
    private static void LowerPriority(Process process)
    {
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

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.LowerPriority: process={process}");
        }
    }

    /// <summary>
    ///     Registered so a quit can kill it. Checked under the same lock CancelActive uses, so a quit that lands
    ///     between Start() and here still kills this process.
    /// </summary>
    private static void Register(Process process)
    {
        lock (ActiveSync)
        {
            ActiveProcesses.Add(process);

            if (_cancelled)
            {
                TryKill(process, false);
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.Register: cancelled={_cancelled}");
        }
    }

    /// <summary>Kills the process (only if it still runs, when asked); the failure, or null when it worked.</summary>
    private static Exception TryKill(Process process, bool onlyIfRunning)
    {
        Exception failure = null;

        try
        {
            if (!onlyIfRunning || !process.HasExited)
            {
                process.Kill();
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"WebPProcessRunner.86: caught {caught.GetType().FullName}: {caught.Message}");
            }

            failure = caught;
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPProcessRunner.TryKill: returns {failure} (line 122) - onlyIfRunning={onlyIfRunning}");
        }

        return failure;
    }

    /// <summary>What one reader thread got from one of the encoder's output streams.</summary>
    private sealed class StreamText
    {
        internal string Text = string.Empty;
        internal Exception Failure;
    }

    private static Thread StartReader(Func<string> read, StreamText result)
    {
        var thread = new Thread(() =>
        {
            try
            {
                result.Text = read();
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"WebPProcessRunner.100: caught {ex.GetType().FullName}: {ex.Message}");
                }

                result.Failure = ex;
            }
        });

        thread.IsBackground = true;
        thread.Start();

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.StartReader: returns {thread} (line 106)");
        }

        return thread;
    }

    /// <summary>Waits for the encoder (or the end of the game) and judges how it ended.</summary>
    private static bool AwaitEncoder(Process process, string toolPath, string output, string label)
    {
        var stdout = new StreamText();
        var stderr = new StreamText();
        Thread stdoutThread = StartReader(() => process.StandardOutput.ReadToEnd(), stdout);
        Thread stderrThread = StartReader(() => process.StandardError.ReadToEnd(), stderr);

        bool exited = process.WaitForExit(EncoderTimeoutMilliseconds);
        bool success;

        if (_cancelled)
        {
            success = AbandonCancelled(process, output, label);
        }
        else if (!exited)
        {
            success = AbandonTimedOut(process, toolPath, output, label);
            stdoutThread.Join(Number5000);
            stderrThread.Join(Number5000);
        }
        else
        {
            stdoutThread.Join(Number5000);
            stderrThread.Join(Number5000);
            success = JudgeFinished(process, output, label, stdout, stderr);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.AwaitEncoder: returns {success} (line 138) - label={label}");
        }

        return success;
    }

    /// <summary>
    ///     The game is quitting and CancelActive killed the encoder. Do not wait for the reader threads (they are
    ///     background threads and end on their own).
    /// </summary>
    private static bool AbandonCancelled(Process process, string output, string label)
    {
        RelayDiagnostics.Info("WebP encode (" + label + ") cancelled because the game is quitting.");
        TryKill(process, true);
        WebPTool.SafeDelete(output);

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.AbandonCancelled: returns false (line 123) - output={output}");
        }

        return false;
    }

    private static bool AbandonTimedOut(Process process, string toolPath, string output, string label)
    {
        RelayDiagnostics.Error(
            "img2webp (" + label + ") timed out after " + EncoderTimeoutMilliseconds +
            " ms. Executable='" + toolPath +
            "', Output='" + output + "'.");

        Exception failure = TryKill(process, false);
        if (failure != null)
        {
            RelayDiagnostics.Error("Could not terminate timed-out img2webp process.", failure);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.AbandonTimedOut: returns false (line 138) - output={output}");
        }

        return false;
    }

    /// <summary>The encoder ended in time: report what it printed, then check its exit code and output.</summary>
    private static bool JudgeFinished(Process process, string output, string label, StreamText stdout,
        StreamText stderr)
    {
        int exitCode = process.ExitCode;
        ReportStreams(label, stdout, stderr);

        bool success = exitCode == 0;

        if (!success)
        {
            RelayDiagnostics.Error(
                "img2webp failed (" + label + "). ExitCode=" + exitCode +
                ", Output='" + output + "'.");
        }
        else if (!File.Exists(output) || new FileInfo(output).Length <= 0)
        {
            RelayDiagnostics.Error(
                "img2webp (" + label + ") returned exit code 0 but did not produce a usable output file: '" +
                output + "'.");
            WebPTool.SafeDelete(output);
            success = false;
        }
        else
        {
            // The output file is there and not empty: the encode worked.
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"WebPProcessRunner.JudgeFinished: returns {success} (line 172) - exitCode={exitCode}");
        }

        return success;
    }

    private static void ReportStreams(string label, StreamText stdout, StreamText stderr)
    {
        if (stdout.Failure != null)
        {
            RelayDiagnostics.Error("Could not read img2webp stdout.", stdout.Failure);
        }

        if (stderr.Failure != null)
        {
            RelayDiagnostics.Error("Could not read img2webp stderr.", stderr.Failure);
        }

        if (!string.IsNullOrWhiteSpace(stdout.Text))
        {
            RelayDiagnostics.Info("img2webp stdout (" + label + "):\n" + stdout.Text.TrimEnd());
        }

        if (!string.IsNullOrWhiteSpace(stderr.Text))
        {
            RelayDiagnostics.Info("img2webp stderr (" + label + "):\n" + stderr.Text.TrimEnd());
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Verbose(
                $"WebPProcessRunner.ReportStreams: label={label}, stdout={stdout.Text.Length} chars, " +
                $"stderr={stderr.Text.Length} chars");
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
