// LoggingRulesTests.cs - PROJECT_RULES 8 ("with debug on, absolutely everything is tracked", user 2026-11-20)

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ValheimDiscordRelay.Tests.Integration;

/// <summary>
///     PROJECT_RULES 8 ("with debug on, absolutely everything is tracked", user 2026-11-20): every block-bodied method
///     under src/ (not src/Testing) writes a debug line (ModLog in game code, RuleLog in the pure code), and every
///     `return` has a log line on it or right above it, so no method stops silently. Origin: GunPowdered 2026-11-20 -
///     the musket reload key failed in game and nothing was logged (229 of 416 game methods had no log line).
///     Expression-bodied members (=>) are not checked; give them a block body when they decide something. PROPER
///     logging, not just any logging (user 2026-11-25): a line that only proves "the method ran" cannot show why
///     something failed (Claude/lessons/DIAGNOSTIC_LOGGING.md 1: "if this fails, will ONE log show why?"). So the tests
///     also check that
///     - a log CALL exists (ModLog.IsDue / RuleLog.IsOn / RuleLog.Due only decide whether to log, they are not a log
///     line),
///     - a Verbose / Info / Warn / Error / Every message carries a value (an interpolated {hole}, a concatenation or a
///     variable): the inputs, the decision or the result, and is not a bare "Name()",
///     - the log on or above a `return` carries a value too (what is returned and why),
///     - every catch logs the exception it caught (the variable itself, not just "failed"). State / Decision / Check
///     carry their what / from / to / reason / expected values as arguments and count as meaningful.
/// </summary>
[TestFixture]
public class LoggingRulesTests
{
    private static readonly Regex Signature =
        new(
            @"^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|internal|private|protected|static|override|virtual|sealed|unsafe|new" +
            @"|extern)\s+)*([\w<>\[\],\.\?]+(?:\s*<[^>]*>)?)\s+(\w+)\s*(<[^>]*>)?\s*\(.*\)\s*(?:where\s+[^{]*)?$");

    private static readonly Regex Return = new(@"(?<![\w.])return(\s+[^;]*)?;");

    private static readonly Regex LogCall =
        new(@"\b(?:ModLog|RuleLog)\.(Verbose|Info|Warn|Error|State|Decision|Check|CheckRange|Every)\(");

    private static readonly Regex Catch = new(@"\bcatch\b\s*(?:\(\s*([\w\.]+)(?:\s+(\w+))?\s*\))?");

    private static readonly HashSet<string> NotMethods = new()
    {
        "if", "for", "foreach", "while", "switch", "using", "lock", "catch", "return", "nameof", "typeof", "new",
        "else", "get", "set"
    };

    private static readonly HashSet<string> Structured = new() { "State", "Decision", "Check", "CheckRange" };

    private sealed class Method
    {
        public int Close;
        public string File = "";
        public string Name = "";
        public int Open;
    }

    /// <summary>One ModLog / RuleLog call: its kind, its message argument and the lines it spans (0-based).</summary>
    private sealed class LogStatement
    {
        public int First;
        public string Kind = "";
        public int Last;
        public string Message = "";
    }

    private static IEnumerable<string> SourceFiles()
    {
        return Directory.GetFiles(TestPaths.Src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsLogListener(f) && !f.Replace('\\', '/').Contains("/src/Testing/") &&
                        Path.GetFileName(f) != "RuleLog.cs");
    }

    // code that receives every log line (a BepInEx ILogListener, Unity's logMessageReceived) must never log: each of
    // its own lines would come back to it and loop forever (KydlCore FlightListener, 2026-11-20: the log filled up and
    // Valheim did not start)
    private static bool IsLogListener(string file)
    {
        string text = File.ReadAllText(file);
        return text.Contains("ILogListener") || text.Contains("logMessageReceived");
    }

    [Test]
    public void LogListeners_NeverLog()
    {
        var looping = Directory.GetFiles(TestPaths.Src, "*.cs", SearchOption.AllDirectories).Where(IsLogListener)
            .Where(f => File.ReadAllLines(f).Any(l => MentionsLog(Code(l)))).Select(Path.GetFileName).ToList();
        Assert.That(looping, Is.Empty,
            "a log listener that logs calls itself again for every line it writes (endless loop)");
    }

