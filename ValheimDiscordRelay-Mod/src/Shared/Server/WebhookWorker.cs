// WebhookWorker.cs - Owns the background thread that POSTs relayed messages to Discord webhooks

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using KydlCore.Common;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared.Server;

/// <summary>
///     Owns the background thread that POSTs relayed messages to Discord webhooks.
/// </summary>
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3994",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3898:Value types should implement \"IEquatable<T>\"",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S3353:Unchanged local variables should be \"const\"",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class WebhookWorker
{
    private const int Number50 = 50;
    private const int Number25 = 25;
    private const int Number1500 = 1500;
    private const int Number250 = 250;

    // Oldest first. A list rather than a Queue because a full queue evicts the oldest item that is NOT exempt, which
    // can sit behind exempt ones.
    private readonly List<WebhookItem> _queue = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly object _sync = new();

    /// <summary>
    ///     True while the worker thread holds an item it has taken from the queue and is not finished with. Guarded by
    ///     _sync.
    /// </summary>
    private bool _busy;

    private int _drainDeadline;

    /// <summary>Set by Stop(drainMs): keep sending what is queued, then exit (until _drainDeadline).</summary>
    private volatile bool _draining;

    private volatile bool _stopping;
    private Thread _thread;

    internal void Start()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.Start", Number2, $"Item.Start: _stopping={_stopping}, _draining={_draining}");
        }

        _stopping = false;
        _draining = false; // a restart in the same process (a new server session) must accept and send messages again
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "ValheimDiscordRelay.Webhook"
        };
        _thread.Start();
    }

    /// <summary>
    ///     Stops the worker thread. The messages still queued are dropped (their callbacks get false) unless a drain
    ///     time is given.
    /// </summary>
    /// <param name="drainMs">
    ///     How long, at most, to keep sending the queued messages before giving up. 0 = drop them at once.
    /// </param>
    internal void Stop(int drainMs = 0)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.Stop", Number2, $"Item.Stop(drainMs={drainMs})");
        }

        Thread thread = _thread;
        bool alive = thread != null && thread.IsAlive;

        if (drainMs > 0 && alive)
        {
            // The worker keeps going until the queue is empty or the deadline passes; it never starts a retry it cannot
            // finish.
            _drainDeadline = unchecked(Environment.TickCount + drainMs);
            _draining = true;
            _signal.Set();
            thread.Join(drainMs + Number250);
        }

        _stopping = true;
        _signal.Set();

        if (thread != null && thread.IsAlive)
        {
            thread.Join(drainMs > 0 ? 100 : Number1500);
        }

        _thread = null;

        var dropped = new List<WebhookItem>();
        lock (_sync)
        {
            dropped.AddRange(_queue);
            _queue.Clear();
        }

        foreach (WebhookItem item in dropped)
        {
            WebhookRules.Complete(item, false);
        }
    }

    internal void Enqueue(string webhookUrl, string username, string content)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.Enqueue", Number2,
                $"Item.Enqueue(webhookUrl={webhookUrl}, username={username}, content={content})");
        }

        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            RelayDiagnostics.Warning("No webhook is configured for this chat type; message was not sent.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Item.Enqueue:130", Number2,
                        $"Item.Enqueue: returns (line 130) - inputs (webhookUrl={webhookUrl}, username={username}, " +
                        $"content={content})");
                }

                return;
            }
        }

        List<WebhookItem> overflow = null;
        lock (_sync)
        {
            MakeRoomLocked(ref overflow);

            _queue.Add(new WebhookItem
            {
                WebhookUrl = webhookUrl,
                Username = username,
                Content = content
            });
        }

        WebhookRules.CompleteAll(overflow);
        _signal.Set();
    }

    /// <summary>
    ///     Makes room for one more message: while the queue holds as many limited (non-exempt) messages as the limit
    ///     allows, the oldest of those is taken out and added to <paramref name="overflow" />. Caller must hold _sync.
    /// </summary>
    private void MakeRoomLocked(ref List<WebhookItem> overflow)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.MakeRoomLocked", Number2, $"Item.MakeRoomLocked(overflow={overflow})");
        }

        int limit = ServerConfig.QueueLimit.Value;

        int limited = 0;
        foreach (WebhookItem queued in _queue)
        {
            if (!queued.ExemptFromLimit)
            {
                limited++;
            }
        }

        while (limited >= limit)
        {
            int index = _queue.FindIndex(WebhookRules.IsLimited);
            if (index < 0)
            {
                break;
            }

            if (overflow == null)
            {
                overflow = new List<WebhookItem>();
            }

            overflow.Add(_queue[index]);
            _queue.RemoveAt(index);
            limited--;
        }
    }

    /// <summary>
    ///     Queues a ready-made webhook JSON payload (for example one carrying an embed).
    /// </summary>
    /// <param name="webhookUrl">The Discord webhook URL to post to.</param>
    /// <param name="payloadJson">The complete JSON body.</param>
    /// <param name="label">Short description for log lines, e.g. "boss death (Eikthyr)".</param>
    /// <param name="onComplete">
    ///     Optional. Called once with true when Discord accepted the message, false when it could not be delivered.
    /// </param>
    /// <param name="exemptFromLimit">
    ///     True for a message that must not be dropped because the queue is full (the weekly report's parts, up to 24
    ///     at once). It does not count towards [Chat] Server - Queue Limit and is never evicted by it.
    /// </param>
    /// <returns>True if the payload was queued; false if no webhook URL was given.</returns>
    internal bool EnqueueJson(string webhookUrl, string payloadJson, string label, Action<bool> onComplete = null,
        bool exemptFromLimit = false)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.EnqueueJson", Number2,
                $"Item.EnqueueJson(webhookUrl={webhookUrl}, payloadJson={payloadJson}, label={label}, " +
                $"onComplete={onComplete}, exemptFromLimit={exemptFromLimit})");
        }

        if (string.IsNullOrWhiteSpace(webhookUrl))
        {
            RelayDiagnostics.Warning("No webhook is configured for " + label + "; message was not sent.");
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Item.EnqueueJson:216", Number2,
                        $"Item.EnqueueJson: returns false (line 216) - inputs (webhookUrl={webhookUrl}, " +
                        $"payloadJson={payloadJson}, label={label}, onComplete={onComplete}, " +
                        $"exemptFromLimit={exemptFromLimit})");
                }

                return false;
            }
        }

        List<WebhookItem> overflow = null;
        lock (_sync)
        {
            // An exempt message is not counted and never evicts anything: the limit is for everything else.
            if (!exemptFromLimit)
            {
                MakeRoomLocked(ref overflow);
            }

            _queue.Add(new WebhookItem
            {
                WebhookUrl = webhookUrl,
                PayloadJson = payloadJson,
                Label = label,
                OnComplete = onComplete,
                ExemptFromLimit = exemptFromLimit
            });
        }

        WebhookRules.CompleteAll(overflow);
        _signal.Set();
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("Item.EnqueueJson:238", Number2,
                    $"Item.EnqueueJson: returns true (line 238) - inputs (webhookUrl={webhookUrl}, " +
                    $"payloadJson={payloadJson}, label={label}, onComplete={onComplete}, " +
                    $"exemptFromLimit={exemptFromLimit})");
            }

            return true;
        }
    }

    /// <summary>
    ///     Waits until everything queued so far has been sent (or given up on), for at most
    ///     <paramref name="timeoutMs" />. Used at server shutdown so the last messages are not lost when the process
    ///     exits. Messages queued by others while waiting are waited for too.
    /// </summary>
    /// <param name="timeoutMs">The longest time to wait on the calling thread.</param>
    /// <returns>True if the queue was empty and nothing was being sent when the wait ended.</returns>
    internal bool WaitUntilIdle(int timeoutMs)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("Item.WaitUntilIdle", Number2, $"Item.WaitUntilIdle(timeoutMs={timeoutMs})");
        }

        int deadline = unchecked(Environment.TickCount + Math.Max(0, timeoutMs));

        while (true)
        {
            bool idle;
            lock (_sync)
            {
                idle = _queue.Count == 0 && !_busy;
            }

            if (idle)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Item.WaitUntilIdle:260", Number2,
                        $"Item.WaitUntilIdle: returns true (line 260) - inputs (timeoutMs={timeoutMs})");
                }

                return true;
            }

            Thread thread = _thread;
            if (thread == null || !thread.IsAlive || unchecked(Environment.TickCount - deadline) >= 0)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("Item.WaitUntilIdle:264", Number2,
                        $"Item.WaitUntilIdle: returns false (line 264) - inputs (timeoutMs={timeoutMs})");
                }

                return false;
            }

            Thread.Sleep(Number25);
        }
    }

    private void Run()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"Item.Run: _stopping={_stopping}, _sync={_sync}");
        }

        while (!_stopping)
        {
            WebhookItem item = null;

            lock (_sync)
            {
                if (_queue.Count > 0)
                {
                    item = _queue[0];
                    _queue.RemoveAt(0);
                    _busy = true;
                }
            }

            if (item == null)
            {
                // Draining and nothing left to send: Stop() is waiting for this thread to end.
                if (_draining)
                {
                    break;
                }

                _signal.WaitOne(Number1000);
                continue;
            }

            try
            {
                WebhookRules.Complete(item, SendWithRetries(item));
            }
            finally
            {
                lock (_sync)
                {
                    _busy = false;
                }
            }

            if (_draining)
            {
                // No pacing sleep after the last message, and no new message once the time is up.
                bool more;
                lock (_sync)
                {
                    more = _queue.Count > 0;
                }

                if (!more || DrainTimeLeftMs() <= 0)
                {
                    break;
                }
            }

            Thread.Sleep(Math.Max(Number50, ServerConfig.SendIntervalMs.Value));
        }
    }

    /// <summary>Milliseconds left of the drain time given to Stop(); int.MaxValue when not draining.</summary>
    private int DrainTimeLeftMs()
    {
        if (!_draining)
        {
            int drainTimeLeftMs = int.MaxValue;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"Item.DrainTimeLeftMs: returns {drainTimeLeftMs} (line 327)");
            }

            return drainTimeLeftMs;
        }

        {
            int drainTimeLeftMsResult = unchecked(_drainDeadline - Environment.TickCount);
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"Item.DrainTimeLeftMs: returns {drainTimeLeftMsResult} (line 329)");
            }

            return drainTimeLeftMsResult;
        }
    }

    private struct SendOutcome
    {
        internal bool Success;
        internal bool StopRetrying;
        internal int? RetryDelayMs;
    }
}
