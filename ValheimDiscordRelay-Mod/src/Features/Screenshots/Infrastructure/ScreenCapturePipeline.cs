// ScreenCapturePipeline.cs - Captures the composited backbuffer, downscaling on the GPU via AsyncGPUReadback when ...

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.Screenshots.Infrastructure;

/// <summary>
///     Captures the composited backbuffer, downscaling on the GPU via AsyncGPUReadback when needed.
/// </summary>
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
internal sealed partial class ScreenCapturePipeline : IDisposable
{
    private const int Number4 = 4;

    private static bool _environmentLogged;

    private readonly bool _asyncSupported;
    private int _fitHeight;
    private RenderTexture _fitTexture;
    private int _fitWidth;
    private byte[] _flipBuffer;
    private RenderTexture _fullResTexture;
    private byte[] _letterboxBuffer;

    // Scratch buffers reused for every captured frame. A frame is 1-3 MB (more for a full-resolution screenshot), and
    // allocating two or three of them 20-30 times a second left Unity's GC with a constant stream of large garbage to
    // collect, which shows up as frame hitches. Every consumer of onComplete copies the bytes out synchronously (into a
    // Texture2D) and never keeps the array, and all callbacks run on the main thread, so reuse is safe. A buffer is
    // only reallocated when the required size changes (for example around a manual screenshot).
    private byte[] _readbackBuffer;
    private byte[] _rgbaBuffer;

