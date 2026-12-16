// LocTableTests.cs - The player-facing English text table of ValheimDiscordRelay (VdrText.En): prefix, no blank
// text, no broken encoding, and every Loc.T key used in the code exists in the table

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ValheimDiscordRelay.Tests.Integration;

/// <summary>
///     The player-facing English text table of ValheimDiscordRelay (ValheimDiscordRelay.VdrText.En). The table is plain
///     data, so everything that can go wrong with it (a blank text, a mangled character, a key used in the code that
///     the table lacks) is checkable without the game. Internal types are read by reflection from the built DLL.
/// </summary>
[TestFixture]
public class LocTableTests
{
    private const string TextType = "ValheimDiscordRelay.VdrText";
    private static readonly Regex Mojibake = new("[\u00C2\u00C3][\u0080-\u00BF]");
    private static readonly Regex KeyUse = new("Loc\\.(?:T|Token)\\(\"(vdr_[a-z0-9_]+)\"");

    private static Dictionary<string, string> English =>
        (Dictionary<string, string>)ModAssembly.GetStatic(TextType, "En");

    public static IEnumerable<string> EnglishKeys()
    {
        return English.Keys.ToList();
    }

    [Test]
    public void Table_English_HoldsTheReportAndHubTexts()
    {
        Assert.That(English, Has.Count.GreaterThan(30));
    }

    [TestCaseSource(nameof(EnglishKeys))]
    public void Key_AnyEntry_StartsWithVdrPrefix(string key)
    {
        Assert.That(key, Does.StartWith("vdr_"));
    }

    [TestCaseSource(nameof(EnglishKeys))]
    public void Text_AnyEntry_IsNotBlank(string key)
    {
        Assert.That(English[key], Is.Not.Null.And.Not.Empty.And.Not.Matches(@"^\s+$"));
    }

    [Test]
    public void Text_AllEntries_ContainNoBrokenEncoding()
    {
        var bad = English.Where(kv => kv.Value.IndexOf('\uFFFD') >= 0 || Mojibake.IsMatch(kv.Value))
            .Select(kv => kv.Key).ToList();

        Assert.That(bad, Is.Empty, "a replacement character or UTF-8 read as Windows-1252");
    }

    [Test]
    public void Code_EveryUsedKey_ExistsInTheTable()
    {
        var used = Directory.GetFiles(TestPaths.Src, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => KeyUse.Matches(File.ReadAllText(f)).Cast<Match>().Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        var missing = used.Where(k => !English.ContainsKey(k)).ToList();

        Assert.That(used, Is.Not.Empty);
        Assert.That(missing, Is.Empty, "keys used with Loc.T but missing in VdrText.En");
    }

    [Test]
    public void Code_EveryTableKey_IsUsed()
    {
        string all = string.Join("\n", Directory.GetFiles(TestPaths.Src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("VdrText.cs", StringComparison.Ordinal)).Select(File.ReadAllText));
        var unused = English.Keys.Where(k => all.IndexOf("\"" + k + "\"", StringComparison.Ordinal) < 0).ToList();

        Assert.That(unused, Is.Empty, "keys in the table that no code uses");
    }
}
