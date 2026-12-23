// ClientCaptureService.Screenshot.cs - The manual hotkey screenshot path, with a built-in black-frame check and
// automatic ...

using System;
using System.Collections;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     The manual hotkey screenshot path, with a built-in black-frame check and automatic retry. A screenshot is
///     captured with one strategy after another until one produces a frame that is not black: the strategy this PC used
///     successfully last time first (it is saved between game sessions), then the rest in the default order, and
///     finally the newest frame from the rolling death-video buffer as a last resort. A strategy that rescues a black
///     frame becomes the new first choice, so a machine on which the fast path returns black only pays for the retries
///     once, not at every start.
/// </summary>
internal sealed partial class ClientCaptureService
{
    private const int LastCaptureFromEnd = 2; // the last strategy is the fallback, the one before it the last capture

    private const int BytesPerKilobyte = 1024;

    /// <summary>A readback normally completes within a few frames; give up on one that takes this long.</summary>
    private const float ScreenshotAttemptTimeoutSeconds = 3f;

    /// <summary>The screenshot render texture is kept this long after the last screenshot, then freed.</summary>
    private const float ScreenshotIdleReleaseSeconds = 60f;

    /// <summary>A buffered death-video frame older than this is not used as a screenshot.</summary>
    private const float BufferedFrameMaxAgeSeconds = 3f;

    private const string ScreenshotStrategyFileName = "ValheimDiscordRelay.ScreenshotStrategy.txt";

    /// <summary>
    ///     The real capture strategies, in their default order (the buffered-frame fallback is appended separately).
    /// </summary>
    private static readonly ScreenshotStrategy[] CaptureStrategies =
    {
        ScreenshotStrategy.Native,
        ScreenshotStrategy.Direct,
        ScreenshotStrategy.Blit,
        ScreenshotStrategy.Synchronous
    };

    /// <summary>
    ///     Time.unscaledTime at which the idle screenshot render texture is freed; 0 when nothing is scheduled.
    /// </summary>
    private float _screenshotIdleReleaseAt;

    /// <summary>
    ///     Dedicated to screenshots, so a hotkey press never shares render textures or scratch buffers with the rolling
    ///     death-video capture that is running at the same time.
    /// </summary>
    private ScreenCapturePipeline _screenshotPipeline;

    /// <summary>
    ///     The strategy the next screenshot starts with; loaded from the saved preference and moved forward when a
    ///     later strategy rescues a black frame.
    /// </summary>
    private ScreenshotStrategy _screenshotStrategy = ScreenshotStrategy.Native;

