// ClientCaptureService.Quit.cs - Game-quit handling for the death and boss video pipelines. Quitting (the menu's Quit
// ...

using System;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.BossDeath.Infrastructure;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Shared.Video;

namespace ValheimDiscordRelay.Shared.Capture;

/// <summary>
///     Game-quit handling for the death and boss video pipelines. Quitting (the menu's Quit button, Alt+F4, the
///     window's close button) used to leave the game hanging while a clip was still being staged, encoded or uploaded:
///     the worker thread sat blocked in img2webp's WaitForExit/ReadToEnd or in a socket call, and the game cannot
///     finish shutting down while a managed thread is stuck in such a call. Now the quit event kills the encoder,
///     aborts the upload and sends the Discord message that would have gone out with the video, with a line saying the
///     player quit before the video was finished.
/// </summary>
internal sealed partial class ClientCaptureService
{
    /// <summary>Timeout of the final text message. Kept short: the game must not linger on a slow connection.</summary>
    private const int QuitSendTimeoutMilliseconds = 5000;

    /// <summary>How long the quit handler waits for that message (the sender is a background thread).</summary>
    private const int QuitSendWaitMilliseconds = 6000;

    /// <summary>How long it waits for a worker that is already delivering the message itself.</summary>
    private const int QuitWorkerWaitMilliseconds = 3000;

    /// <summary>Marks the source line of the flush in its log message.</summary>
    private const int LogLine = 80;

    /// <summary>Death messages without a clip that are being sent in the background right now.</summary>
    private int _deathTextsRunning;

    private bool QuitRequested => Volatile.Read(ref _quitState) != 0;

    /// <summary>
    ///     Called on the main thread when the application is quitting (Application.quitting / OnApplicationQuit). Safe
    ///     to call more than once; only the first call does anything.
    /// </summary>
    internal void OnApplicationQuitting()
    {
        bool first = Interlocked.Exchange(ref _quitState, 1) == 0;

        if (first)
        {
            HandleFirstQuit();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.OnApplicationQuitting: first={first}, _quitState={_quitState}");
        }
    }

    private void HandleFirstQuit()
    {
        FlushDeferredBossAnnouncements();

        bool deathPending = _deathRecording || _deathProcessing;
        bool bossPending = _bossRecording || _bossProcessing;
        bool clipPending = _clipRecording || _clipProcessing;

        if (deathPending || bossPending || clipPending)
        {
            CancelPendingVideos(deathPending, bossPending);
        }

        // a death message that is on its way gets a moment, so quitting right after a death does not lose it
        SpinWait.SpinUntil(() => Volatile.Read(ref _deathTextsRunning) == 0, QuitWorkerWaitMilliseconds);

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.HandleFirstQuit: deathPending={deathPending}, bossPending={bossPending}, " +
                $"clipPending={clipPending}");
        }
    }

    /// <summary>
    ///     A boss kill that is still waiting for its video must not lose its announcement. (The Game.Shutdown patch
    ///     does this too, but Alt+F4 does not necessarily go through Game.Shutdown.) Harmless when nothing is held.
    /// </summary>
    private static void FlushDeferredBossAnnouncements()
    {
        try
        {
            BossKillTracker.FlushDeferredDeaths();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.Quit.48: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not flush the pending boss announcement while quitting.", ex);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ClientCaptureService.FlushDeferredBossAnnouncements: done (line {LogLine})");
        }
    }

    private void CancelPendingVideos(bool deathPending, bool bossPending)
    {
        string pendingKind = "clip";
        if (deathPending)
        {
            pendingKind = "death";
        }
        else if (bossPending)
        {
            pendingKind = "boss";
        }
        else
        {
            // nothing else to do for this case
        }

        RelayDiagnostics.Info(
            "The game is quitting while a " + pendingKind +
            " video is still being processed; cancelling it.");

        // Unblock the worker threads first: kill the encoder, abort the upload. They see QuitRequested and stop.
        WebPTool.CancelActive();
        AbortActiveUploads();

        if (deathPending)
        {
            DeliverQuitDeathMessage();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.CancelPendingVideos: kind={pendingKind}, deathPending={deathPending}");
        }
    }

    private void DeliverQuitDeathMessage()
    {
        string player;
        string quote;

        lock (_sync)
        {
            player = _deathPlayer;
            quote = _deathQuote;
        }

        if (Interlocked.CompareExchange(ref _deathDelivery, 1, 0) == 0)
        {
            SendQuitDeathMessage(player, quote);
        }
        else
        {
            // A worker already delivered the message (or is sending it right now). Give it a moment so the process does
            // not exit in the middle of that send.
            SpinWait.SpinUntil(() => !_deathProcessing, QuitWorkerWaitMilliseconds);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.DeliverQuitDeathMessage: player={player}, _deathDelivery={_deathDelivery}");
        }
    }

    /// <summary>
    ///     Sends the death message that was meant to accompany the video, plus a line saying the player quit before the
    ///     video finished processing.
    /// </summary>
    /// <param name="player">The player's display name.</param>
    /// <param name="quote">The death-cause line in its raw Discord form, or null.</param>
    private void SendQuitDeathMessage(string player, string quote)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ClientCaptureService.SendQuitDeathMessage(player={player}, quote={quote})");
        }

        string name = string.IsNullOrWhiteSpace(player) ? "Valheim Player" : player;
        string safeName = name.Replace("`", "'");

        if (string.IsNullOrWhiteSpace(quote))
        {
            quote = safeName + " got killed by Unknown.";
        }

        // Same shape as the repeat-death message: the normal death line, then the extra line, in one code block.
        string text = DeathMessageBuilder.WrapForDiscord(
            quote.Trim() + "\n" +
            safeName + " quit the game before the death video finished processing, so no video recording of this " +
            "unfortunate death will be presented.");

        string webhookUrl = ClientConfig.DeathVideoWebhookUrl.Value.Trim();
        string username = ClientTextUtils.SanitizeUsername(name);

        // Sent from a background thread so a stalled connection (DNS and connect are not covered by the request
        // timeout) can only delay the quit by QuitSendWaitMilliseconds, never block it.
        var sender = new Thread(() =>
        {
            try
            {
                SendWebhookJson(new Uri(webhookUrl), username, text, QuitSendTimeoutMilliseconds);
            }
            catch (Exception ex)
            {
                if (RuleLog.IsOn())
                {
                    RuleLog.Verbose($"ClientCaptureService.Quit.124: caught {ex.GetType().FullName}: {ex.Message}");
                }

                RelayDiagnostics.Error("Could not send the death message while quitting.", ex);
            }
        });

        sender.IsBackground = true;
        sender.Name = "ValheimDiscordRelay-QuitSend";
        sender.Start();

        if (!sender.Join(QuitSendWaitMilliseconds))
        {
            RelayDiagnostics.Warning("The death message was still being sent when the quit wait ran out.");
        }
    }
}
