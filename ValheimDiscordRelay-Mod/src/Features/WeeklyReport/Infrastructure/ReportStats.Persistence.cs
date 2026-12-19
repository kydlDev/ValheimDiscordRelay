// ReportStats.Persistence.cs - Caller must hold Sync. Returns false if there is no usable file

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Features.WeeklyReport.Infrastructure;

internal static partial class ReportStats
{
    private const int Number2Int = 2;
    private const int Number5 = 5;
    private const int Number4 = 4;
    private const int Number6 = 6;
    private const int Number3 = 3;
    private const int Number8 = 8;
    private const int Number7 = 7;

    // ---------------------------------------------------------------- persistence (plain tab-separated text)
    //
    //   line 1: header start <UTC time, round-trip format> reported <UTC time, same as start> (present only when
    //   Discord accepted the report of that period; builds before this line existed ignore it) player
    //   <name> <1 if joined, else 0> <mob kills> <deaths> <damage> hit <n> <highest hit damage>
    //   <weapon> <enemy> mobkill <n> <mob> <count> mobdeath <n> <mob> <count> deathcause <n> <cause> <count> mobhit
    //   <n> <mob> <highest hit on that mob> (builds before this line existed ignore it) deathhit
    //   <n> <cause> <highest finishing hit> <its damage type, may be empty> (builds before this line existed ignore it)
    //   boss <boss name> <killer> <UTC time> <instance key> <players it killed> <highest hit> <hit by> <hit weapon>
    //             (the last five only in files of this build and later; older builds read the first four and ignore the
    //             rest)
    //   bossfight <instance key> <players it killed> <highest hit> <hit by> <hit weapon> <UTC time of the last news>
    //             (a boss that was fought but not killed yet; builds before this line existed ignore it)
    //   bosskey <boss object key> <UTC time it was counted> (oldest first; builds before this line existed ignore it)
    //
    // Names are URL-escaped, so they can never contain a tab or a line break.

    /// <summary>The state of one load: what the header lines said.</summary>
    private sealed class LoadState
    {
        internal bool HaveStart { get; set; }

        internal DateTimeOffset Start { get; set; } = WallClock.UtcNow;

        internal DateTimeOffset Reported { get; set; } = DateTimeOffset.MinValue;
    }

    /// <summary>How one kind of line is read: the fewest tab-separated parts it needs and the reader.</summary>
    private sealed class LineHandler
    {
        internal int MinParts { get; set; }

        internal Action<string[], LoadState> Run { get; set; }
    }

    private static readonly Dictionary<string, LineHandler> LineHandlers = BuildHandlers();

    private static Dictionary<string, LineHandler> BuildHandlers()
    {
        Dictionary<string, LineHandler> handlers = new Dictionary<string, LineHandler>();
        Register(handlers, "start", Number2Int, LoadStart);
        Register(handlers, "reported", Number2Int, LoadReported);
        Register(handlers, "player", Number6, LoadPlayer);
        Register(handlers, "hit", Number5, LoadHit);
        Register(handlers, "mobkill", Number4, LoadMobKill);
        Register(handlers, "mobdeath", Number4, LoadMobDeath);
        Register(handlers, "mobhit", Number4, LoadMobHit);
        Register(handlers, "deathhit", Number5, LoadDeathHit);
        Register(handlers, "deathcause", Number4, LoadDeathCause);
        Register(handlers, "boss", Number4, LoadBoss);
        Register(handlers, "bossfight", Number7, LoadBossFight);
        Register(handlers, "bosskey", Number3, LoadBossKey);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.BuildHandlers: built {handlers.Count} line readers");
        }

