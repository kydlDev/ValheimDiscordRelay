// WebPTool.Part2.cs - more members of WebPTool (class split: no class over 500 lines)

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

internal static partial class WebPTool
{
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
}
