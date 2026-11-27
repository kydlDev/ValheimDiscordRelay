using System;
using System.IO;
using ValheimDiscordRelay.Core;
using KydlCore.Common;

namespace ValheimDiscordRelay.Client;

internal static class EmbeddedResource
{
    internal static byte[] Read(string name)
    {
        if (RuleLog.IsOn()) ModLog.Every("EmbeddedResource.Read", 2d, $"EmbeddedResource.Read(name={name})");
        try
        {
            var assembly = typeof(EmbeddedResource).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream(name))
            {
                if (stream == null)
                    { if (RuleLog.IsOn()) ModLog.Every("EmbeddedResource.Read:18", 2d, $"EmbeddedResource.Read: returns null (line 18) - inputs (name={name})"); return null; }

                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    { var returnedAt23 = ms.ToArray(); if (RuleLog.IsOn()) ModLog.Every("EmbeddedResource.Read:23", 2d, $"EmbeddedResource.Read: returns {returnedAt23} (line 23)"); return returnedAt23; }
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn()) RuleLog.Verbose($"EmbeddedResource.27: caught {caught.GetType().FullName}: {caught.Message}");
            { if (RuleLog.IsOn()) ModLog.Every("EmbeddedResource.Read:29", 2d, $"EmbeddedResource.Read: returns null (line 29) - inputs (name={name})"); return null; }
        }
    }
}
