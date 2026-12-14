// RelayProtocol.cs - Relay Protocol

using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using KydlCore.Common;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Shared;

[SuppressMessage("Major Code Smell", "S2302",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class RelayProtocol
{
    private const double Number22 = 2d;

    internal const string RpcName = "ValheimDiscordRelay.Chat.v1";
    internal const string BossDamageRpcName = "ValheimDiscordRelay.BossDamage.v1";
    internal const string BossDeathRpcName = "ValheimDiscordRelay.BossDeath.v1";

    // Client-to-client (routed through the server): the boss owner asks the last attacker to record the boss video, and
    // the attacker answers. See Client/BossVideoRpc.cs.
    internal const string BossVideoRequestRpcName = "ValheimDiscordRelay.BossVideoRequest.v1";
    internal const string BossVideoReplyRpcName = "ValheimDiscordRelay.BossVideoReply.v1";
    internal const int ProtocolVersion = 1;
    internal const int MaxTextChars = 1000;

    internal static bool IsRelayedType(Talker.Type type)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayProtocol.IsRelayedType", Number22, $"RelayProtocol.IsRelayedType(type={type})");
        }

        {
            bool isRelayedType = type == Talker.Type.Normal || type == Talker.Type.Shout;
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayProtocol.IsRelayedType:24", Number22,
                    $"RelayProtocol.IsRelayedType: returns {isRelayedType} (line 24)");
            }

            return isRelayedType;
        }
    }

    internal static string ReadSafeString(ZPackage package, int maxChars)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("RelayProtocol.ReadSafeString", Number22,
                $"RelayProtocol.ReadSafeString(package={package}, maxChars={maxChars})");
        }

        if (package == null)
        {
            throw new ArgumentNullException("package");
        }

        string value = package.ReadString() ?? string.Empty;
        if (value.Length > maxChars)
        {
            value = value.Substring(0, maxChars);
        }

        {
            string readSafeString = value;
            if (RuleLog.IsOn())
            {
                ModLog.Every("RelayProtocol.ReadSafeString:36", Number22,
                    $"RelayProtocol.ReadSafeString: returns {readSafeString} (line 36)");
            }

            return readSafeString;
        }
    }
}

internal sealed class RelayMessage
{
    internal string CharacterKey;
    internal string PlatformId;
    internal string PlayerName;
    internal string Text;
    internal Talker.Type Type;
}

