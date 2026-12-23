// WebPTool.Part2.cs - more members of WebPTool (class split: no class over 500 lines)

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using BepInEx;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

internal static partial class WebPTool
{
    private const int ProbeTimeoutMs = 10000;
    private const double LogSeconds = 2d;

    private static void EnsureTool()
    {
        lock (Sync)
        {
            if (!_initialized)
            {
                _initialized = true;
                Initialize();
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.EnsureTool", LogSeconds,
                $"WebPTool.EnsureTool: tool={_toolPath}, error={_initializationError}");
        }
    }

    private static void Initialize()
    {
        try
        {
            string root = Path.Combine(Paths.CachePath, "ValheimDiscordRelay", "WebPTool");
            Directory.CreateDirectory(root);
            _toolDirectory = root;
            ExtractResources(root);

            string path = Path.Combine(root, "img2webp.exe");
            if (File.Exists(path))
            {
                _toolPath = path;
                RelayDiagnostics.Info("WebP encoder extracted to: " + _toolPath);
                ProbeTool();
            }
            else
            {
                Fail("Embedded img2webp.exe was not found after extraction. Expected: " + path);
            }
        }
        catch (Exception ex)
        {
            RuleLog.Verbose($"WebPTool.Initialize: caught {ex.GetType().FullName}: {ex.Message}");
            _initializationError = ex.ToString();
            RelayDiagnostics.Error("Could not initialize WebP encoder.", ex);
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.Initialize", LogSeconds,
                $"WebPTool.Initialize: directory={_toolDirectory}, error={_initializationError}");
        }
    }

    private static void Fail(string reason)
    {
        _initializationError = reason;
        RelayDiagnostics.Error(reason);
        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.Fail", LogSeconds, $"WebPTool.Fail: reason={reason}");
        }
    }

    private static void ExtractResources(string root)
    {
        Assembly assembly = typeof(WebPTool).Assembly;
        const string prefix = "ValheimDiscordRelay.EmbeddedWebP.";
        string[] resources = assembly.GetManifestResourceNames();
        RelayDiagnostics.Info("WebP embedded resources found: " + string.Join(", ", resources));
        foreach (string resourceName in resources)
        {
            string fileName = resourceName.StartsWith(prefix, StringComparison.Ordinal)
                ? resourceName.Substring(prefix.Length)
                : string.Empty;
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                ExtractResource(assembly, resourceName, Path.Combine(root, fileName));
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.ExtractResources", LogSeconds,
                $"WebPTool.ExtractResources: root={root}, {resources.Length} resource(s)");
        }
    }

    /// <summary>Expected outcome: the file is on disk; one of the right size already there is kept.</summary>
    private static void ExtractResource(Assembly assembly, string resourceName, string destination)
    {
        using (Stream input = assembly.GetManifestResourceStream(resourceName))
        {
            if (input == null)
            {
                RelayDiagnostics.Error("Could not open embedded WebP resource: " + resourceName);
            }
            else if (!File.Exists(destination) || new FileInfo(destination).Length != input.Length)
            {
                using (FileStream output = File.Create(destination))
                {
                    input.CopyTo(output);
                }
            }
            else
            {
                // the file of the right size is already there and stays
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.ExtractResource", LogSeconds,
                $"WebPTool.ExtractResource: resource={resourceName}, destination={destination}");
        }
    }

    /// <summary>Starts the encoder once with -version, so a broken one shows up in the log at the start.</summary>
    private static void ProbeTool()
    {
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
            if (probe.Start())
            {
                string stdout = probe.StandardOutput.ReadToEnd();
                string stderr = probe.StandardError.ReadToEnd();
                probe.WaitForExit(ProbeTimeoutMs);
                RelayDiagnostics.Info(
                    "WebP encoder startup probe completed. ExitCode=" + probe.ExitCode +
                    "\nSTDOUT:\n" + (string.IsNullOrWhiteSpace(stdout) ? "[no output]" : stdout.TrimEnd()) +
                    "\nSTDERR:\n" + (string.IsNullOrWhiteSpace(stderr) ? "[no output]" : stderr.TrimEnd()));
            }
            else
            {
                Fail("img2webp process could not be started during startup probe.");
            }
        }

        if (RuleLog.IsOn())
        {
            RuleLog.Every("WebPTool.ProbeTool", LogSeconds,
                $"WebPTool.ProbeTool: tool={_toolPath}, error={_initializationError}");
        }
    }
}
