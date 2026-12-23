// ScreenCapturePipeline.Part2.cs - more members of ScreenCapturePipeline (class split: no class over 500 lines)

using System;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.Screenshots.Infrastructure;

internal sealed partial class ScreenCapturePipeline : IDisposable
{
    private const double LogSeconds = 2d;

    private void EnsureFullResTexture()
    {
        int width = Mathf.Max(1, Screen.width);
        int height = Mathf.Max(1, Screen.height);

        if (_fullResTexture != null && _fullResTexture.width == width && _fullResTexture.height == height)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.EnsureFullResTexture:382", LogSeconds,
                    $"ScreenCapturePipeline.EnsureFullResTexture: returns (line 382) - when _fullResTexture != null " +
                    $"&& _fullResTexture.width == width && _fullResTexture.hei: _fullResTexture={_fullResTexture}, " +
                    $"width={width}, height={height}");
            }

            return;
        }

        PixelOps.ReleaseTexture(ref _fullResTexture);

        _fullResTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        _fullResTexture.Create();
    }

    private void EnsureFitTexture(int width, int height)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.EnsureFitTexture", LogSeconds,
                $"ScreenCapturePipeline.EnsureFitTexture(width={width}, height={height})");
        }

        if (_fitTexture != null && _fitWidth == width && _fitHeight == height)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.EnsureFitTexture:394", LogSeconds,
                    $"ScreenCapturePipeline.EnsureFitTexture: returns (line 394) - inputs (width={width}, " +
                    $"height={height})");
            }

            return;
        }

        PixelOps.ReleaseTexture(ref _fitTexture);

        _fitTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        _fitTexture.Create();
        _fitWidth = width;
        _fitHeight = height;
    }

    /// <summary>
    ///     Creates the capture texture if needed and captures into it once, with no readback. Must be called right
    ///     after WaitForEndOfFrame. A freshly created render texture may not hold a usable first capture, so the real
    ///     attempt is made a frame later, against a texture that has already been through one capture.
    /// </summary>
    internal void WarmUp()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.WarmUp", LogSeconds,
                $"ScreenCapturePipeline.WarmUp: _fullResTexture={_fullResTexture}");
        }

        RenderTexture previousActive = RenderTexture.active;
        try
        {
            EnsureFullResTexture();
            RenderTexture.active = null; // capture the real screen, not a target someone left active (see CaptureAsync)
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_fullResTexture);
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ScreenCapturePipeline.435: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("Screenshot warm-up capture failed: " + ex.Message);
        }
        finally
        {
            RenderTexture.active = previousActive;
        }
    }

    /// <summary>
    ///     One-line description of the capture render textures (size, format, colour space), for the diagnostics log.
    /// </summary>
    internal string DescribeTextures()
    {
        if (_fullResTexture == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.DescribeTextures:453", LogSeconds,
                    $"ScreenCapturePipeline.DescribeTextures: returns \"captureTexture=none\" (line 453) - when " +
                    $"_fullResTexture == null: _fullResTexture={_fullResTexture}");
            }

            return "captureTexture=none";
        }

        string text = "captureTexture=" + _fullResTexture.width + "x" + _fullResTexture.height +
                      " format=" + _fullResTexture.format +
                      " graphicsFormat=" + _fullResTexture.graphicsFormat +
                      " sRGB=" + _fullResTexture.sRGB +
                      " msaa=" + _fullResTexture.antiAliasing;

        if (_fitTexture != null)
        {
            text += ", fitTexture=" + _fitWidth + "x" + _fitHeight +
                    " format=" + _fitTexture.format +
                    " sRGB=" + _fitTexture.sRGB;
        }

        {
            string describeTextures = text;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ScreenCapturePipeline.DescribeTextures:468", LogSeconds,
                    $"ScreenCapturePipeline.DescribeTextures: returns {describeTextures} (line 468)");
            }

            return describeTextures;
        }
    }

    /// <summary>
    ///     Drops the CPU scratch buffers (a 4K frame is tens of MB each) but keeps the GPU textures alive. Only call
    ///     this when no readback is in flight.
    /// </summary>
    internal void ReleaseScratchBuffers()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.ReleaseScratchBuffers", LogSeconds,
                $"ScreenCapturePipeline.ReleaseScratchBuffers: _readbackBuffer={_readbackBuffer}, " +
                $"_flipBuffer={_flipBuffer}");
        }

        _readbackBuffer = null;
        _flipBuffer = null;
        _letterboxBuffer = null;
        _rgbaBuffer = null;
    }

    /// <summary>
    ///     Frees the GPU textures and CPU scratch buffers. The pipeline stays usable: everything is recreated on the
    ///     next capture. Only call this when no readback is in flight.
    /// </summary>
    internal void ReleaseResources()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ScreenCapturePipeline.ReleaseResources", LogSeconds,
                $"ScreenCapturePipeline.ReleaseResources: _fullResTexture={_fullResTexture}, " +
                $"_fitTexture={_fitTexture}");
        }

        PixelOps.ReleaseTexture(ref _fullResTexture);
        PixelOps.ReleaseTexture(ref _fitTexture);
        _fitWidth = 0;
        _fitHeight = 0;
        ReleaseScratchBuffers();
    }
}
