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

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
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
            string path = ScreenshotStrategyFilePath;
            if (!File.Exists(path))
            {
                RelayDiagnostics.Info("Screenshot capture: no saved strategy for this PC yet; starting with the " +
                                      _screenshotStrategy + " strategy.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ClientCaptureService.LoadSavedScreenshotStrategy: returns (line 47) - when " +
                            $"!File.Exists(path): path={path}");
                    }

                    return;
                }
            }

            string strategyText = null;
            string graphics = null;

            foreach (string line in File.ReadAllLines(path))
            {
                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                int separator = line.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();

                if (key.Equals("strategy", StringComparison.OrdinalIgnoreCase))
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

            ScreenshotStrategy parsed = ScreenshotStrategy.Native;
            bool valid = !string.IsNullOrEmpty(strategyText) &&
                         Enum.TryParse(strategyText, true, out parsed) &&
                         Array.IndexOf(CaptureStrategies, parsed) >= 0;

            if (!valid)
            {
                RelayDiagnostics.Warning("Screenshot capture: ignoring the saved strategy file (unreadable strategy '" +
                                         strategyText + "'); starting with the " + _screenshotStrategy + " strategy.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ClientCaptureService.LoadSavedScreenshotStrategy: returns (line 79) - when !valid: " +
                            $"valid={valid}");
                    }

                    return;
                }
            }

            string current = CurrentGraphicsSignature();
            if (!string.Equals(graphics, current, StringComparison.Ordinal))
            {
                RelayDiagnostics.Info("Screenshot capture: the saved strategy (" + parsed + ") was found on '" +
                                      graphics + "' but this session runs on '" + current +
                                      "'; ignoring it and starting with the " + _screenshotStrategy + " strategy.");
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Verbose(
                            $"ClientCaptureService.LoadSavedScreenshotStrategy: returns (line 87) - when " +
                            $"!string.Equals(graphics, current, StringComparison.Ordinal): graphics={graphics}, " +
                            $"current={current}, StringComparison.Ordinal={StringComparison.Ordinal}");
                    }

                    return;
                }
            }

            _screenshotStrategy = parsed;
            RelayDiagnostics.Info("Screenshot capture: starting with the " + parsed + " strategy saved for this PC (" +
                                  current + ").");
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
                "saved=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + Environment.NewLine;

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
