// StagedFrame.cs - One frame of a clip after it was written to disk for the encoder: the file and how ...

using System;
using System.Diagnostics.CodeAnalysis;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Features.Clips.Domain;

/// <summary>
///     One frame of a clip after it was written to disk for the encoder: the file and how long it is shown.
/// </summary>
[SuppressMessage("Major Code Smell", "S3898:Value types should implement \"IEquatable<T>\"",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal readonly struct StagedFrame
{
    internal StagedFrame(string filePath, int durationMs)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("StagedFrame.StagedFrame", 2d,
                $"StagedFrame.StagedFrame(filePath={filePath}, durationMs={durationMs})");
        }

        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A staged frame needs a file path.", nameof(filePath));
        }

        FilePath = filePath;
        DurationMs = FrameTiming.ClampDurationMs(durationMs);
    }

    /// <summary>The frame's image file.</summary>
    internal string FilePath { get; }

    /// <summary>How long the frame is shown in the finished animation, in milliseconds.</summary>
    internal int DurationMs { get; }

    /// <summary>
    ///     The same frame shown for longer, used when the frame after it could not be written to disk: its time is
    ///     given to this frame so the clip keeps its real length.
    /// </summary>
    /// <param name="extraMs">The time to add, in milliseconds.</param>
    /// <returns>The frame with the longer duration (still within the allowed range).</returns>
    internal StagedFrame WithAddedDuration(int extraMs)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Every("StagedFrame.WithAddedDuration", 2d, $"StagedFrame.WithAddedDuration(extraMs={extraMs})");
        }

        {
            var withAddedDuration = new StagedFrame(FilePath, DurationMs + Math.Max(0, extraMs));
            if (RuleLog.IsOn())
            {
                RuleLog.Every("StagedFrame.WithAddedDuration:36", 2d,
                    $"StagedFrame.WithAddedDuration: returns {withAddedDuration} (line 36)");
            }

            return withAddedDuration;
        }
    }

    /// <summary>Orders frames by file name; staged files are numbered, so this is capture order.</summary>
    internal static int CompareByFilePath(StagedFrame left, StagedFrame right)
    {
        if (RuleLog.IsOn())
        {
            RuleLog.Verbose($"StagedFrame.CompareByFilePath(left={left}, right={right})");
        }

        {
            int compareByFilePath = string.Compare(left.FilePath, right.FilePath, StringComparison.OrdinalIgnoreCase);
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"StagedFrame.CompareByFilePath: returns {compareByFilePath} (line 43)");
            }

            return compareByFilePath;
        }
    }
}