[SuppressMessage("Major Code Smell", "S3994",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal static class DiscordFormatting
{
    private const double Number2 = 2d;

    internal static string BuildContent(RelayMessage message, string shoutAnsi, string normalAnsi, int maxContentChars)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DiscordFormatting.BuildContent", Number2,
                $"DiscordFormatting.BuildContent(message={message}, shoutAnsi={shoutAnsi}, normalAnsi={normalAnsi}, " +
                $"maxContentChars={maxContentChars})");
        }

        string ansi = message.Type == Talker.Type.Shout ? shoutAnsi : normalAnsi;
        if (string.IsNullOrEmpty(ansi))
        {
            ansi = "\u001b[2;36m";
        }

        string text = message.Text ?? string.Empty;
        text = text.Replace("\r\n", "\n").Replace("\r", "\n");

        // A Discord triple-backtick sequence would terminate the ANSI code block.
        text = text.Replace("```", "`\u200b``");

        int overhead = 16 + ansi.Length + 4;
        int allowed = Math.Max(1, maxContentChars - overhead);
        if (text.Length > allowed)
        {
            text = text.Substring(0, allowed - 1) + "…";
        }

        {
            string buildContent = "```ansi\n" + ansi + text + "\u001b[0m\n```";
            if (RuleLog.IsOn())
            {
                ModLog.Every("DiscordFormatting.BuildContent:69", Number2,
                    $"DiscordFormatting.BuildContent: returns {buildContent} (line 69)");
            }

            return buildContent;
        }
    }

    internal static string JsonEscape(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DiscordFormatting.JsonEscape", Number2, $"DiscordFormatting.JsonEscape(value={value})");
        }

        if (value == null)
        {
            string jsonEscape = string.Empty;
            if (RuleLog.IsOn())
            {
                ModLog.Every("DiscordFormatting.JsonEscape:76", Number2,
                    $"DiscordFormatting.JsonEscape: returns {jsonEscape} (line 76)");
            }

            return jsonEscape;
        }

        var sb = new StringBuilder(value.Length + 16);
        foreach (char c in value)
        {
            switch (c)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\b':
                    sb.Append("\\b");
                    break;
                case '\f':
                    sb.Append("\\f");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4"));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        {
            string toString = sb.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("DiscordFormatting.JsonEscape:98", Number2,
                    $"DiscordFormatting.JsonEscape: returns {toString} (line 98)");
            }

            return toString;
        }
    }

    internal static string BuildWebhookJson(string username, string content)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DiscordFormatting.BuildWebhookJson", Number2,
                $"DiscordFormatting.BuildWebhookJson(username={username}, content={content})");
        }

        {
            string buildWebhookJson = BuildWebhookJson(username, content, null);
            if (RuleLog.IsOn())
            {
                ModLog.Every("DiscordFormatting.BuildWebhookJson:104", Number2,
                    $"DiscordFormatting.BuildWebhookJson: returns {buildWebhookJson} (line 104)");
            }

            return buildWebhookJson;
        }
    }

    /// <summary>
    ///     Builds a plain-text webhook payload. An empty/null username is omitted, so Discord shows the name set on the
    ///     webhook itself; an empty/null avatar URL is omitted, so Discord shows the webhook's own icon.
    /// </summary>
    internal static string BuildWebhookJson(string username, string content, string avatarUrl)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("DiscordFormatting.BuildWebhookJson", Number2,
                $"DiscordFormatting.BuildWebhookJson(username={username}, content={content}, avatarUrl={avatarUrl})");
        }

        var sb = new StringBuilder((content == null ? 0 : content.Length) + 128);

        sb.Append('{');

        if (!string.IsNullOrWhiteSpace(username))
        {
            sb.Append("\"username\":\"").Append(JsonEscape(username)).Append("\",");
        }

        if (!string.IsNullOrWhiteSpace(avatarUrl))
        {
            sb.Append("\"avatar_url\":\"").Append(JsonEscape(avatarUrl)).Append("\",");
        }

        sb.Append("\"content\":\"").Append(JsonEscape(content)).Append("\",\"allowed_mentions\":{\"parse\":[]}}");
        {
            string toString = sb.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("DiscordFormatting.BuildWebhookJson:125", Number2,
                    $"DiscordFormatting.BuildWebhookJson: returns {toString} (line 125)");
            }

            return toString;
        }
    }

    /// <summary>
    ///     Builds a webhook payload carrying a single embed. Empty avatar/thumbnail/image URLs are omitted.
    /// </summary>
    internal static string BuildEmbedWebhookJson(
        string username,
        string avatarUrl,
        string title,
        string description,
        string thumbnailUrl,
        string imageUrl)
    {
        var sb = new StringBuilder(512);

        sb.Append("{\"username\":\"").Append(JsonEscape(username)).Append('"');

        if (!string.IsNullOrEmpty(avatarUrl))
        {
            sb.Append(",\"avatar_url\":\"").Append(JsonEscape(avatarUrl)).Append('"');
        }

        sb.Append(",\"allowed_mentions\":{\"parse\":[]},\"embeds\":[{");
        sb.Append("\"title\":\"").Append(JsonEscape(title)).Append('"');
        sb.Append(",\"description\":\"").Append(JsonEscape(description)).Append('"');

        if (!string.IsNullOrEmpty(thumbnailUrl))
        {
            sb.Append(",\"thumbnail\":{\"url\":\"").Append(JsonEscape(thumbnailUrl)).Append("\"}");
        }

        if (!string.IsNullOrEmpty(imageUrl))
        {
            sb.Append(",\"image\":{\"url\":\"").Append(JsonEscape(imageUrl)).Append("\"}");
        }

        sb.Append("}]}");
        return sb.ToString();
    }
}
