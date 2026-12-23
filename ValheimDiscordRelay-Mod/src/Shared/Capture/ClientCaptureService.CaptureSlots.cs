// ClientCaptureService.CaptureSlots.cs - Hands out the "this capture is finished" callback for the frame capture
// schedulers

using System;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Hands out the "this capture is finished" callback for the frame capture schedulers.
/// </summary>
internal sealed partial class ClientCaptureService
{
    /// <summary>
    ///     Creates the callback that frees a capture slot. A capture can report back more than once (a frame that was
    ///     delivered and then failed while being stored, for example); only the first call frees the slot, so one
    ///     capture can never free the slot of another.
    /// </summary>
    /// <param name="scheduler">The scheduler the capture was started on.</param>
    /// <returns>A callback that frees the slot once.</returns>
    private static Action CreateSlotRelease(CaptureScheduler scheduler)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.CreateSlotRelease", LogSeconds,
                $"ClientCaptureService.CreateSlotRelease(scheduler={scheduler})");
        }

        bool released = false;

        return () =>
        {
            if (released)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ClientCaptureService.CreateSlotRelease:27", LogSeconds,
                        $"ClientCaptureService.CreateSlotRelease: returns (line 27) - inputs (scheduler={scheduler})");
                }

                return;
            }

            released = true;
            scheduler.End();
        };
    }
}
