// EmbeddedResource.cs - Embedded Resource

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Reflection;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared;

internal static class EmbeddedResource
{
    private const double Number2 = 2d;

    internal static byte[] Read(string name)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("EmbeddedResource.Read", Number2, $"EmbeddedResource.Read(name={name})");
        }

        try
        {
            Assembly assembly = typeof(EmbeddedResource).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream(name))
            {
                if (stream == null)
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("EmbeddedResource.Read:18", Number2,
                            $"EmbeddedResource.Read: returns null (line 18) - inputs (name={name})");
                    }

                    return null;
                }

                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    {
                        byte[] toArray = ms.ToArray();
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("EmbeddedResource.Read:23", Number2,
                                $"EmbeddedResource.Read: returns {toArray} (line 23)");
                        }

                        return toArray;
                    }
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"EmbeddedResource.27: caught {caught.GetType().FullName}: {caught.Message}");
            }

            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("EmbeddedResource.Read:29", Number2,
                        $"EmbeddedResource.Read: returns null (line 29) - inputs (name={name})");
                }

                return null;
            }
        }
    }
}
