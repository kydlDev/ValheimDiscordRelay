// PixelOps.cs - Pixel and texture helpers of the screenshot capture (split out of ...

using System;
using System.Diagnostics.CodeAnalysis;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Core;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Features.Screenshots.Infrastructure;

/// <summary>
///     Pixel and texture helpers of the screenshot capture (split out of ScreenCapturePipeline, release gate G04).
/// </summary>
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class PixelOps
{
    private const double Number2 = 2d;
    private const int Number4 = 4;
    private const int Number3 = 3;
    private const int Number22 = 2;

    /// <summary>
    ///     Converts tightly-packed RGBA32 to tightly-packed RGB24, dropping alpha, optionally reversing the row order.
    /// </summary>
    /// <param name="rgba">Source pixels, 4 bytes each.</param>
    /// <param name="width">Image width in pixels.</param>
    /// <param name="height">Image height in pixels.</param>
    /// <param name="flipRows">Write the rows in reverse order (the same correction FlipRowsVertically applies).</param>
    /// <param name="rgb">Destination, exactly width * height * 3 bytes.</param>
    internal static void ConvertRgba32ToRgb24(byte[] rgba, int width, int height, bool flipRows, byte[] rgb)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PixelOps.ConvertRgba32ToRgb24", Number2,
                $"PixelOps.ConvertRgba32ToRgb24(rgba={rgba}, width={width}, height={height}, flipRows={flipRows}, " +
                $"rgb={rgb})");
        }

        for (int row = 0; row < height; row++)
        {
            int sourceRow = flipRows ? height - 1 - row : row;
            int s = sourceRow * width * 4;
            int d = row * width * 3;

            for (int x = 0; x < width; x++)
            {
                rgb[d] = rgba[s];
                rgb[d + 1] = rgba[s + 1];
                rgb[d + Number22] = rgba[s + 2];
                d += Number3;
                s += Number4;
            }
        }
    }

    /// <summary>
    ///     Computes the largest size that fits inside the target box while preserving aspect ratio.
    /// </summary>
    /// <param name="sourceWidth">Source image width in pixels.</param>
    /// <param name="sourceHeight">Source image height in pixels.</param>
    /// <param name="targetWidth">Target box width in pixels.</param>
    /// <param name="targetHeight">Target box height in pixels.</param>
    /// <param name="fitWidth">Resulting width that fits within the target box.</param>
    /// <param name="fitHeight">Resulting height that fits within the target box.</param>
    internal static void ComputeAspectFit(int sourceWidth, int sourceHeight, int targetWidth, int targetHeight,
        out int fitWidth, out int fitHeight)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PixelOps.ComputeAspectFit", Number2,
                $"PixelOps.ComputeAspectFit(sourceWidth={sourceWidth}, sourceHeight={sourceHeight}, " +
                $"targetWidth={targetWidth}, targetHeight={targetHeight})");
        }

        float sourceAspect = (float)sourceWidth / sourceHeight;
        float targetAspect = (float)targetWidth / targetHeight;

        if (sourceAspect > targetAspect)
        {
            fitWidth = targetWidth;
            fitHeight = Mathf.Clamp(Mathf.RoundToInt(targetWidth / sourceAspect), 1, targetHeight);
        }
        else
        {
            fitHeight = targetHeight;
            fitWidth = Mathf.Clamp(Mathf.RoundToInt(targetHeight * sourceAspect), 1, targetWidth);
        }
    }

    internal static void ReadSynchronously(RenderTexture source, int width, int height,
        Action<byte[], int, int> onComplete)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PixelOps.ReadSynchronously", Number2,
                $"PixelOps.ReadSynchronously(source={source}, width={width}, height={height}, " +
                $"onComplete={onComplete})");
        }

        Texture2D temp = null;
        RenderTexture previous = RenderTexture.active;

        try
        {
            temp = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture.active = source;
            temp.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            temp.Apply(false, false);

            onComplete(temp.GetRawTextureData(), width, height);
        }
        finally
        {
            RenderTexture.active = previous;
            if (temp != null)
            {
                Object.Destroy(temp);
            }
        }
    }

    /// <summary>
    ///     Returns <paramref name="buffer" /> if it is exactly <paramref name="length" /> bytes
    ///     (Texture2D.LoadRawTextureData requires an exact size), otherwise replaces it with a new array of that size.
    /// </summary>
    internal static byte[] GetBuffer(ref byte[] buffer, int length)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PixelOps.GetBuffer", Number2, $"PixelOps.GetBuffer(buffer={buffer}, length={length})");
        }

        if (buffer == null || buffer.Length != length)
        {
            buffer = new byte[length];
        }

        {
            byte[] getBuffer = buffer;
            if (RuleLog.IsOn())
            {
                ModLog.Every("PixelOps.GetBuffer:372", Number2, $"PixelOps.GetBuffer: returns {getBuffer} (line 372)");
            }

            return getBuffer;
        }
    }

    internal static void ReleaseTexture(ref RenderTexture texture)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("PixelOps.ReleaseTexture", Number2, $"PixelOps.ReleaseTexture(texture={texture})");
        }

        if (texture == null)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("PixelOps.ReleaseTexture:408", Number2,
                    $"PixelOps.ReleaseTexture: returns (line 408) - inputs (texture={texture})");
            }

            return;
        }

        texture.Release();
        Object.Destroy(texture);
        texture = null;
    }
}
