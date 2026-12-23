// ConfigOrder.cs - The tag BepInEx's Configuration Manager (F1) reads: Order sets where a setting sits ...

using BepInEx.Configuration;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Configuration;

/// <summary>
///     The tag BepInEx's Configuration Manager (F1) reads: <c>Order</c> sets where a setting sits inside its category,
///     a HIGHER number is HIGHER in the list (default 0). The KY hub settings tab (F6) lists a category in the order
///     the entries are bound instead, so the same order is kept by binding them in that order (user 2026-11-17:
///     [General] Enable Mod is the first setting of every mod, in both menus).
/// </summary>
internal sealed class ConfigurationManagerAttributes
{
    internal int? Order;
}

/// <summary>
///     Descriptions that carry the F1 order tag. <see cref="First" /> = top of its category, <see cref="Last" /> =
///     bottom of it.
/// </summary>
internal static class ConfigOrder
{
    private const double LogSeconds = 2d;

    internal const int FirstOrder = 1000;
    internal const int LastOrder = -1000;

    internal static ConfigDescription First(string description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ConfigOrder.First", LogSeconds, $"ConfigOrder.First(description={description})");
        }

        {
            var firstResult = new ConfigDescription(description, null,
                new ConfigurationManagerAttributes { Order = FirstOrder });
            if (RuleLog.IsOn())
            {
                ModLog.Every("ConfigOrder.First:24", LogSeconds, $"ConfigOrder.First: returns {firstResult} (line 24)");
            }

            return firstResult;
        }
    }

    internal static ConfigDescription Last(string description)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ConfigOrder.Last(description={description})");
        }

        {
            var last = new ConfigDescription(description, null,
                new ConfigurationManagerAttributes { Order = LastOrder });
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ConfigOrder.Last: returns {last} (line 30)");
            }

            return last;
        }
    }
}