    internal ScreenCapturePipeline()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.ScreenCapturePipeline", Number2,
                $"ScreenCapturePipeline.ScreenCapturePipeline: _asyncSupported={_asyncSupported}");
        }

        _asyncSupported = SystemInfo.supportsAsyncGPUReadback;
        LogEnvironmentOnce();
    }

    /// <summary>
    ///     True while the capture render texture exists (so the next capture is not the first use of a fresh texture).
    /// </summary>
    internal bool HasLiveTextures => _fullResTexture != null && _fullResTexture.IsCreated();

    public void Dispose()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.Dispose", Number2,
                $"ScreenCapturePipeline.Dispose: full-res texture present={_fullResTexture != null}, fit texture " +
                $"present={_fitTexture != null}");
        }

        ReleaseResources();
    }

    /// <summary>
    ///     Logs the graphics environment once per game session (both pipeline instances share it), so a bug report that
    ///     only contains the relay log still says which graphics API / GPU the capture ran on.
    /// </summary>
    private static void LogEnvironmentOnce()
    {
        if (_environmentLogged)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.LogEnvironmentOnce:66", Number2,
                    $"ScreenCapturePipeline.LogEnvironmentOnce: returns (line 66) - when _environmentLogged: " +
                    $"_environmentLogged={_environmentLogged}");
            }

            return;
        }

        _environmentLogged = true;

        if (!SystemInfo.supportsAsyncGPUReadback)
        {
            RelayDiagnostics.Warning(
                "AsyncGPUReadback is not supported on this system; falling back to synchronous capture readback.");
        }

        RelayDiagnostics.Info(
            "Capture environment: api=" + SystemInfo.graphicsDeviceType +
            ", gpu=" + SystemInfo.graphicsDeviceName +
            ", driver=" + SystemInfo.graphicsDeviceVersion +
            ", asyncReadback=" + SystemInfo.supportsAsyncGPUReadback +
            ", colorSpace=" + QualitySettings.activeColorSpace +
            ", screen=" + Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode +
            ", unity=" + Application.unityVersion + ".");
    }

    /// <summary>
    ///     Captures and (if needed) downscales the current frame; must be called right after WaitForEndOfFrame.
    /// </summary>
    /// <param name="targetWidth">Desired output width in pixels.</param>
    /// <param name="targetHeight">Desired output height in pixels.</param>
    /// <param name="onComplete">Called on the main thread with the resulting RGB24 bytes.</param>
    /// <param name="onFailure">Called instead if capture could not be started or the GPU reported an error.</param>
    /// <param name="style">
    ///     How the frame is read back. <see cref="ReadbackStyle.Rgb24ViaBlit" /> copies the capture through an
    ///     intermediate
    ///     render texture even when the target is not smaller than the screen (the path every downscaled frame takes);
    ///     <see cref="ReadbackStyle.NativeRgba32" /> reads the texture back unconverted and strips the alpha on the
    ///     CPU.
    /// </param>
    internal void CaptureAsync(int targetWidth, int targetHeight, Action<byte[], int, int> onComplete, Action onFailure,
        ReadbackStyle style = ReadbackStyle.Rgb24)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.CaptureAsync", Number2,
                $"ScreenCapturePipeline.CaptureAsync(targetWidth={targetWidth}, targetHeight={targetHeight}, " +
                $"onComplete={onComplete}, onFailure={onFailure}, style={style})");
        }

        // CaptureScreenshotIntoRenderTexture copies the ACTIVE render target when one is set, and Graphics.Blit leaves
        // its destination active. So: capture from the real screen (active = null), and give the previous target back
        // afterwards. Without the restore our 960x402 fit texture stayed active and another mod's capture in the same
        // frame got it (KydlTools GameProbe, 2026-11-13: a third of its shots).
        RenderTexture previousActive = RenderTexture.active;
        try
        {
            bool forceBlit = style == ReadbackStyle.Rgb24ViaBlit;
            bool nativeRgba = style == ReadbackStyle.NativeRgba32;

            EnsureFullResTexture();
            RenderTexture.active = null;
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_fullResTexture);

            int fullWidth = _fullResTexture.width;
            int fullHeight = _fullResTexture.height;

            bool downscale = targetWidth > 0 && targetHeight > 0 &&
                             (targetWidth < fullWidth || targetHeight < fullHeight);

            if (!downscale)
            {
                if (!forceBlit)
                {
                    RequestReadback(_fullResTexture, fullWidth, fullHeight, onComplete, onFailure, nativeRgba);
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ScreenCapturePipeline.CaptureAsync:123", Number2,
                                $"ScreenCapturePipeline.CaptureAsync: returns (line 123) - inputs " +
                                $"(targetWidth={targetWidth}, targetHeight={targetHeight}, " +
                                $"onComplete={onComplete}, onFailure={onFailure}, style={style})");
                        }

                        return;
                    }
                }

                EnsureFitTexture(fullWidth, fullHeight);
                Graphics.Blit(_fullResTexture, _fitTexture);
                RequestReadback(_fitTexture, fullWidth, fullHeight, onComplete, onFailure, nativeRgba);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ScreenCapturePipeline.CaptureAsync:129", Number2,
                            $"ScreenCapturePipeline.CaptureAsync: returns (line 129) - inputs " +
                            $"(targetWidth={targetWidth}, targetHeight={targetHeight}, onComplete={onComplete}, " +
                            $"onFailure={onFailure}, style={style})");
                    }

                    return;
                }
            }

            int fitWidth, fitHeight;
            PixelOps.ComputeAspectFit(fullWidth, fullHeight, targetWidth, targetHeight, out fitWidth, out fitHeight);

            EnsureFitTexture(fitWidth, fitHeight);
            Graphics.Blit(_fullResTexture, _fitTexture);

            if (fitWidth == targetWidth && fitHeight == targetHeight)
            {
                RequestReadback(_fitTexture, fitWidth, fitHeight, onComplete, onFailure, nativeRgba);
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ScreenCapturePipeline.CaptureAsync:141", Number2,
                            $"ScreenCapturePipeline.CaptureAsync: returns (line 141) - inputs " +
                            $"(targetWidth={targetWidth}, targetHeight={targetHeight}, onComplete={onComplete}, " +
                            $"onFailure={onFailure}, style={style})");
                    }

                    return;
                }
            }

            int offsetX = (targetWidth - fitWidth) / 2;
            int offsetY = (targetHeight - fitHeight) / 2;

            RequestReadback(_fitTexture, fitWidth, fitHeight,
                (fitBytes, w, h) =>
                {
                    onComplete(Letterbox(fitBytes, w, h, targetWidth, targetHeight, offsetX, offsetY), targetWidth,
                        targetHeight);
                }, onFailure, nativeRgba);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ScreenCapturePipeline.151: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Screen capture failed.", ex);
            onFailure?.Invoke();
        }
        finally
        {
            RenderTexture.active = previousActive;
        }
    }

    /// <summary>
    ///     Reads back a render texture, correcting AsyncGPUReadback's top-down layout on APIs where it applies.
    /// </summary>
    /// <param name="source">The render texture to read back.</param>
    /// <param name="width">Width of the source texture in pixels.</param>
    /// <param name="height">Height of the source texture in pixels.</param>
    /// <param name="onComplete">Called on the main thread with the resulting RGB24 bytes.</param>
    /// <param name="onFailure">Called instead if the GPU reported an error.</param>
    /// <param name="nativeRgba">
    ///     Read the texture back as RGBA32 (no GPU-side conversion) and convert to RGB24 on the CPU, flipping rows in
    ///     the same pass.
    /// </param>
    private void RequestReadback(RenderTexture source, int width, int height, Action<byte[], int, int> onComplete,
        Action onFailure, bool nativeRgba = false)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.RequestReadback", Number2,
                $"ScreenCapturePipeline.RequestReadback(source={source}, width={width}, height={height}, " +
                $"onComplete={onComplete}, onFailure={onFailure}, nativeRgba={nativeRgba})");
        }

        if (_asyncSupported)
        {
            TextureFormat readbackFormat = nativeRgba ? TextureFormat.RGBA32 : TextureFormat.RGB24;

            AsyncGPUReadback.Request(source, 0, readbackFormat, request =>
            {
                if (request.hasError)
                {
                    RelayDiagnostics.Error("AsyncGPUReadback reported an error during screen capture.");
                    onFailure?.Invoke();
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ScreenCapturePipeline.RequestReadback:187", Number2,
                                $"ScreenCapturePipeline.RequestReadback: returns (line 187) - inputs " +
                                $"(source={source}, width={width}, height={height}, onComplete={onComplete}, " +
                                $"onFailure={onFailure}, nativeRgba={nativeRgba})");
                        }

                        return;
                    }
                }

                NativeArray<byte> data = request.GetData<byte>();

                if (nativeRgba)
                {
                    if (data.Length != width * height * Number4)
                    {
                        RelayDiagnostics.Error("Native RGBA32 readback returned " + data.Length + " bytes, expected " +
                                               width * height * Number4 + ".");
                        onFailure?.Invoke();
                        {
                            if (RuleLog.IsOn())
                            {
                                ModLog.Every("ScreenCapturePipeline.RequestReadback:198", Number2,
                                    $"ScreenCapturePipeline.RequestReadback: returns (line 198) - inputs " +
                                    $"(source={source}, width={width}, height={height}, onComplete={onComplete}, " +
                                    $"onFailure={onFailure}, nativeRgba={nativeRgba})");
                            }

                            return;
                        }
                    }

                    byte[] rgba = PixelOps.GetBuffer(ref _rgbaBuffer, data.Length);
                    data.CopyTo(rgba);

                    byte[] rgb = PixelOps.GetBuffer(ref _readbackBuffer, width * height * 3);
                    PixelOps.ConvertRgba32ToRgb24(rgba, width, height, SystemInfo.graphicsUVStartsAtTop, rgb);
                    onComplete(rgb, width, height);
                    {
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ScreenCapturePipeline.RequestReadback:207", Number2,
                                $"ScreenCapturePipeline.RequestReadback: returns (line 207) - inputs " +
                                $"(source={source}, width={width}, height={height}, onComplete={onComplete}, " +
                                $"onFailure={onFailure}, nativeRgba={nativeRgba})");
                        }

                        return;
                    }
                }

                byte[] managed = PixelOps.GetBuffer(ref _readbackBuffer, data.Length);
                data.CopyTo(managed);

                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    managed = FlipRowsVertically(managed, width, height);
                }

                onComplete(managed, width, height);
            });
        }
        else
        {
            PixelOps.ReadSynchronously(source, width, height, onComplete);
        }
    }

    /// <summary>
    ///     Reverses the row order of a tightly-packed RGB24 buffer.
    /// </summary>
    /// <param name="data">The source RGB24 pixel bytes.</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <returns>A reused byte array (valid until the next capture) with rows in reversed order.</returns>
    private byte[] FlipRowsVertically(byte[] data, int width, int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.FlipRowsVertically", Number2,
                $"ScreenCapturePipeline.FlipRowsVertically(data={data}, width={width}, height={height})");
        }

        int rowBytes = width * 3;
        byte[] flipped = PixelOps.GetBuffer(ref _flipBuffer, data.Length);

        for (int row = 0; row < height; row++)
        {
            Buffer.BlockCopy(
                data, row * rowBytes,
                flipped, (height - 1 - row) * rowBytes,
                rowBytes);
        }

        {
            byte[] flipRowsVertically = flipped;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.FlipRowsVertically:274", Number2,
                    $"ScreenCapturePipeline.FlipRowsVertically: returns {flipRowsVertically} (line 274)");
            }

            return flipRowsVertically;
        }
    }

    /// <summary>
    ///     Centers a fitWidth x fitHeight RGB24 image inside a black targetWidth x targetHeight canvas.
    /// </summary>
    /// <param name="fitBytes">The source RGB24 pixel bytes to center.</param>
    /// <param name="fitWidth">Source image width in pixels.</param>
    /// <param name="fitHeight">Source image height in pixels.</param>
    /// <param name="targetWidth">Output canvas width in pixels.</param>
    /// <param name="targetHeight">Output canvas height in pixels.</param>
    /// <param name="offsetX">Horizontal offset at which to place the source image.</param>
    /// <param name="offsetY">Vertical offset at which to place the source image.</param>
    /// <returns>The letterboxed RGB24 image.</returns>
    private byte[] Letterbox(byte[] fitBytes, int fitWidth, int fitHeight, int targetWidth, int targetHeight,
        int offsetX, int offsetY)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.Letterbox", Number2,
                $"ScreenCapturePipeline.Letterbox(fitBytes={fitBytes}, fitWidth={fitWidth}, fitHeight={fitHeight}, " +
                $"targetWidth={targetWidth}, targetHeight={targetHeight}, offsetX={offsetX}, offsetY={offsetY})");
        }

        byte[] result = PixelOps.GetBuffer(ref _letterboxBuffer, targetWidth * targetHeight * 3);

        // A reused buffer still holds the previous frame; the borders have to be black again.
        Array.Clear(result, 0, result.Length);

        int fitRowBytes = fitWidth * 3;
        int targetRowBytes = targetWidth * 3;
        int columnOffsetBytes = offsetX * 3;

        for (int row = 0; row < fitHeight; row++)
        {
            Buffer.BlockCopy(
                fitBytes, row * fitRowBytes,
                result, (row + offsetY) * targetRowBytes + columnOffsetBytes,
                fitRowBytes);
        }

        {
            byte[] letterbox = result;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.Letterbox:308", Number2,
                    $"ScreenCapturePipeline.Letterbox: returns {letterbox} (line 308)");
            }

            return letterbox;
        }
    }

    /// <summary>
    ///     How a captured frame is read back from the GPU.
    /// </summary>
    internal enum ReadbackStyle
    {
        /// <summary>
        ///     GPU converts to RGB24 while reading back (the original path; what the rolling death-video frames use).
        /// </summary>
        Rgb24 = 0,

        /// <summary>
        ///     Same, but the capture is first copied through an intermediate render texture of the same size.
        /// </summary>
        Rgb24ViaBlit = 1,

        /// <summary>
        ///     Read the texture back in its own RGBA32 layout (no GPU-side format conversion) and drop the alpha
        ///     channel on the CPU. Rules out the GPU's RGB24 conversion as the cause of a black frame.
        /// </summary>
        NativeRgba32 = 2
    }
}
