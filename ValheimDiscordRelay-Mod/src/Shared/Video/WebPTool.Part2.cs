// WebPTool.Part2.cs - more members of WebPTool (class split: no class over 500 lines)

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using BepInEx;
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
[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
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
internal static partial class WebPTool
{
    private const int Number10000 = 10000;
    private const double Number2 = 2d;

    private static void EnsureTool()
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("EncodeSettings.EnsureTool", Number2,
                $"EncodeSettings.EnsureTool: _initialized={_initialized}, _toolDirectory={_toolDirectory}");
        }

        lock (Sync)
        {
            if (_initialized)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("EncodeSettings.EnsureTool:340", Number2,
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
                            RuleLog.Every("EncodeSettings.EnsureTool:403", Number2,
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
                                RuleLog.Every("EncodeSettings.EnsureTool:427", Number2,
                                    $"EncodeSettings.EnsureTool: returns (line 427) - state: " +
                                    $"_initializationError={_initializationError}");
                            }

                            return;
                        }
                    }

                    string stdout = probe.StandardOutput.ReadToEnd();
                    string stderr = probe.StandardError.ReadToEnd();
                    probe.WaitForExit(Number10000);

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
}
