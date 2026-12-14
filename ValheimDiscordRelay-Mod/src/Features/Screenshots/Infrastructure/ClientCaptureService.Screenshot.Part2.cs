// ClientCaptureService.Screenshot.Part2.cs - Part 2 of ClientCaptureService (split out so the class stays under the
// size limit)

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Shared.Video;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>Part 2 of ClientCaptureService (split out so the class stays under the size limit).</summary>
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
internal sealed partial class ClientCaptureService
{
    /// <summary>
    ///     Starts one capture attempt with the given strategy. Sets <see cref="ScreenshotAttempt.Done" /> when the
    ///     result (or a failure) is known: immediately for the synchronous and buffered-frame strategies, a few frames
    ///     later for the async ones.
    /// </summary>
    /// <param name="strategy">How to obtain the frame.</param>
    /// <param name="attempt">Receives the outcome.</param>
    /// <param name="encodeEvenIfBlack">
    ///     Encode a PNG even when the frame is black (used for the last real capture attempt).
    /// </param>
    private void StartScreenshotAttempt(ScreenshotStrategy strategy, ScreenshotAttempt attempt, bool encodeEvenIfBlack)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StartScreenshotAttempt", Number2,
                $"ClientCaptureService.StartScreenshotAttempt(strategy={strategy}, attempt={attempt}, " +
                $"encodeEvenIfBlack={encodeEvenIfBlack})");
        }

        try
        {
            if (strategy == ScreenshotStrategy.Synchronous)
            {
                CaptureScreenshotSynchronously(attempt, encodeEvenIfBlack);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.StartScreenshotAttempt:31", Number2,
                            $"ClientCaptureService.StartScreenshotAttempt: returns (line 31) - inputs " +
                            $"(strategy={strategy}, attempt={attempt}, encodeEvenIfBlack={encodeEvenIfBlack})");
                    }

                    return;
                }
            }

            if (strategy == ScreenshotStrategy.BufferedFrame)
            {
                if (_screenshotMode != ScreenshotMode.Normal)
                {
                    // The buffered death-video frames still show the HUD and the player.
                    attempt.Failed = true;
                    attempt.Note = "buffered frames are not used for HUD-free screenshots";
                    attempt.Done = true;
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ClientCaptureService.StartScreenshotAttempt:42", Number2,
                                $"ClientCaptureService.StartScreenshotAttempt: returns (line 42) - inputs " +
                                $"(strategy={strategy}, attempt={attempt}, encodeEvenIfBlack={encodeEvenIfBlack})");
                        }

                        return;
                    }
                }

                CaptureScreenshotFromBufferedFrame(attempt);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.StartScreenshotAttempt:46", Number2,
                            $"ClientCaptureService.StartScreenshotAttempt: returns (line 46) - inputs " +
                            $"(strategy={strategy}, attempt={attempt}, encodeEvenIfBlack={encodeEvenIfBlack})");
                    }

                    return;
                }
            }

            if (_screenshotPipeline == null)
            {
                _screenshotPipeline = new ScreenCapturePipeline();
            }

            ScreenCapturePipeline.ReadbackStyle style = ScreenCapturePipeline.ReadbackStyle.Rgb24;
            if (strategy == ScreenshotStrategy.Native)
            {
                style = ScreenCapturePipeline.ReadbackStyle.NativeRgba32;
            }
            else if (strategy == ScreenshotStrategy.Blit)
            {
                style = ScreenCapturePipeline.ReadbackStyle.Rgb24ViaBlit;
            }
            else
            {
                // nothing else to do for this case
            }

            _screenshotPipeline.CaptureAsync(
                Screen.width,
                Screen.height,
                (rgb24, w, h) => OnScreenshotAttemptCaptured(attempt, rgb24, w, h, encodeEvenIfBlack),
                () =>
                {
                    if (!attempt.Abandoned)
                    {
                        attempt.Failed = true;
                        attempt.Done = true;
                    }
                },
                style);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.Screenshot.Part2.65: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Screenshot attempt (" + strategy + ") could not start.", ex);
            attempt.Failed = true;
            attempt.Done = true;
        }
    }

    /// <summary>
    ///     Readback callback for the async strategies (main thread). Judges the frame and, if it is usable, encodes it.
    /// </summary>
    private void OnScreenshotAttemptCaptured(ScreenshotAttempt attempt, byte[] rgb24, int width, int height,
        bool encodeEvenIfBlack)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.OnScreenshotAttemptCaptured", Number2,
                $"ClientCaptureService.OnScreenshotAttemptCaptured(attempt={attempt}, rgb24={rgb24}, width={width}, " +
                $"height={height}, encodeEvenIfBlack={encodeEvenIfBlack})");
        }

        if (attempt.Abandoned)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.OnScreenshotAttemptCaptured:80", Number2,
                    $"ClientCaptureService.OnScreenshotAttemptCaptured: returns (line 80) - inputs " +
                    $"(attempt={attempt}, rgb24={rgb24}, width={width}, height={height}, " +
                    $"encodeEvenIfBlack={encodeEvenIfBlack})");
            }

            return;
        }

        try
        {
            attempt.Width = width;
            attempt.Height = height;
            attempt.Stats = FrameMeasure.MeasureRgb24(rgb24);
            attempt.Black = attempt.Stats.IsBlack;

            if (!attempt.Black || encodeEvenIfBlack)
            {
                attempt.Image = EncodeScreenshotPng(rgb24, width, height);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.Screenshot.Part2.93: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Manual screenshot capture failed.", ex);
            attempt.Failed = true;
        }
        finally
        {
            attempt.Done = true;
        }
    }

    /// <summary>
    ///     Unity's own synchronous screenshot. It blocks the game for a moment (longer at 4K), which is why it only
    ///     runs after the GPU-readback strategies came back black or failed.
    /// </summary>
    private void CaptureScreenshotSynchronously(ScreenshotAttempt attempt, bool encodeEvenIfBlack)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureScreenshotSynchronously", Number2,
                $"ClientCaptureService.CaptureScreenshotSynchronously(attempt={attempt}, " +
                $"encodeEvenIfBlack={encodeEvenIfBlack})");
        }

        Texture2D captured = null;
        Texture2D opaque = null;

        try
        {
            captured = ScreenCapture.CaptureScreenshotAsTexture();
            if (captured == null)
            {
                attempt.Failed = true;
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CaptureScreenshotSynchronously:119", Number2,
                            $"ClientCaptureService.CaptureScreenshotSynchronously: returns (line 119) - inputs " +
                            $"(attempt={attempt}, encodeEvenIfBlack={encodeEvenIfBlack})");
                    }

                    return;
                }
            }

            attempt.Width = captured.width;
            attempt.Height = captured.height;

            Color32[] pixels = captured.GetPixels32();
            attempt.Stats = FrameMeasure.MeasureColors(pixels);
            attempt.Black = attempt.Stats.IsBlack;

            if (attempt.Black && !encodeEvenIfBlack)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CaptureScreenshotSynchronously:130", Number2,
                        $"ClientCaptureService.CaptureScreenshotSynchronously: returns (line 130) - inputs " +
                        $"(attempt={attempt}, encodeEvenIfBlack={encodeEvenIfBlack})");
                }

                return;
            }

            // Rebuilt as RGB24 so the PNG can never carry a (possibly zero) alpha channel, which Discord would show as
            // transparent.
            opaque = new Texture2D(captured.width, captured.height, TextureFormat.RGB24, false);
            opaque.SetPixels32(pixels);
            opaque.Apply(false, false);

            byte[] png = opaque.EncodeToPNG();
            if (png == null || png.Length == 0)
            {
                attempt.Failed = true;
            }
            else
            {
                attempt.Image = png;
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.Screenshot.Part2.146: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Synchronous screenshot capture failed.", ex);
            attempt.Failed = true;
        }
        finally
        {
            if (captured != null)
            {
                Object.Destroy(captured);
            }

            if (opaque != null)
            {
                Object.Destroy(opaque);
            }

            attempt.Done = true;
        }
    }

    /// <summary>
    ///     The last resort: the newest frame of the rolling death-video buffer. It is at most the death-video
    ///     resolution (480x270 to 960x540) and is sent as the JPEG it already is, but it is a real picture, and it
    ///     comes from the capture path that is known to work. Only used when it is recent and not black itself.
    /// </summary>
    private void CaptureScreenshotFromBufferedFrame(ScreenshotAttempt attempt)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureScreenshotFromBufferedFrame", Number2,
                $"ClientCaptureService.CaptureScreenshotFromBufferedFrame(attempt={attempt})");
        }

        Texture2D decoded = null;

        try
        {
            float age;
            FrameEntry newest = GetNewestBufferedFrame(out age);

            if (newest == null || newest.Data == null)
            {
                attempt.Failed = true;
                attempt.Note = "no buffered death-video frame (death-video recording is off or has not captured yet)";
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CaptureScreenshotFromBufferedFrame:180", Number2,
                            $"ClientCaptureService.CaptureScreenshotFromBufferedFrame: returns (line 180) - inputs " +
                            $"(attempt={attempt})");
                    }

                    return;
                }
            }

            if (age > BufferedFrameMaxAgeSeconds)
            {
                attempt.Failed = true;
                attempt.Note = "the newest buffered frame is " + age.ToString("0.0", CultureInfo.InvariantCulture) +
                               " s old";
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CaptureScreenshotFromBufferedFrame:187", Number2,
                            $"ClientCaptureService.CaptureScreenshotFromBufferedFrame: returns (line 187) - inputs " +
                            $"(attempt={attempt})");
                    }

                    return;
                }
            }

            decoded = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!ImageConversionCompat.LoadImage(decoded, newest.Data, false))
            {
                attempt.Failed = true;
                attempt.Note = "the buffered frame could not be decoded";
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ClientCaptureService.CaptureScreenshotFromBufferedFrame:195", Number2,
                            $"ClientCaptureService.CaptureScreenshotFromBufferedFrame: returns (line 195) - inputs " +
                            $"(attempt={attempt})");
                    }

                    return;
                }
            }

            attempt.Width = decoded.width;
            attempt.Height = decoded.height;
            attempt.Stats = FrameMeasure.MeasureColors(decoded.GetPixels32());
            attempt.Black = attempt.Stats.IsBlack;

            if (attempt.Black)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CaptureScreenshotFromBufferedFrame:204", Number2,
                        $"ClientCaptureService.CaptureScreenshotFromBufferedFrame: returns (line 204) - inputs " +
                        $"(attempt={attempt})");
                }

                return;
            }

            attempt.Image = newest.Data;
            attempt.Extension = "jpg";
            attempt.ContentType = "image/jpeg";
            attempt.FilenameSuffix = "-buffered";
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose(
                    $"ClientCaptureService.Screenshot.Part2.214: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Buffered-frame screenshot fallback failed.", ex);
            attempt.Failed = true;
        }
        finally
        {
            if (decoded != null)
            {
                Object.Destroy(decoded);
            }

            attempt.Done = true;
        }
    }

    /// <summary>
    ///     The newest frame of the rolling buffer, or null if it is empty.
    /// </summary>
    /// <param name="ageSeconds">How long ago the frame was captured.</param>
    private FrameEntry GetNewestBufferedFrame(out float ageSeconds)
    {
        ageSeconds = 0f;

        lock (_sync)
        {
            FrameEntry newest = null;

            for (int i = 0; i < _frames.Count; i++)
            {
                if (newest == null || _frames[i].Time > newest.Time)
                {
                    newest = _frames[i];
                }
            }

            if (newest != null)
            {
                ageSeconds = Time.unscaledTime - newest.Time;
            }

            {
                FrameEntry getNewestBufferedFrame = newest;
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.GetNewestBufferedFrame:247", Number2,
                        $"ClientCaptureService.GetNewestBufferedFrame: returns {getNewestBufferedFrame} (line 247)");
                }

                return getNewestBufferedFrame;
            }
        }
    }
}
