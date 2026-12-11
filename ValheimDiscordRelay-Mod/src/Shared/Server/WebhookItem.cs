using System;

namespace ValheimDiscordRelay.Shared.Server
{
    /// <summary>One message waiting in the webhook queue (split out of WebhookWorker, release gate G04).</summary>
    internal sealed class WebhookItem
    {
        public string WebhookUrl;
        public string Username;
        public string Content;

        /// <summary>When set, sent as-is instead of building a chat payload from Username/Content.</summary>
        public string PayloadJson;

        /// <summary>Human-readable description used in log lines for PayloadJson items.</summary>
        public string Label;

        /// <summary>
        /// Called once with the final outcome: true when Discord accepted the message, false when it was given up on or
        /// dropped. Runs on the worker thread (or on the thread that dropped the item), so it must only set flags.
        /// </summary>
        public Action<bool> OnComplete;

        /// <summary>
        /// True for messages that must not be lost to the queue limit (the weekly report's parts): they are never
        /// evicted and do not count towards [Chat] Server - Queue Limit.
        /// </summary>
        public bool ExemptFromLimit;

        /// <summary>True once the chat line was resent under the neutral sender name (Discord refused the player name).</summary>
        public bool NameFallbackUsed;
    }
}
