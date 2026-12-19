// ClientCaptureService.ScreenshotStrategy.cs - Identifies the graphics setup the saved strategy was found on. If the
// player changes ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using BepInEx;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

internal sealed partial class ClientCaptureService
{
    // --------------------------------------------------------------------------------------------------------- Saved
    // strategy preference (survives game restarts)
    // ---------------------------------------------------------------------------------------------------------

    private static string ScreenshotStrategyFilePath => Path.Combine(Paths.CachePath, ScreenshotStrategyFileName);

    /// <summary>
    ///     Identifies the graphics setup the saved strategy was found on. If the player changes GPU or graphics API the
    ///     saved value no longer applies and detection starts over.
    /// </summary>
    private static string CurrentGraphicsSignature()
    {
        {
            string currentGraphicsSignature = SystemInfo.graphicsDeviceType + " | " + SystemInfo.graphicsDeviceName;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.CurrentGraphicsSignature:31", Number2,
                    $"ClientCaptureService.CurrentGraphicsSignature: returns {currentGraphicsSignature} (line 31)");
            }

            return currentGraphicsSignature;
        }
    }

    /// <summary>
    ///     Loads the strategy that worked on this PC in an earlier session (if any) and makes it the first one tried.
    ///     Called once at startup.
    /// </summary>
    private void LoadSavedScreenshotStrategy()
    {
        try
        {
            ApplySavedScreenshotStrategy();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.ScreenshotStrategy.91: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Screenshot capture: could not read the saved strategy (" + ex.Message +
                                     "); starting with the " + _screenshotStrategy + " strategy.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.LoadSavedScreenshotStrategy: _screenshotStrategy={_screenshotStrategy}");
        }
    }

    private void ApplySavedScreenshotStrategy()
    {
        string path = ScreenshotStrategyFilePath;

        if (!File.Exists(path))
        {
            RelayDiagnostics.Info("Screenshot capture: no saved strategy for this PC yet; starting with the " +
                                  _screenshotStrategy + " strategy.");
        }
        else
        {
            string strategyText;
            string graphics;
            ReadScreenshotStrategyFile(path, out strategyText, out graphics);

            ScreenshotStrategy parsed;
            if (IsUsableStrategy(strategyText, out parsed))
            {
                AdoptSavedStrategy(parsed, graphics);
            }
            else
            {
                RelayDiagnostics.Warning("Screenshot capture: ignoring the saved strategy file (unreadable " +
                                         "strategy '" + strategyText + "'); starting with the " +
                                         _screenshotStrategy + " strategy.");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.ApplySavedScreenshotStrategy: path={path}, " +
                $"_screenshotStrategy={_screenshotStrategy}");
        }
    }

    private static void ReadScreenshotStrategyFile(string path, out string strategyText, out string graphics)
    {
        strategyText = null;
        graphics = null;

        foreach (string line in File.ReadAllLines(path))
        {
            string key;
            string value;
            if (!TrySplitStrategyLine(line, out key, out value))
            {
                // a comment or a line without a value: nothing to read
            }
            else if (key.Equals("strategy", StringComparison.OrdinalIgnoreCase))
            {
                strategyText = value;
            }
            else if (key.Equals("graphics", StringComparison.OrdinalIgnoreCase))
            {
                graphics = value;
            }
            else
            {
                // nothing else to do for this case
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.ReadScreenshotStrategyFile: strategy={strategyText}, graphics={graphics}");
        }
    }

    private static bool TrySplitStrategyLine(string line, out string key, out string value)
    {
        key = null;
        value = null;
        int separator = line.IndexOf('=');
        bool ok = !line.StartsWith("#", StringComparison.Ordinal) && separator > 0;

        if (ok)
        {
            key = line.Substring(0, separator).Trim();
            value = line.Substring(separator + 1).Trim();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ClientCaptureService.TrySplitStrategyLine: returns {ok} (line 100) - key={key}");
        }

        return ok;
    }

    private static bool IsUsableStrategy(string strategyText, out ScreenshotStrategy parsed)
    {
        parsed = ScreenshotStrategy.Native;
        bool valid = !string.IsNullOrEmpty(strategyText) &&
                     Enum.TryParse(strategyText, true, out parsed) &&
                     Array.IndexOf(CaptureStrategies, parsed) >= 0;

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ClientCaptureService.IsUsableStrategy: returns {valid} (line 118) - parsed={parsed}");
        }

        return valid;
    }

    /// <summary>Uses the saved strategy, but only on the graphics device it was found on.</summary>
    private void AdoptSavedStrategy(ScreenshotStrategy parsed, string graphics)
    {
        string current = CurrentGraphicsSignature();

        if (!string.Equals(graphics, current, StringComparison.Ordinal))
        {
            RelayDiagnostics.Info("Screenshot capture: the saved strategy (" + parsed + ") was found on '" +
                                  graphics + "' but this session runs on '" + current +
                                  "'; ignoring it and starting with the " + _screenshotStrategy + " strategy.");
        }
        else
        {
            _screenshotStrategy = parsed;
            RelayDiagnostics.Info("Screenshot capture: starting with the " + parsed + " strategy saved for this PC (" +
                                  current + ").");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.AdoptSavedStrategy: parsed={parsed}, graphics={graphics}, current={current}");
        }
    }

    private static void SaveScreenshotStrategy(ScreenshotStrategy strategy)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SaveScreenshotStrategy", Number2,
                $"ClientCaptureService.SaveScreenshotStrategy(strategy={strategy})");
        }

        try
        {
            string text =
                "# ValheimDiscordRelay: the screenshot capture strategy that worked on this PC. Delete this file to " +
                "detect it again." +
                Environment.NewLine +
                "strategy=" + strategy + Environment.NewLine +
                "graphics=" + CurrentGraphicsSignature() + Environment.NewLine +
                "saved=" + WallClock.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine;

            File.WriteAllText(ScreenshotStrategyFilePath, text);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.ScreenshotStrategy.111: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Screenshot capture: could not save the working strategy (" + ex.Message +
                                     "); it will be detected again next session.");
        }
    }

    /// <summary>
    ///     The strategies for one screenshot: the preferred one, the other capture strategies in default order, then
    ///     the buffered-frame fallback.
    /// </summary>
    private ScreenshotStrategy[] BuildScreenshotStrategyOrder()
    {
        var order = new ScreenshotStrategy[CaptureStrategies.Length + 1];
        int next = 0;

        order[next++] = _screenshotStrategy;

        for (int i = 0; i < CaptureStrategies.Length; i++)
        {
            if (CaptureStrategies[i] != _screenshotStrategy)
            {
                order[next++] = CaptureStrategies[i];
            }
        }

        order[next] = ScreenshotStrategy.BufferedFrame;
        {
            ScreenshotStrategy[] buildScreenshotStrategyOrder = order;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.BuildScreenshotStrategyOrder:136", Number2,
                    $"ClientCaptureService.BuildScreenshotStrategyOrder: returns {buildScreenshotStrategyOrder} " +
                    $"(line 136)");
            }

            return buildScreenshotStrategyOrder;
        }
    }

    // --------------------------------------------------------------------------------------------------------- Idle
    // release of the screenshot render texture
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Frees the screenshot render texture once it has been idle for <see cref="ScreenshotIdleReleaseSeconds" /> (a
    ///     4K render texture is ~33 MB). Called every frame from Tick.
    /// </summary>
    private void TickScreenshotIdleRelease()
    {
        if (_screenshotIdleReleaseAt <= 0f || ScreenshotRunning || Time.unscaledTime < _screenshotIdleReleaseAt)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.TickScreenshotIdleRelease:151", Number2,
                    $"ClientCaptureService.TickScreenshotIdleRelease: returns (line 151) - when " +
                    $"_screenshotIdleReleaseAt <= 0f || _screenshotInProgress || Time.unscaledTime < _: " +
                    $"_screenshotIdleReleaseAt={_screenshotIdleReleaseAt}, " +
                    $"_screenshotInProgress={ScreenshotRunning}, Time.unscaledTime={Time.unscaledTime}");
            }

            return;
        }

        _screenshotIdleReleaseAt = 0f;

        if (_screenshotPipeline != null)
        {
            _screenshotPipeline.ReleaseResources();
            RelayDiagnostics.Debug("[Screenshot] Released the idle screenshot render textures.");
        }
    }
}
