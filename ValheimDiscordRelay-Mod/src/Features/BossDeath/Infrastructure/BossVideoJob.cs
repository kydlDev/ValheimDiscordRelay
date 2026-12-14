// BossVideoJob.cs - Everything one boss-death video needs: where it goes, what it is called and the ...

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ValheimDiscordRelay.Features.Clips.Domain;

namespace ValheimDiscordRelay.Features.BossDeath.Infrastructure;

/// <summary>Everything one boss-death video needs: where it goes, what it is called and the captured frames.</summary>
internal sealed class BossVideoJob
{
    internal string BossName { get; set; }
    internal string WebhookUrl { get; set; }
    internal string Username { get; set; }
    internal string AvatarUrl { get; set; }

    /// <summary>The staged frames, each with the time it is shown.</summary>
    internal List<StagedFrame> Frames { get; set; }

    internal string AnnounceKey { get; set; }
    internal long RemoteOwner { get; set; }
}
