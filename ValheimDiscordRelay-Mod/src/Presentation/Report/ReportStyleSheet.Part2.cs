// ReportStyleSheet.Part2.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

using System;
using System.Globalization;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

internal sealed partial class ReportStyleSheet
{
    private const double LogSeconds = 2d;
    private const float ByteMax = 255f;
    private const float PercentScale = 100f;
    private const int BluePart = 2;
    private const int AlphaIndex = 3;

    /// <summary>
    ///     The boxed StyleColor, StyleLength, StyleFloat or StyleEnum for a value, or null when it does not fit.
    /// </summary>
    private static object ParseValue(Type styleType, string value)
    {
        value = value.Trim();
        string lower = value.ToLowerInvariant();
        object parsed = null;

        try
        {
            parsed = ParseTyped(styleType, value, lower);
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportStyleSheet.Values.238: caught {caught.GetType().FullName}: {caught.Message}");
            }

            // A type this reader cannot build: treated as an unsupported value.
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseValue:244", LogSeconds,
                $"ReportStyleSheet.ParseValue: returns {parsed} (line 244) - inputs (styleType={styleType}, " +
                $"value={value})");
        }

        return parsed;
    }

    private static object ParseTyped(Type styleType, string value, string lower)
    {
        object parsed = null;
        if (lower == "initial")
        {
            parsed = Activator.CreateInstance(styleType, StyleKeyword.Initial);
        }
        else if (styleType == typeof(StyleColor))
        {
            parsed = ParseColorValue(value);
        }
        else if (styleType == typeof(StyleLength))
        {
            parsed = ParseLengthValue(lower);
        }
        else if (styleType == typeof(StyleFloat))
        {
            parsed = ParseFloatValue(lower);
        }
        else if (styleType == typeof(StyleFontDefinition))
        {
            parsed = ParseFontValue(lower);
        }
        else if (styleType.IsGenericType && styleType.GetGenericTypeDefinition() == typeof(StyleEnum<>))
        {
            parsed = ParseEnumValue(styleType, lower);
        }
        else
        {
            // nothing else to do for this case
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseTyped", LogSeconds,
                $"ReportStyleSheet.ParseTyped: returns {parsed} (line 185) - inputs (styleType={styleType}, " +
                $"lower={lower})");
        }

        return parsed;
    }

    private static object ParseColorValue(string value)
    {
        Color color;
        object parsed = TryParseColor(value, out color) ? new StyleColor(color) : null;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseColorValue", LogSeconds,
                $"ReportStyleSheet.ParseColorValue: returns {parsed} (line 190) - inputs (value={value})");
        }

        return parsed;
    }

    private static object ParseLengthValue(string lower)
    {
        object parsed;
        Length length;
        if (lower == "auto")
        {
            parsed = new StyleLength(StyleKeyword.Auto);
        }
        else if (lower == "none")
        {
            parsed = new StyleLength(StyleKeyword.None);
        }
        else
        {
            parsed = TryParseLength(lower, out length) ? new StyleLength(length) : null;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseLengthValue", LogSeconds,
                $"ReportStyleSheet.ParseLengthValue: returns {parsed} (line 196) - inputs (lower={lower})");
        }

        return parsed;
    }

    private static object ParseFloatValue(string lower)
    {
        // USS writes widths with a unit (border-width: 1px); the bare number (border-width: 1) is accepted too.
        string digits = lower.EndsWith("px", StringComparison.Ordinal)
            ? lower.Substring(0, lower.Length - 2)
            : lower;

        float number;
        object parsed = TryParseNumber(digits, out number) ? new StyleFloat(number) : null;
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseFloatValue", LogSeconds,
                $"ReportStyleSheet.ParseFloatValue: returns {parsed} (line 211) - inputs (lower={lower})");
        }

        return parsed;
    }

    /// <summary>
    ///     Only Valheim's own fonts, by keyword (see ReportFonts). A font the game does not have unsets the property
    ///     instead, so the element keeps the font it inherits from the window.
    /// </summary>
    private static object ParseFontValue(string lower)
    {
        object parsed = null;
        if (ReportFonts.IsKeyword(lower))
        {
            Font font = ReportFonts.Get(lower);
            parsed = font != null
                ? (object)new StyleFontDefinition(FontDefinition.FromFont(font))
                : new StyleFontDefinition(StyleKeyword.Null);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseFontValue", LogSeconds,
                $"ReportStyleSheet.ParseFontValue: returns {parsed} (line 219) - inputs (lower={lower})");
        }

        return parsed;
    }

    private static object ParseEnumValue(Type styleType, string lower)
    {
        Type enumType = styleType.GetGenericArguments()[0];
        string key = lower.Replace("-", string.Empty);
        string[] names = Enum.GetNames(enumType);
        object parsed = null;

        for (int i = 0; parsed == null && i < names.Length; i++)
        {
            if (string.Equals(names[i], key, StringComparison.OrdinalIgnoreCase))
            {
                parsed = Activator.CreateInstance(styleType, Enum.Parse(enumType, names[i]));
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseEnumValue", LogSeconds,
                $"ReportStyleSheet.ParseEnumValue: returns {parsed} (line 235) - inputs (lower={lower})");
        }

        return parsed;
    }

    private static bool TryParseNumber(string text, out float number)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseNumber", LogSeconds, $"ReportStyleSheet.TryParseNumber(text={text}" +
                                                                        $")");
        }

        {
            bool parse = float.TryParse(text, NumberStyles.Float, Inv, out number);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseNumber:250", LogSeconds,
                    $"ReportStyleSheet.TryParseNumber: returns {parse} (line 250)");
            }

            return parse;
        }
    }

    private static bool TryParseLength(string lower, out Length length)
    {
        length = default;
        float number;
        bool ok;

        if (lower.EndsWith("%", StringComparison.Ordinal))
        {
            ok = TryParseNumber(lower.Substring(0, lower.Length - 1), out number);
            if (ok)
            {
                length = new Length(number, LengthUnit.Percent);
            }
        }
        else
        {
            string digits = lower.EndsWith("px", StringComparison.Ordinal)
                ? lower.Substring(0, lower.Length - 2)
                : lower;
            ok = TryParseNumber(digits, out number);
            if (ok)
            {
                length = new Length(number, LengthUnit.Pixel);
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseLength:273", LogSeconds,
                $"ReportStyleSheet.TryParseLength: returns {ok} (line 273) - inputs (lower={lower})");
        }

        return ok;
    }

    /// <summary>
    ///     #rgb, #rgba, #rrggbb, #rrggbbaa, rgb(r, g, b), rgba(r, g, b, a) (r, g, b 0 to 255, a 0 to 1) and colour
    ///     names.
    /// </summary>
    private static bool TryParseColor(string text, out Color color)
    {
        string lower = text.Trim().ToLowerInvariant();
        bool ok = lower.StartsWith("rgb", StringComparison.Ordinal)
            ? TryParseRgb(lower, out color)
            : ColorUtility.TryParseHtmlString(lower, out color);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseColor:318", LogSeconds,
                $"ReportStyleSheet.TryParseColor: returns {ok} (line 318) - inputs (text={text})");
        }

        return ok;
    }

    /// <summary>rgb(r, g, b) and rgba(r, g, b, a); the colour stays clear when the text does not fit.</summary>
    private static bool TryParseRgb(string lower, out Color color)
    {
        color = Color.clear;
        float r = 0f;
        float g = 0f;
        float b = 0f;
        float a = 1f;
        string[] parts = RgbParts(lower);

        bool ok = parts.Length > 0 && TryParseNumber(parts[0], out r) && TryParseNumber(parts[1], out g) &&
                  TryParseNumber(parts[BluePart], out b);
        if (ok && parts.Length == 4)
        {
            ok = TryParseAlpha(parts[AlphaIndex], out a);
        }

        if (ok)
        {
            color = new Color(Mathf.Clamp01(r / ByteMax), Mathf.Clamp01(g / ByteMax),
                Mathf.Clamp01(b / ByteMax), Mathf.Clamp01(a));
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseRgb", LogSeconds,
                $"ReportStyleSheet.TryParseRgb: returns {ok} (line 315) - inputs (lower={lower})");
        }

        return ok;
    }

    /// <summary>The 3 or 4 numbers between the brackets; empty when there are no brackets or another count.</summary>
    private static string[] RgbParts(string lower)
    {
        string[] parts = Array.Empty<string>();
        int open = lower.IndexOf('(');
        int close = lower.LastIndexOf(')');
        if (open >= 0 && close >= open)
        {
            string[] split = lower.Substring(open + 1, close - open - 1)
                .Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (split.Length == 3 || split.Length == 4)
            {
                parts = split;
            }
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.RgbParts", LogSeconds,
                $"ReportStyleSheet.RgbParts: returns {parts.Length} parts (line 288) - inputs (lower={lower})");
        }

        return parts;
    }

    /// <summary>The alpha of rgba(...): a number from 0 to 1, or a percentage.</summary>
    private static bool TryParseAlpha(string alpha, out float a)
    {
        bool percent = alpha.EndsWith("%", StringComparison.Ordinal);
        bool ok = TryParseNumber(percent ? alpha.Substring(0, alpha.Length - 1) : alpha, out a);
        if (ok && percent)
        {
            a /= PercentScale;
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseAlpha", LogSeconds,
                $"ReportStyleSheet.TryParseAlpha: returns {ok} (line 308) - inputs (alpha={alpha}, a={a})");
        }

        return ok;
    }
}