        return handlers;
    }

    private static void Register(Dictionary<string, LineHandler> handlers, string kind, int minParts,
        Action<string[], LoadState> run)
    {
        LineHandler handler = new LineHandler();
        handler.MinParts = minParts;
        handler.Run = run;
        handlers[kind] = handler;
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.Register: kind={kind} minParts={minParts}");
        }
    }

    /// <summary>Caller must hold Sync. Returns false if there is no usable file.</summary>
    private static bool Load()
    {
        bool ok;
        try
        {
            ok = LoadFile();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportStats.Persistence.80: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Warning("[Report] Could not read '" + _path + "': " + ex.Message +
                                     " Starting a new period.");
            ClearAll();
            ok = false;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.Load: returns {ok} (line 92) - path={_path}");
        }

        return ok;
    }

    private static bool LoadFile()
    {
        bool ok = false;
        string[] lines;
        if (TryReadDataLines(out lines))
        {
            LoadState state = new LoadState();
            ClearAll();
            for (int i = 1; i < lines.Length; i++)
            {
                ApplyLine(lines[i].Split('\t'), state);
            }

            ok = FinishLoad(state);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadFile: returns {ok} (line 115) - path={_path}");
        }

        return ok;
    }

    /// <summary>False when there is no file or its first line is not the data file header.</summary>
    private static bool TryReadDataLines(out string[] lines)
    {
        bool usable = false;
        lines = Array.Empty<string>();
        if (!string.IsNullOrEmpty(_path) && File.Exists(_path))
        {
            string[] read = File.ReadAllLines(_path, Encoding.UTF8);
            usable = read.Length > 0 && string.Equals(read[0].Trim(), FileHeader, StringComparison.Ordinal);
            if (usable)
            {
                lines = read;
            }
            else
            {
                RelayDiagnostics.Warning("[Report] '" + _path +
                                         "' is not a weekly report data file; starting a new period.");
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.TryReadDataLines: returns {usable} (line 143) - path={_path}");
        }

        return usable;
    }

    private static bool FinishLoad(LoadState state)
    {
        bool ok = state.HaveStart;
        if (ok)
        {
            PruneBossFightsLocked();
            _periodStartUtc = state.Start;
            _deliveredPeriodStartUtc = state.Reported;
        }
        else
        {
            RelayDiagnostics.Warning("[Report] '" + _path + "' has no period start; starting a new period.");
            ClearAll();
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.FinishLoad: returns {ok} (line 165) - start={state.Start:O}");
        }

        return ok;
    }

    private static void ClearAll()
    {
        Players.Clear();
        BossKills.Clear();
        SeenBossKeys.Clear();
        BossFights.Clear();
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ClearAll: players={Players.Count} bossKills={BossKills.Count}");
        }
    }

    private static void ApplyLine(string[] parts, LoadState state)
    {
        LineHandler handler;
        bool known = LineHandlers.TryGetValue(parts[0], out handler) && parts.Length >= handler.MinParts;
        if (known)
        {
            handler.Run(parts, state);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ApplyLine: kind={parts[0]} parts={parts.Length} read={known}");
        }
    }

    // ---------------------------------------------------------------- small readers

    private static string Unescape(string text)
    {
        string plain = Uri.UnescapeDataString(text);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.Unescape: returns {plain}");
        }

        return plain;
    }

    private static int ParseInt(string text)
    {
        int value;
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ParseInt: returns {value} for text={text}");
        }

        return value;
    }

    private static double ParseDouble(string text)
    {
        double value;
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ParseDouble: returns {value} for text={text}");
        }

        return value;
    }

    /// <summary>A damage number from a file: bad (NaN, infinite, negative) values become 0.</summary>
    private static double SafeDamage(double damage)
    {
        bool bad = double.IsNaN(damage) || double.IsInfinity(damage) || damage < 0.0;
        double safe = bad ? 0.0 : damage;
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.SafeDamage: returns {safe} for damage={damage}");
        }

        return safe;
    }

    private static bool ValidHit(double damage)
    {
        bool valid = damage > 0.0 && !double.IsNaN(damage) && !double.IsInfinity(damage);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ValidHit: returns {valid} for damage={damage}");
        }

        return valid;
    }

    private static int ClampKills(int kills)
    {
        int clamped = Math.Max(0, Math.Min(kills, MaxMobKillsPerEntry));
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ClampKills: returns {clamped} for kills={kills}");
        }

        return clamped;
    }

    private static double ClampHit(double hit)
    {
        double clamped = Math.Min(SafeDamage(hit), MaxDamagePerEntry);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.ClampHit: returns {clamped} for hit={hit}");
        }

        return clamped;
    }

    /// <summary>The player of an escaped name (added when new); null when the name is unusable.</summary>
    private static ReportPlayer PlayerFor(string escapedName)
    {
        string name = NormalizeName(Unescape(escapedName));
        ReportPlayer player = name == null ? null : GetOrAddLocked(name);
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.PlayerFor: returns {(player != null)} for name={name}");
        }

        return player;
    }

    // ---------------------------------------------------------------- one reader per kind of line

    private static void LoadStart(string[] parts, LoadState state)
    {
        DateTimeOffset start;
        state.HaveStart = TryParseUtc(parts[1], out start);
        state.Start = start;
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadStart: haveStart={state.HaveStart} start={start:O}");
        }
    }

    private static void LoadReported(string[] parts, LoadState state)
    {
        DateTimeOffset reported;
        state.Reported = TryParseUtc(parts[1], out reported) ? reported : DateTimeOffset.MinValue;
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadReported: reported={state.Reported:O}");
        }
    }

    private static void LoadPlayer(string[] parts, LoadState state)
    {
        ReportPlayer player = PlayerFor(parts[1]);
        if (player != null)
        {
            player.Joined = parts[Number2Int] == "1";
            player.MobKills = Math.Max(0, ParseInt(parts[Number3]));
            player.Deaths = Math.Max(0, ParseInt(parts[Number4]));
            player.Damage = SafeDamage(ParseDouble(parts[Number5]));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadPlayer: found={player != null} parts={parts.Length}");
        }
    }

    private static void LoadHit(string[] parts, LoadState state)
    {
        string name = NormalizeName(Unescape(parts[1]));
        double hitDamage = ParseDouble(parts[Number2Int]);
        ReportPlayer player = null;
        if (name != null && ValidHit(hitDamage))
        {
            player = GetOrAddLocked(name);
        }

        if (player != null)
        {
            player.HighestHitDamage = Math.Min(hitDamage, MaxDamagePerEntry);
            player.HighestHitWeapon = Unescape(parts[Number3]);
            // A file from an earlier build may hold a prefab name or key: shown in English from now on.
            player.HighestHitEnemy = CreatureLabel(Unescape(parts[Number4]), null, "Unknown enemy");
        }

        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.LoadHit: name={name} damage={hitDamage} stored={player != null}");
        }
    }

    /// <summary>The player and English label of a "name, thing, count" line; false when the line is unusable.</summary>
    private static bool TryCount(string[] parts, out ReportPlayer player, out string label, out int count)
    {
        string name = NormalizeName(Unescape(parts[1]));
        count = ParseInt(parts[Number3]);
        player = name != null && count > 0 ? GetOrAddLocked(name) : null;
        // Files from an earlier build hold prefab names ("Greydwarf_Elite"): converted to English here.
        label = player == null ? null : CreatureLabel(Unescape(parts[Number2Int]), null, null);
        bool usable = player != null && label != null;
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ReportStats.TryCount: returns {usable} (line 335) - name={name} count={count}");
        }

        return usable;
    }
}
