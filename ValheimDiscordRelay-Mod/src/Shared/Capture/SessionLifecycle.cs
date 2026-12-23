// SessionLifecycle.cs - Synchronously latches session teardown so death detection cannot race Player destruction

using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Synchronously latches session teardown so death detection cannot race Player destruction.
/// </summary>
internal static class SessionLifecycle
{
    private const double LogSeconds = 2d;

    private static int _tearingDown;

    internal static bool IsTearingDown => Volatile.Read(ref _tearingDown) != 0;

    internal static void MarkTearingDown(string reason)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("SessionLifecycle.MarkTearingDown", LogSeconds,
                $"SessionLifecycle.MarkTearingDown(reason={reason})");
        }

        if (Interlocked.Exchange(ref _tearingDown, 1) == 0)
        {
            RelayDiagnostics.Debug(
                "[DeathVideo] Session teardown detected (" + reason +
                "); suppressing death detection.");
        }
    }

    internal static void ResetForNewSession()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("SessionLifecycle.ResetForNewSession", LogSeconds,
                $"SessionLifecycle.ResetForNewSession: _tearingDown={_tearingDown}");
        }

        if (Interlocked.Exchange(ref _tearingDown, 0) != 0)
        {
            RelayDiagnostics.Debug("[DeathVideo] New local-player session detected; death detection re-enabled.");
        }
    }
}
