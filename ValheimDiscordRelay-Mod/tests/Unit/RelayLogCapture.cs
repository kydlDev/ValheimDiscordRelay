// RelayLogCapture.cs - TEST ONLY: the lines the mod's own code writes to the log while a test runs

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using KydlCore.Common;
using ValheimDiscordRelay.Shared;

namespace ValheimDiscordRelay.Tests.Unit;

/// <summary>
///     Listens to the log of the assembly the mod's code stands in (this test assembly, or the mod's own one in a
///     test-quality run), with the debug log switched on.
/// </summary>
internal sealed class RelayLogCapture : ILogListener
{
    private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public |
                                     BindingFlags.NonPublic;

    private readonly object _context;
    private readonly ManualLogSource _source = new("RelayTest");

    internal RelayLogCapture()
    {
        Type contexts = typeof(ModLog).Assembly.GetType("KydlCore.Common.ModContexts", true);
        _context = contexts.GetMethod("For", Any, null, new[] { typeof(Assembly) }, null)
            .Invoke(null, new object[] { typeof(RelayDiagnostics).Assembly });
        Set("Source", _source);
        Set("DebugOn", (Func<bool>)(() => true));
        Logger.Sources.Add(_source);
        Logger.Listeners.Add(this);
    }

    internal List<string> Lines { get; } = new();

    public void LogEvent(object sender, LogEventArgs eventArgs)
    {
        Lines.Add(eventArgs.Level + ": " + eventArgs.Data);
    }

    public void Dispose()
    {
        Set("DebugOn", (Func<bool>)(() => false));
        Set("Source", null);
        Logger.Listeners.Remove(this);
        Logger.Sources.Remove(_source);
        _source.Dispose();
    }

    private void Set(string member, object value)
    {
        Type type = _context.GetType();
        PropertyInfo property = type.GetProperty(member, Any);
        if (property != null)
        {
            property.SetValue(_context, value);
        }
        else
        {
            type.GetField(member, Any).SetValue(_context, value);
        }
    }
}
