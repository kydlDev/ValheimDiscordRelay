// FrameMeasure.cs - Measures a tightly-packed RGB24 buffer by sampling roughly one byte in 97 (cheap even ...

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using UnityEngine;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Video;

[SuppressMessage("Major Code Smell", "S3898:Value types should implement \"IEquatable<T>\"",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
internal static class FrameMeasure
{
    private const double Number22 = 2d;

    private const int BlackMaxChannel = 8;
    private const double BlackMeanChannel = 1.5;

    /// <summary>
    ///     Measures a tightly-packed RGB24 buffer by sampling roughly one byte in 97 (cheap even for a 4K frame; 97 is
    ///     coprime with 3, so the samples rotate through the R, G and B channels).
    /// </summary>
    /// <param name="rgb24">The RGB24 pixel bytes.</param>
    /// <returns>The sampled brightness summary.</returns>
    internal static FrameStats MeasureRgb24(byte[] rgb24)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("FrameStats.MeasureRgb24", Number22, $"FrameStats.MeasureRgb24(rgb24={rgb24})");
        }

        const int stride = 97;
        int max = 0;
        long sum = 0;
        int count = 0;

        for (int i = 0; i < rgb24.Length; i += stride)
        {
            int value = rgb24[i];
            if (value > max)
            {
                max = value;
            }

            sum += value;
            count++;
        }

        {
            var measureRgb24 = new FrameStats { Max = max, Mean = count > 0 ? (double)sum / count : 0d };
            if (RuleLog.IsOn())
            {
                RuleLog.Every("FrameStats.MeasureRgb24:63", Number22,
                    $"FrameStats.MeasureRgb24: returns {measureRgb24} (line 63)");
            }

            return measureRgb24;
        }
    }

    /// <summary>
    ///     Measures a Color32 pixel array (alpha ignored) by sampling roughly one pixel in 31.
    /// </summary>
    /// <param name="pixels">The pixels to sample.</param>
    /// <returns>The sampled brightness summary.</returns>
    internal static FrameStats MeasureColors(Color32[] pixels)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("FrameStats.MeasureColors", Number22, $"FrameStats.MeasureColors(pixels={pixels})");
        }

        const int stride = 31;
        int max = 0;
        long sum = 0;
        int count = 0;

        for (int i = 0; i < pixels.Length; i += stride)
        {
            Color32 c = pixels[i];
            int brightest = c.r > c.g ? c.r : c.g;
            if (c.b > brightest)
            {
                brightest = c.b;
            }

            if (brightest > max)
            {
                max = brightest;
            }

            sum += c.r + c.g + c.b;
            count++;
        }

        {
            var measureColors = new FrameStats { Max = max, Mean = count > 0 ? sum / (3d * count) : 0d };
            if (RuleLog.IsOn())
            {
                RuleLog.Every("FrameStats.MeasureColors:93", Number22,
                    $"FrameStats.MeasureColors: returns {measureColors} (line 93)");
            }

            return measureColors;
        }
    }

    /// <summary>
    ///     Brightness summary of a sampled frame, used to recognise a capture that came back black.
    /// </summary>
    internal struct FrameStats
    {
        private const double Number2 = 2d;

        /// <summary>Highest colour-channel value (0-255) among the sampled pixels.</summary>
        internal int Max;

        /// <summary>Mean colour-channel value (0-255) over the sampled pixels.</summary>
        internal double Mean;

        /// <summary>
        ///     True when the frame is effectively black: nothing brighter than a barely-visible grey, or an average so
        ///     low that at most a sliver of the screen has any content. A real Valheim frame always carries HUD
        ///     elements and scenery well above both limits, even at night or in a cave.
        /// </summary>
        internal bool IsBlack => Max <= BlackMaxChannel || Mean < BlackMeanChannel;

        public override string ToString()
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Every("FrameStats.ToString", Number2, $"FrameStats.ToString: max={Max}, mean={Mean}");
            }

            {
                string toString = "max=" + Max + ", mean=" + Mean.ToString("0.00", CultureInfo.InvariantCulture);
                if (RuleLog.IsOn())
                {
                    RuleLog.Every("FrameStats.ToString:32", Number2,
                        $"FrameStats.ToString: returns {toString} (line 32)");
                }

                return toString;
            }
        }
    }
}
