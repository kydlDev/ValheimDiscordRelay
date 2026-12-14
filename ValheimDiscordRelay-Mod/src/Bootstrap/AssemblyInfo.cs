// AssemblyInfo.cs - The unit tests see the internal pure rules straight from this project in quality runs ...

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

// The unit tests see the internal pure rules straight from this project in quality runs (Stryker mutates THIS code,
// test-quality.ps1).
[assembly: InternalsVisibleTo("ValheimDiscordRelay.UnitTests")]

// Approved by the user for this one rule only (2026-12-14): the log text of ModLog/RuleLog is diagnostic text, not
// player-facing text; everything the player reads goes through KydlCore Loc (checked by the text-check gate).
[assembly: SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification = "Mod log text, not player-facing text; player text goes through KydlCore Loc (text-check gate)")]
