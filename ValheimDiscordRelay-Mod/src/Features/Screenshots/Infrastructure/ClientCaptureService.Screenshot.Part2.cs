// ClientCaptureService.Screenshot.Part2.cs - Part 2 of ClientCaptureService (split out so the class stays under the
// size limit)

using System;
using System.Globalization;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using ValheimDiscordRelay.Shared.Video;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>Part 2 of ClientCaptureService (split out so the class stays under the size limit).</summary>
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
        try
        {
            if (strategy == ScreenshotStrategy.Synchronous)
            {
                CaptureScreenshotSynchronously(attempt, encodeEvenIfBlack);
            }
            else if (strategy == ScreenshotStrategy.BufferedFrame)
            {
                StartBufferedAttempt(attempt);
            }
            else
            {
                StartReadbackAttempt(strategy, attempt, encodeEvenIfBlack);
            }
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StartScreenshotAttempt", LogSeconds,
                $"ClientCaptureService.StartScreenshotAttempt(strategy={strategy}, attempt={attempt}, " +
                $"encodeEvenIfBlack={encodeEvenIfBlack}): done={attempt.Done}, failed={attempt.Failed}");
        }
    }

    private void StartBufferedAttempt(ScreenshotAttempt attempt)
    {
        if (_screenshotMode != ScreenshotMode.Normal)
        {
            // The buffered death-video frames still show the HUD and the player.
            attempt.Failed = true;
            attempt.Note = "buffered frames are not used for HUD-free screenshots";
            attempt.Done = true;
        }
        else
        {
            CaptureScreenshotFromBufferedFrame(attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StartBufferedAttempt", LogSeconds,
                $"ClientCaptureService.StartBufferedAttempt: mode={_screenshotMode}, done={attempt.Done}");
        }
    }

    private void StartReadbackAttempt(ScreenshotStrategy strategy, ScreenshotAttempt attempt, bool encodeEvenIfBlack)
    {
        if (_screenshotPipeline == null)
        {
            _screenshotPipeline = new ScreenCapturePipeline();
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
            ReadbackStyleFor(strategy));
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.StartReadbackAttempt", LogSeconds,
                $"ClientCaptureService.StartReadbackAttempt: strategy={strategy}, width={Screen.width}");
        }
    }

    private static ScreenCapturePipeline.ReadbackStyle ReadbackStyleFor(ScreenshotStrategy strategy)
    {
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.ReadbackStyleFor", LogSeconds,
                $"ClientCaptureService.ReadbackStyleFor: returns {style} - inputs (strategy={strategy})");
        }

        return style;
    }

    /// <summary>
    ///     Readback callback for the async strategies. Has the frame judged and, if it is usable, encoded in the
    ///     background. The pixels stay untouched meanwhile: the pipeline is not used again before the attempt is done,
    ///     and an attempt that timed out is thrown away.
    /// </summary>
    private void OnScreenshotAttemptCaptured(ScreenshotAttempt attempt, byte[] rgb24, int width, int height,
        bool encodeEvenIfBlack)
    {
        if (!attempt.Abandoned)
        {
            FrameEncoder.RunInBackground("Screenshot encoding",
                () => JudgeReadbackFrame(attempt, rgb24, width, height, encodeEvenIfBlack));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.OnScreenshotAttemptCaptured", LogSeconds,
                $"ClientCaptureService.OnScreenshotAttemptCaptured: abandoned={attempt.Abandoned}, width={width}, " +
                $"height={height}, encodeEvenIfBlack={encodeEvenIfBlack}");
        }
    }

    private static void JudgeReadbackFrame(ScreenshotAttempt attempt, byte[] rgb24, int width, int height,
        bool encodeEvenIfBlack)
    {
        try
        {
            attempt.Width = width;
            attempt.Height = height;
            attempt.Stats = FrameMeasure.MeasureRgb24(rgb24);
            attempt.Black = attempt.Stats.IsBlack;
            attempt.Usable = !attempt.Black;

            if (attempt.Usable || encodeEvenIfBlack)
            {
                attempt.Image = FrameEncoder.EncodePng(rgb24, width, height);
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

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.JudgeReadbackFrame", LogSeconds,
                $"ClientCaptureService.JudgeReadbackFrame: black={attempt.Black}, failed={attempt.Failed}");
        }
    }

    /// <summary>
    ///     Unity's own synchronous screenshot. It blocks the game for a moment (longer at 4K), which is why it only
    ///     runs after the GPU-readback strategies came back black or failed.
    /// </summary>
    private void CaptureScreenshotSynchronously(ScreenshotAttempt attempt, bool encodeEvenIfBlack)
    {
        Texture2D captured = null;

        try
        {
            captured = ScreenCapture.CaptureScreenshotAsTexture();
            if (captured == null)
            {
                attempt.Failed = true;
            }
            else
            {
                MeasureCaptured(captured, attempt, encodeEvenIfBlack);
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

            attempt.Done = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureScreenshotSynchronously", LogSeconds,
                $"ClientCaptureService.CaptureScreenshotSynchronously: failed={attempt.Failed}, " +
                $"encodeEvenIfBlack={encodeEvenIfBlack}");
        }
    }

    /// <summary>Measures the captured texture; a black one is only encoded when the caller asks for that.</summary>
    private static void MeasureCaptured(Texture2D captured, ScreenshotAttempt attempt, bool encodeEvenIfBlack)
    {
        attempt.Width = captured.width;
        attempt.Height = captured.height;

        Color32[] pixels = captured.GetPixels32();
        attempt.Stats = FrameMeasure.MeasureColors(pixels);
        attempt.Black = attempt.Stats.IsBlack;

        if (!attempt.Black || encodeEvenIfBlack)
        {
            EncodeOpaque(captured, pixels, attempt);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.MeasureCaptured", LogSeconds,
                $"ClientCaptureService.MeasureCaptured: black={attempt.Black}, size={attempt.Width}x{attempt.Height}");
        }
    }

    /// <summary>
    ///     Rebuilt as RGB24 so the PNG can never carry a (possibly zero) alpha channel, which Discord would show as
    ///     transparent.
    /// </summary>
    private static void EncodeOpaque(Texture2D captured, Color32[] pixels, ScreenshotAttempt attempt)
    {
        var opaque = new Texture2D(captured.width, captured.height, TextureFormat.RGB24, false);
        try
        {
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
        finally
        {
            Object.Destroy(opaque);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.EncodeOpaque", LogSeconds,
                $"ClientCaptureService.EncodeOpaque: failed={attempt.Failed}, bytes={attempt.Image?.Length}");
        }
    }

    /// <summary>
    ///     The last resort: the newest frame of the rolling death-video buffer. It is at most the death-video
    ///     resolution (480x270 to 960x540) and is sent as the JPEG it already is, but it is a real picture, and it
    ///     comes from the capture path that is known to work. Only used when it is recent and not black itself.
    /// </summary>
    private void CaptureScreenshotFromBufferedFrame(ScreenshotAttempt attempt)
    {
        try
        {
            string problem;
            FrameEntry newest = UsableBufferedFrame(out problem);

            if (newest == null)
            {
                attempt.Failed = true;
                attempt.Note = problem;
            }
            else
            {
                DecodeBufferedFrame(attempt, newest);
            }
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
            attempt.Done = true;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CaptureScreenshotFromBufferedFrame", LogSeconds,
                $"ClientCaptureService.CaptureScreenshotFromBufferedFrame: failed={attempt.Failed}, " +
                $"note={attempt.Note}");
        }
    }

    /// <summary>The newest buffered frame when it is usable; otherwise null, with the reason in problem.</summary>
    private FrameEntry UsableBufferedFrame(out string problem)
    {
        float age;
        FrameEntry newest = GetNewestBufferedFrame(out age);
        FrameEntry usable = null;
        problem = null;

        if (newest == null || newest.Data == null)
        {
            problem = "no buffered death-video frame (death-video recording is off or has not captured yet)";
        }
        else if (age > BufferedFrameMaxAgeSeconds)
        {
            problem = "the newest buffered frame is " + age.ToString("0.0", CultureInfo.InvariantCulture) + " s old";
        }
        else
        {
            usable = newest;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.UsableBufferedFrame", LogSeconds,
                $"ClientCaptureService.UsableBufferedFrame: returns {usable} - problem={problem}");
        }

        return usable;
    }

    /// <summary>Decodes the buffered JPEG and uses it as the screenshot unless it is black itself.</summary>
    private static void DecodeBufferedFrame(ScreenshotAttempt attempt, FrameEntry newest)
    {
        var decoded = new Texture2D(2, 2, TextureFormat.RGB24, false);
        try
        {
            if (!ImageConversionCompat.LoadImage(decoded, newest.Data, false))
            {
                attempt.Failed = true;
                attempt.Note = "the buffered frame could not be decoded";
            }
            else
            {
                attempt.Width = decoded.width;
                attempt.Height = decoded.height;
                attempt.Stats = FrameMeasure.MeasureColors(decoded.GetPixels32());
                attempt.Black = attempt.Stats.IsBlack;
                KeepBufferedJpeg(attempt, newest);
            }
        }
        finally
        {
            Object.Destroy(decoded);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DecodeBufferedFrame", LogSeconds,
                $"ClientCaptureService.DecodeBufferedFrame: failed={attempt.Failed}, black={attempt.Black}");
        }
    }

    private static void KeepBufferedJpeg(ScreenshotAttempt attempt, FrameEntry newest)
    {
        if (!attempt.Black)
        {
            attempt.Image = newest.Data;
            attempt.Extension = "jpg";
            attempt.ContentType = "image/jpeg";
            attempt.FilenameSuffix = "-buffered";
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.KeepBufferedJpeg", LogSeconds,
                $"ClientCaptureService.KeepBufferedJpeg: black={attempt.Black}, extension={attempt.Extension}");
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
                    ModLog.Every("ClientCaptureService.GetNewestBufferedFrame:247", LogSeconds,
                        $"ClientCaptureService.GetNewestBufferedFrame: returns {getNewestBufferedFrame}");
                }

                return getNewestBufferedFrame;
            }
        }
    }
}
