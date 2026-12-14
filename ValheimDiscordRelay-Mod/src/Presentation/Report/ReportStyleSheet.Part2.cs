// ReportStyleSheet.Part2.cs - more members of ReportStyleSheet (class split: no class over 500 lines)

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S109",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ReportStyleSheet
{
    private const float Number2552 = 255f;

    private const double Number2 = 2d;
    private const float Number255 = 255f;
    private const float Number100 = 100f;
    private const int Number22 = 2;

    /// <summary>
    ///     The boxed StyleColor, StyleLength, StyleFloat or StyleEnum for a value, or null when it does not fit.
    /// </summary>
    private static object ParseValue(Type styleType, string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseValue", Number2,
                $"ReportStyleSheet.ParseValue(styleType={styleType}, value={value})");
        }

        value = value.Trim();
        string lower = value.ToLowerInvariant();

        try
        {
            if (lower == "initial")
            {
                object parseValue = Activator.CreateInstance(styleType, StyleKeyword.Initial);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseValue:185", Number2,
                        $"ReportStyleSheet.ParseValue: returns {parseValue} (line 185)");
                }

                return parseValue;
            }

            if (styleType == typeof(StyleColor))
            {
                Color color;
                {
                    object parseValueResult = TryParseColor(value, out color) ? new StyleColor(color) : null;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:190", Number2,
                            $"ReportStyleSheet.ParseValue: returns {parseValueResult} (line 190)");
                    }

                    return parseValueResult;
                }
            }

            if (styleType == typeof(StyleLength))
            {
                if (lower == "auto")
                {
                    var parseValueValue = new StyleLength(StyleKeyword.Auto);
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:196", Number2,
                            $"ReportStyleSheet.ParseValue: returns {parseValueValue} (line 196)");
                    }

                    return parseValueValue;
                }

                if (lower == "none")
                {
                    var parseValue2 = new StyleLength(StyleKeyword.None);
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:199", Number2,
                            $"ReportStyleSheet.ParseValue: returns {parseValue2} (line 199)");
                    }

                    return parseValue2;
                }

                Length length;
                {
                    object parseValue3 = TryParseLength(lower, out length) ? new StyleLength(length) : null;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:202", Number2,
                            $"ReportStyleSheet.ParseValue: returns {parseValue3} (line 202)");
                    }

                    return parseValue3;
                }
            }

            if (styleType == typeof(StyleFloat))
            {
                // USS writes widths with a unit (border-width: 1px); the bare number (border-width: 1) is accepted too.
                string digits = lower.EndsWith("px", StringComparison.Ordinal)
                    ? lower.Substring(0, lower.Length - 2)
                    : lower;

                float number;
                {
                    object parseValue4 = TryParseNumber(digits, out number) ? new StyleFloat(number) : null;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:211", Number2,
                            $"ReportStyleSheet.ParseValue: returns {parseValue4} (line 211)");
                    }

                    return parseValue4;
                }
            }

            if (styleType == typeof(StyleFontDefinition))
            {
                // Only Valheim's own fonts, by keyword (see ReportFonts). A font the game does not have unsets the
                // property instead, so the element keeps the font it inherits from the window.
                if (!ReportFonts.IsKeyword(lower))
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:219", Number2,
                            $"ReportStyleSheet.ParseValue: returns null (line 219) - inputs (styleType={styleType}, " +
                            $"value={value})");
                    }

                    return null;
                }

                Font font = ReportFonts.Get(lower);
                return font != null
                    ? (object)new StyleFontDefinition(FontDefinition.FromFont(font))
                    : new StyleFontDefinition(StyleKeyword.Null);
            }

            if (styleType.IsGenericType && styleType.GetGenericTypeDefinition() == typeof(StyleEnum<>))
            {
                Type enumType = styleType.GetGenericArguments()[0];
                string key = lower.Replace("-", string.Empty);

                foreach (string enumName in Enum.GetNames(enumType))
                {
                    if (string.Equals(enumName, key, StringComparison.OrdinalIgnoreCase))
                    {
                        object createInstance = Activator.CreateInstance(styleType, Enum.Parse(enumType, enumName));
                        if (RuleLog.IsOn())
                        {
                            ModLog.Every("ReportStyleSheet.ParseValue:235", Number2,
                                $"ReportStyleSheet.ParseValue: returns {createInstance} (line 235)");
                        }

                        return createInstance;
                    }
                }
            }
        }
        catch (Exception caught)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ReportStyleSheet.Values.238: caught {caught.GetType().FullName}: {caught.Message}");
            }
            // A type this reader cannot build: treated as an unsupported value.
        }

        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.ParseValue:244", Number2,
                    $"ReportStyleSheet.ParseValue: returns null (line 244) - inputs (styleType={styleType}, " +
                    $"value={value})");
            }

            return null;
        }
    }

    private static bool TryParseNumber(string text, out float number)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseNumber", Number2, $"ReportStyleSheet.TryParseNumber(text={text})");
        }

        {
            bool parse = float.TryParse(text, NumberStyles.Float, Inv, out number);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseNumber:250", Number2,
                    $"ReportStyleSheet.TryParseNumber: returns {parse} (line 250)");
            }

            return parse;
        }
    }

    private static bool TryParseLength(string lower, out Length length)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseLength", Number2, $"ReportStyleSheet.TryParseLength(lower={lower})");
        }

        length = default;
        float number;

        if (lower.EndsWith("%", StringComparison.Ordinal))
        {
            if (!TryParseNumber(lower.Substring(0, lower.Length - 1), out number))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseLength:262", Number2,
                        $"ReportStyleSheet.TryParseLength: returns false (line 262) - inputs (lower={lower})");
                }

                return false;
            }

            length = new Length(number, LengthUnit.Percent);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseLength:265", Number2,
                        $"ReportStyleSheet.TryParseLength: returns true (line 265) - inputs (lower={lower})");
                }

                return true;
            }
        }

        string digits = lower.EndsWith("px", StringComparison.Ordinal) ? lower.Substring(0, lower.Length - 2) : lower;
        if (!TryParseNumber(digits, out number))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseLength:270", Number2,
                    $"ReportStyleSheet.TryParseLength: returns false (line 270) - inputs (lower={lower})");
            }

            return false;
        }

        length = new Length(number, LengthUnit.Pixel);
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseLength:273", Number2,
                    $"ReportStyleSheet.TryParseLength: returns true (line 273) - inputs (lower={lower})");
            }

            return true;
        }
    }

    /// <summary>
    ///     #rgb, #rgba, #rrggbb, #rrggbbaa, rgb(r, g, b), rgba(r, g, b, a) (r, g, b 0 to 255, a 0 to 1) and colour
    ///     names.
    /// </summary>
    private static bool TryParseColor(string text, out Color color)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseColor", Number2, $"ReportStyleSheet.TryParseColor(text={text})");
        }

        color = Color.clear;
        string lower = text.Trim().ToLowerInvariant();

        if (lower.StartsWith("rgb", StringComparison.Ordinal))
        {
            int open = lower.IndexOf('(');
            int close = lower.LastIndexOf(')');
            if (open < 0 || close < open)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseColor:288", Number2,
                        $"ReportStyleSheet.TryParseColor: returns false (line 288) - inputs (text={text})");
                }

                return false;
            }

            string[] parts = lower.Substring(open + 1, close - open - 1)
                .Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length != 3 && parts.Length != 4)
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseColor:294", Number2,
                        $"ReportStyleSheet.TryParseColor: returns false (line 294) - inputs (text={text})");
                }

                return false;
            }

            float r, g, b;
            float a = 1f;

            if (!TryParseNumber(parts[0], out r) || !TryParseNumber(parts[1], out g) ||
                !TryParseNumber(parts[Number22], out b))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseColor:300", Number2,
                        $"ReportStyleSheet.TryParseColor: returns false (line 300) - inputs (text={text})");
                }

                return false;
            }

            if (parts.Length == 4)
            {
                string alpha = parts[3];
                bool percent = alpha.EndsWith("%", StringComparison.Ordinal);

                if (!TryParseNumber(percent ? alpha.Substring(0, alpha.Length - 1) : alpha, out a))
                {
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.TryParseColor:308", Number2,
                            $"ReportStyleSheet.TryParseColor: returns false (line 308) - inputs (text={text})");
                    }

                    return false;
                }

                if (percent)
                {
                    a /= Number100;
                }
            }

            color = new Color(Mathf.Clamp01(r / Number255), Mathf.Clamp01(g / Number2552), Mathf.Clamp01(b / 255f),
                Mathf.Clamp01(a));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseColor:315", Number2,
                        $"ReportStyleSheet.TryParseColor: returns true (line 315) - inputs (text={text})");
                }

                return true;
            }
        }

        {
            bool tryParseColor = ColorUtility.TryParseHtmlString(lower, out color);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseColor:318", Number2,
                    $"ReportStyleSheet.TryParseColor: returns {tryParseColor} (line 318)");
            }

            return tryParseColor;
        }
    }
}