    private IEnumerator CaptureManualScreenshot()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenshotAttempt.CaptureManualScreenshot", LogSeconds,
                $"ScreenshotAttempt.CaptureManualScreenshot: _screenshotIdleReleaseAt={_screenshotIdleReleaseAt}, " +
                $"_screenshotPipeline={_screenshotPipeline}");
        }

        ScreenshotRunning = true;
        _screenshotIdleReleaseAt = 0f;

        try
        {
            string webhook = ClientConfig.ScreenshotWebhookFor(_screenshotMode);
            ScreenshotRun run = webhook.Length > 0 ? NewScreenshotRun() : EmptyScreenshotRun();

            // A freshly created render texture is warmed up with a throwaway capture a frame before the real one.
            if (run.FreshTextures)
            {
                yield return new WaitForEndOfFrame();
                WarmUpScreenshotPipeline();
            }

            for (int i = 0; i < run.Order.Length && run.Accepted == null; i++)
            {
                // Screen capture is only reliable once the frame has finished rendering, so every attempt, including a
                // retry, starts at the end of a frame.
                for (int frame = HideSceneAgain(); frame > 0; frame--)
                {
                    yield return null;
                }

                yield return new WaitForEndOfFrame();

                var attempt = new ScreenshotAttempt();
                StartScreenshotAttempt(run.Order[i], attempt, i == run.LastCaptureIndex);

                float deadline = Time.unscaledTime + ScreenshotAttemptTimeoutSeconds;
                while (IsAttemptRunning(attempt, deadline))
                {
                    yield return null;
                }

                RecordScreenshotAttempt(run, i, attempt);
            }

            if (webhook.Length > 0)
            {
                FinishScreenshotRun(webhook, run);
            }
        }
        finally
        {
            ScreenshotRunning = false;
            RestScreenshotPipeline();
        }
    }

    /// <summary>
    ///     The CPU scratch buffers go at once; the render texture stays for a minute in case another screenshot
    ///     follows, then TickScreenshotIdleRelease frees it.
    /// </summary>
    private void RestScreenshotPipeline()
    {
        if (_screenshotPipeline != null)
        {
            _screenshotPipeline.ReleaseScratchBuffers();
            _screenshotIdleReleaseAt = Time.unscaledTime + ScreenshotIdleReleaseSeconds;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RestScreenshotPipeline", LogSeconds,
                $"ClientCaptureService.RestScreenshotPipeline: _screenshotIdleReleaseAt={_screenshotIdleReleaseAt}");
        }
    }

    /// <summary>
    ///     True while the attempt has no result and its time is not up. As soon as its picture is known to be usable,
    ///     the HUD and the player come back: turning the picture into a PNG takes a moment longer and needs neither.
    /// </summary>
    private bool IsAttemptRunning(ScreenshotAttempt attempt, float deadline)
    {
        if (attempt.Usable && _sceneHider.Active)
        {
            _sceneHider.Restore();
        }

        bool running = !attempt.Done && Time.unscaledTime < deadline;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.IsAttemptRunning", LogSeconds,
                $"ClientCaptureService.IsAttemptRunning: returns {running} - usable={attempt.Usable}");
        }

        return running;
    }

    /// <summary>
    ///     Before a retry: hides the HUD again when the attempt before already brought it back. Returns how many frames
    ///     to wait until it is gone (0 when nothing was hidden).
    /// </summary>
    private int HideSceneAgain()
    {
        bool hidden = _screenshotMode != ScreenshotMode.Normal && !_sceneHider.Active &&
                      _sceneHider.Apply(_screenshotMode);
        int settleFrames = hidden ? HiddenSettleFrames : 0;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.HideSceneAgain", LogSeconds,
                $"ClientCaptureService.HideSceneAgain: returns {settleFrames} - mode={_screenshotMode}");
        }

        return settleFrames;
    }

    /// <summary>A run without any attempt: no webhook is set, so nothing is captured.</summary>
    private ScreenshotRun EmptyScreenshotRun()
    {
        RelayDiagnostics.Warning("Screenshot (" + _screenshotMode +
                                 ") requested, but no webhook is set for it and [Screenshots] Server - Webhook URL " +
                                 "is empty.");
        var run = new ScreenshotRun { Order = Array.Empty<ScreenshotStrategy>() };
        ModLog.Verbose($"ClientCaptureService.EmptyScreenshotRun: returns a run of {run.Order.Length} attempt(s)");
        return run;
    }

    /// <summary>Reads everything the screenshot needs at the moment of the key press.</summary>
    private ScreenshotRun NewScreenshotRun()
    {
        var run = new ScreenshotRun();
        run.PlayerName = ClientConfig.IncludeScreenshotPlayerName.Value
            ? ClientTextUtils.GetLocalPlayerName()
            : "Valheim Player";
        run.Order = BuildScreenshotStrategyOrder();
        run.GoodStrategy = run.Order[0];
        run.LastCaptureIndex = run.Order.Length - LastCaptureFromEnd;
        run.Context = DescribeScreenshotContext();
        run.FreshTextures = run.Order[0] != ScreenshotStrategy.Synchronous &&
                            (_screenshotPipeline == null || !_screenshotPipeline.HasLiveTextures);

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.NewScreenshotRun", LogSeconds,
                $"ClientCaptureService.NewScreenshotRun: returns {run.Context} - fresh={run.FreshTextures}, " +
                $"attempts={run.Order.Length}");
        }

        return run;
    }

    private void WarmUpScreenshotPipeline()
    {
        if (_screenshotPipeline == null)
        {
            _screenshotPipeline = new ScreenCapturePipeline();
        }

        _screenshotPipeline.WarmUp();

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.WarmUpScreenshotPipeline", LogSeconds,
                $"ClientCaptureService.WarmUpScreenshotPipeline: pipeline={_screenshotPipeline}");
        }
    }

    /// <summary>Keeps a usable frame, or the best black one, and says why an attempt was not good enough.</summary>
    private void RecordScreenshotAttempt(ScreenshotRun run, int index, ScreenshotAttempt attempt)
    {
        ScreenshotStrategy strategy = run.Order[index];
        string tail = index == run.Order.Length - 1 ? "." : "; retrying.";
        string attemptLabel = "Screenshot attempt " + (index + 1) + "/" + run.Order.Length + " (" + strategy + ")";

        if (!attempt.Done)
        {
            // A late callback must not touch anything.
            attempt.Abandoned = true;
            RelayDiagnostics.Warning(attemptLabel + " timed out waiting for the GPU readback" + tail);
        }
        else if (!attempt.Failed && !attempt.Black && attempt.Image != null)
        {
            run.Accepted = attempt;
            run.GoodIndex = index;
            run.GoodStrategy = strategy;
        }
        else
        {
            if (attempt.Image != null)
            {
                run.BlackFallback = attempt;
            }

            WarnAboutAttempt(attemptLabel, attempt, tail);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.RecordScreenshotAttempt", LogSeconds,
                $"ClientCaptureService.RecordScreenshotAttempt: index={index}, strategy={strategy}, " +
                $"done={attempt.Done}, accepted={run.Accepted != null}");
        }
    }

    private static void WarnAboutAttempt(string attemptLabel, ScreenshotAttempt attempt, string tail)
    {
        if (attempt.Failed)
        {
            RelayDiagnostics.Warning(attemptLabel + " failed" +
                                     (string.IsNullOrEmpty(attempt.Note) ? string.Empty : ": " + attempt.Note) +
                                     tail);
        }
        else
        {
            RelayDiagnostics.Warning(attemptLabel + " came back black (" + attempt.Stats + ")" + tail);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.WarnAboutAttempt", LogSeconds,
                $"ClientCaptureService.WarnAboutAttempt: label={attemptLabel}, failed={attempt.Failed}");
        }
    }

    /// <summary>Logs how the run went and queues the best frame for upload.</summary>
    private void FinishScreenshotRun(string webhook, ScreenshotRun run)
    {
        LogScreenshotOutcome(run);

        ScreenshotAttempt toSend = run.Accepted;

        if (toSend == null)
        {
            toSend = run.BlackFallback;

            if (toSend != null)
            {
                RelayDiagnostics.Warning(
                    "Every screenshot attempt was black or failed; sending the last frame anyway (the screen may " +
                    "genuinely be black).");
            }
        }

        if (toSend == null)
        {
            RelayDiagnostics.Error("Screenshot capture failed: no attempt produced an image.");
        }
        else
        {
            QueueScreenshotUpload(webhook, run.PlayerName, toSend.Image, toSend.Extension, toSend.ContentType,
                toSend.FilenameSuffix + ModeFileSuffix(_screenshotMode));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.FinishScreenshotRun", LogSeconds,
                $"ClientCaptureService.FinishScreenshotRun: player={run.PlayerName}, sending={toSend != null}");
        }
    }

    private void LogScreenshotOutcome(ScreenshotRun run)
    {
        ScreenshotAttempt accepted = run.Accepted;
        ScreenshotStrategy goodStrategy = run.GoodStrategy;

        // One context line per screenshot, whatever the outcome: whether a player existed, whether the game was loading
        // or teleporting, and what the capture texture looked like. This is what tells a screen that was genuinely
        // black (loading screen, menu) apart from a capture that really failed.
        RelayDiagnostics.Info("Screenshot context: " + run.Context + ", freshTextures=" + run.FreshTextures + ", " +
                              (_screenshotPipeline != null
                                  ? _screenshotPipeline.DescribeTextures()
                                  : "captureTexture=none") + ".");

        if (accepted != null && goodStrategy == ScreenshotStrategy.BufferedFrame)
        {
            RelayDiagnostics.Warning(
                "Every full-size capture strategy failed or came back black; sending the newest buffered death-video " +
                "frame instead (" +
                accepted.Width + "x" + accepted.Height + ", " + accepted.Stats + ").");
        }
        else if (accepted != null && run.GoodIndex > 0)
        {
            // An earlier strategy gave a black or failed frame and a later one gave a real picture: start with the
            // working one from now on, including in the next game session.
            _screenshotStrategy = goodStrategy;
            SaveScreenshotStrategy(goodStrategy);
            RelayDiagnostics.Info("Screenshot recovered with the " + goodStrategy + " strategy after " +
                                  run.GoodIndex +
                                  " black/failed attempt(s); it is saved as this PC's first-choice strategy from now " +
                                  "on.");
        }
        else
        {
            // nothing else to do for this case
        }

        if (accepted != null)
        {
            // One line per screenshot, even when nothing went wrong, so a "my screenshot is black" report can be
            // checked against what the capture actually measured (real brightness here means the problem is
            // downstream).
            RelayDiagnostics.Info("Screenshot captured with the " + goodStrategy + " strategy (attempt " +
                                  (run.GoodIndex + 1) + "/" +
                                  run.Order.Length + "): " + accepted.Width + "x" + accepted.Height + ", " +
                                  accepted.Stats +
                                  ", " + accepted.Extension.ToUpperInvariant() + " " +
                                  accepted.Image.Length / BytesPerKilobyte + " KB.");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.LogScreenshotOutcome", LogSeconds,
                $"ClientCaptureService.LogScreenshotOutcome: strategy={goodStrategy}, goodIndex={run.GoodIndex}");
        }
    }

    // --------------------------------------------------------------------------------------------------------- The
    // screenshot itself
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>What one screenshot request has worked out and gathered so far.</summary>
    private sealed class ScreenshotRun
    {
        internal ScreenshotAttempt Accepted;
        internal ScreenshotAttempt BlackFallback;
        internal string Context;
        internal bool FreshTextures;
        internal int GoodIndex = -1;
        internal ScreenshotStrategy GoodStrategy;

        // The last attempt is the buffered-frame fallback, which never encodes a black image; so the last real capture
        // is the one that keeps its (black) result in case nothing better turns up.
        internal int LastCaptureIndex;
        internal ScreenshotStrategy[] Order;
        internal string PlayerName;
    }

    /// <summary>
    ///     How a screenshot frame is obtained. The first four capture the screen; they are tried in this order unless a
    ///     saved preference moves one to the front. <see cref="BufferedFrame" /> is always the very last resort.
    /// </summary>
    private enum ScreenshotStrategy
    {
        /// <summary>
        ///     GPU capture into a render texture, read back in its own RGBA32 layout; alpha dropped on the CPU (no GPU
        ///     format conversion).
        /// </summary>
        Native = 0,

        /// <summary>
        ///     GPU capture into a render texture, read back asynchronously as RGB24 straight from that texture.
        /// </summary>
        Direct = 1,

        /// <summary>
        ///     Same, but copied through an intermediate render texture first (the path death-video frames take).
        /// </summary>
        Blit = 2,

        /// <summary>
        ///     Unity's synchronous CaptureScreenshotAsTexture. Stalls the game for a moment, but reads the screen
        ///     itself.
        /// </summary>
        Synchronous = 3,

        /// <summary>
        ///     Not a capture: re-uses the newest frame of the rolling death-video buffer (at most the death-video
        ///     resolution, sent as JPEG). Only available while death-video recording is on. Never saved as the
        ///     preferred strategy.
        /// </summary>
        BufferedFrame = 4
    }

    /// <summary>
    ///     The outcome of one capture attempt. A worker thread fills it in and sets Done last; the main thread reads
    ///     the rest only once Done is true.
    /// </summary>
    private sealed class ScreenshotAttempt
    {
        internal volatile bool Abandoned;
        internal bool Black;
        internal string ContentType = "image/png";
        internal volatile bool Done;

        internal string Extension = "png";
        internal bool Failed;

        /// <summary>
        ///     Appended to the uploaded file name (before the extension) to show the image is not a normal screenshot.
        /// </summary>
        internal string FilenameSuffix = string.Empty;

        internal int Height;

        /// <summary>
        ///     Encoded image bytes; only produced for a usable frame, or for the last capture attempt so there is
        ///     always something to send.
        /// </summary>
        internal byte[] Image;

        /// <summary>Why the attempt failed, when known; appended to the log line.</summary>
        internal string Note;

        internal FrameMeasure.FrameStats Stats;

        /// <summary>The pixels are there and not black; the PNG may still be in the making.</summary>
        internal volatile bool Usable;

        internal int Width;
    }
}