    private static List<Method> Methods(string file, string[] lines)
    {
        var found = new List<Method>();
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            Match m = Signature.Match(lines[i]);
            bool excluded = NotMethods.Contains(m.Groups[2].Value) || NotMethods.Contains(m.Groups[1].Value) ||
                            m.Groups[1].Value.Contains("=");
            if (!m.Success || lines[i + 1].Trim() != "{" || excluded)
            {
                continue;
            }

            int depth = 0;
            int j = i + 1;
            for (; j < lines.Length; j++)
            {
                string code = Code(lines[j]);
                depth += code.Count(c => c == '{') - code.Count(c => c == '}');
                if (depth == 0)
                {
                    break;
                }
            }

            found.Add(new Method { File = file, Name = m.Groups[2].Value, Open = i + 1, Close = j });
        }

        return found;
    }

    private static string Code(string line)
    {
        int c = line.IndexOf("//", StringComparison.Ordinal);
        return c >= 0 ? line.Substring(0, c) : line;
    }

    private static bool MentionsLog(string text)
    {
        return text.Contains("ModLog.") || text.Contains("RuleLog.");
    }

    /// <summary>
    ///     Every ModLog / RuleLog call of the file with its message argument (parentheses and commas are counted
    ///     outside string literals only).
    /// </summary>
    private static List<LogStatement> LogStatements(string[] lines)
    {
        string text = string.Join("\n", lines.Select(Code));
        var found = new List<LogStatement>();
        foreach (Match m in LogCall.Matches(text))
        {
            int i = m.Index + m.Length;
            List<string> args = ReadArgs(text, ref i);
            string kind = m.Groups[1].Value;
            string message = kind == "Every" ? args.Last().Trim() : args[0].Trim();
            found.Add(new LogStatement
            {
                Kind = kind,
                Message = message,
                First = text.Take(m.Index).Count(ch => ch == '\n'),
                Last = text.Take(i).Count(ch => ch == '\n')
            });
        }

        return found;
    }

    /// <summary>
    ///     The top-level arguments of the call whose "(" was just read (i is the position after it; on return it is the
    ///     position after the closing parenthesis).
    /// </summary>
    private static List<string> ReadArgs(string text, ref int i)
    {
        int depth = 1;
        int argStart = i;
        bool inString = false;
        var args = new List<string>();
        for (; i < text.Length && depth > 0; i++)
        {
            char c = text[i];
            if (c == '"' && (i == 0 || text[i - 1] != '\\'))
            {
                inString = !inString;
            }
            else if (!inString)
            {
                int delta = BracketDelta(c);
                depth += delta;
                if (delta == 0 && c == ',' && depth == 1)
                {
                    args.Add(text.Substring(argStart, i - argStart));
                    argStart = i + 1;
                }
            }
            else
            {
                // inside a string literal: parentheses and commas do not count
            }
        }

        args.Add(text.Substring(argStart, Math.Max(0, i - 1 - argStart)));
        return args;
    }

    /// <summary>+1 for an opening bracket, -1 for a closing one, else 0.</summary>
    private static int BracketDelta(char c)
    {
        int delta = 0;
        if (c == '(' || c == '[')
        {
            delta = 1;
        }
        else if (c == ')' || c == ']')
        {
            delta = -1;
        }
        else
        {
            // not a bracket
        }

        return delta;
    }

    /// <summary>
    ///     The message names a value (an input, a decision, a result): an interpolated {hole}, a concatenation, or a
    ///     variable.
    /// </summary>
    private static bool HasValue(string message)
    {
        if (!message.StartsWith("\"", StringComparison.Ordinal) &&
            !message.StartsWith("$\"", StringComparison.Ordinal) &&
            !message.StartsWith("@\"", StringComparison.Ordinal))
        {
            return message.Length > 0;
        }

        if (message.StartsWith("$\"", StringComparison.Ordinal))
        {
            return message.Contains("{");
        }

        return Regex.IsMatch(message, "\"\\s*\\+|\\+\\s*\"");
    }

    /// <summary>A bare "Name()": text that says nothing the code position does not already say.</summary>
    private static bool ContentFree(string message)
    {
        return Regex.IsMatch(message, "^\\$?\"[\\w\\.]+\\(\\)\"$");
    }

    private static bool Meaningful(LogStatement s)
    {
        return Structured.Contains(s.Kind) || (HasValue(s.Message) && !ContentFree(s.Message));
    }

    [Test]
    public void EveryMethod_WritesADebugLine()
    {
        var silent = new List<string>();
        foreach (string f in SourceFiles())
        {
            string[] lines = File.ReadAllLines(f);
            List<LogStatement> logs = LogStatements(lines);
            foreach (Method m in Methods(f, lines))
            {
                if (!logs.Any(s => s.First >= m.Open && s.First <= m.Close))
                {
                    silent.Add(Path.GetFileName(f) + ": " + m.Name);
                }
            }
        }

        Assert.That(silent, Is.Empty,
            "methods without a ModLog / RuleLog CALL (IsDue / IsOn / Due are only conditions; PROJECT_RULES 8; " +
            "Claude/lessons/scripts/add_method_logging.py adds them)");
    }

    [Test]
    public void EveryLogLine_CarriesAValue_NotJustThatTheCodeRan()
    {
        var empty = new List<string>();
        foreach (string f in SourceFiles())
        {
            foreach (LogStatement s in LogStatements(File.ReadAllLines(f)))
            {
                if (!Meaningful(s))
                {
                    empty.Add(Path.GetFileName(f) + ":" + (s.First + 1) + " " + s.Kind + "(" + s.Message + ")");
                }
            }
        }

        Assert.That(empty, Is.Empty,
            "log lines that name no input, decision or result (a constant text or a bare \"Name()\"): add the values " +
            "that would show why this fails - DIAGNOSTIC_LOGGING.md 1");
    }

    [Test]
    public void EveryReturn_IsLogged()
    {
        var silent = new List<string>();
        foreach (string f in SourceFiles())
        {
            string[] lines = File.ReadAllLines(f);
            List<LogStatement> logs = LogStatements(lines);
            foreach (Method m in Methods(f, lines))
            {
                silent.AddRange(Enumerable.Range(m.Open + 1, Math.Max(0, m.Close - m.Open - 1))
                    .Where(k => IsReturn(lines[k]) && !ReturnIsLogged(lines, logs, m, k))
                    .Select(k => Path.GetFileName(f) + ":" + (k + 1) + " in " + m.Name));
            }
        }

        Assert.That(silent, Is.Empty,
            "returns without a log call that names a value, on the line or right above it (PROJECT_RULES 8: no " +
            "method stops silently; say what is returned and why)");
    }

    private static bool IsReturn(string line)
    {
        string code = Code(line);
        return Return.IsMatch(code) && !code.Contains("yield") && !code.Contains("=>");
    }

    /// <summary>
    ///     A meaningful log call on the return's line or ending on the line above it; a guard block "if
    ///     (RuleLog.IsOn()) { log }" that closes right above the return (blank lines between are skipped, the formatter
    ///     adds one) counts as that line.
    /// </summary>
    private static bool ReturnIsLogged(string[] lines, List<LogStatement> logs, Method m, int k)
    {
        int above = k - 1;
        while (above > m.Open && lines[above].Trim().Length == 0)
        {
            above--;
        }

        int guardLast = lines[above].Trim() == "}" ? above - 1 : above;
        return logs.Any(s => Meaningful(s) && (s.Last == k || s.Last == above || s.Last == guardLast));
    }

    [Test]
    public void EveryCatch_LogsTheExceptionItCaught()
    {
        var bad = new List<string>();
        foreach (string f in SourceFiles())
        {
            string[] lines = File.ReadAllLines(f);
            List<LogStatement> logs = LogStatements(lines);
            for (int i = 0; i < lines.Length; i++)
            {
                string variable = CatchVariable(lines[i]);
                if (variable != null && !CatchLogsIt(lines, logs, i, variable))
                {
                    bad.Add(Path.GetFileName(f) + ":" + (i + 1) + (variable.Length == 0
                        ? " catch without a variable"
                        : " catch (" + variable + ") does not log it"));
                }
            }
        }

        Assert.That(bad, Is.Empty,
            "a catch must log the exception: catch (SpecificException ex) -> ModLog line with ex.GetType().FullName " +
            "/ ex.Message, what the code was doing and what it does instead (DIAGNOSTIC_LOGGING.md 2)");
    }

    /// <summary>
    ///     The exception variable of a catch on this line ("" when it has none), or null when the line is no catch. The
    ///     word "catch" inside a string literal (a config description) is not a catch block (ChestSnapping 2026-11-26).
    /// </summary>
    private static string CatchVariable(string line)
    {
        string code = Regex.Replace(Code(line), "\"([^\"\\\\]|\\\\.)*\"", "\"\"");
        Match c = Catch.Match(code);
        bool isCatch = c.Success && Regex.IsMatch(code, @"(^|[\s}])catch\b");
        return isCatch ? c.Groups[2].Value : null;
    }

    private static bool CatchLogsIt(string[] lines, List<LogStatement> logs, int start, string variable)
    {
        int depth = 0;
        int end = start;
        bool opened = false;
        for (int j = start; j < lines.Length && !(opened && depth <= 0); j++)
        {
            string body = Code(lines[j]);
            depth += body.Count(ch => ch == '{') - body.Count(ch => ch == '}');
            opened = opened || body.Contains("{");
            end = j;
        }

        return variable.Length > 0 && logs.Any(s => s.First >= start && s.First <= end
                                                                     && string.Join("\n",
                                                                             lines.Skip(s.First)
                                                                                 .Take(s.Last - s.First + 1))
                                                                         .Contains(variable));
    }

    /// <summary>
    ///     Whoever has a webhook address can post in that channel, and players share their logs: a log line may say
    ///     that an address is set, never what it is (found 2026-12-22 in the debug lines of 2.1.2).
    /// </summary>
    [Test]
    public void NoLogLine_WritesAWebhookAddress()
    {
        var address =
            new Regex(@"\{(?:\w+\.)*(?:\w*[wW]ebhook(?:Url)?(?:\.Value)?|url)\}|\+\s*(?:\w*[wW]ebhookUrl|url)\b");
        var leaking = new List<string>();
        foreach (string f in SourceFiles())
        {
            leaking.AddRange(LogStatements(File.ReadAllLines(f)).Where(s => address.IsMatch(s.Message))
                .Select(s => Path.GetFileName(f) + ":" + (s.First + 1)));
        }

        Assert.That(leaking, Is.Empty, "log lines with a webhook address: " + string.Join(", ", leaking));
    }

    /// <summary>
    ///     The text of a Process object is its name, and the game's runtime throws when that cannot be read. One such
    ///     log line ended every clip encode as soon as the debug log was on (lab run 2026-12-23): log a label or the
    ///     exit code.
    /// </summary>
    [Test]
    public void NoLogLine_WritesAProcessObject()
    {
        var bad = new List<string>();
        foreach (string f in SourceFiles())
        {
            string[] lines = File.ReadAllLines(f);
            string[] names = Regex.Matches(string.Join("\n", lines), @"\bProcess (\w+)\s*(?:[,)=;]|in\b)")
                .Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToArray();
            bad.AddRange(LogStatements(lines)
                .Where(s => names.Any(n => Regex.IsMatch(s.Message, @"\{" + n + @"\}|\+\s*" + n + @"\b(?!\.)")))
                .Select(s => Path.GetFileName(f) + ":" + (s.First + 1)));
        }

        Assert.That(bad, Is.Empty, "log lines with a Process object: " + string.Join(", ", bad));
    }

    /// <summary>
    ///     Encoding a picture on the main thread stands the game still: every full-screen PNG cost a quarter of a
    ///     second (lab run 2026-12-23). FrameEncoder does it on a worker thread; only Unity's own synchronous
    ///     screenshot, the last retry, still encodes in place.
    /// </summary>
    [Test]
    public void NoPicture_IsEncodedOnTheMainThread()
    {
        string[] bad = SourceFiles()
            .Where(f => !f.Contains("TestHooks"))
            .SelectMany(f => File.ReadAllLines(f)
                .Where(l => Regex.IsMatch(l, @"\.EncodeTo(JPG|PNG|TGA|EXR)\("))
                .Select(l => Path.GetFileName(f) + ": " + l.Trim()))
            .Where(l => !l.Contains("opaque.EncodeToPNG()"))
            .ToArray();

        Assert.That(bad, Is.Empty, "encode with FrameEncoder: " + string.Join(", ", bad));
    }
}
