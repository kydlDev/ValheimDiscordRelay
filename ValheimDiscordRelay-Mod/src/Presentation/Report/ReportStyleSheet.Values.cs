using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using KydlCore.Common;
using UnityEngine;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

internal sealed partial class ReportStyleSheet
{
    // ---------------------------------------------------------------- values

    private static Dictionary<string, PropertyInfo> BuildPropertyTable()
    {
        var table = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);

        foreach (PropertyInfo property in typeof(IStyle).GetProperties())
        {
            if (property.CanRead && property.CanWrite)
            {
                table[property.Name] = property;
            }
        }

        {
            Dictionary<string, PropertyInfo> buildPropertyTable = table;
            if (RuleLog.IsOn())
            {
                ModLog.Verbose($"ReportStyleSheet.BuildPropertyTable: returns {buildPropertyTable} (line 29)");
            }

            return buildPropertyTable;
        }
    }

    /// <summary>
    ///     USS name to IStyle property name: background-color to backgroundColor, -unity-text-align to unityTextAlign.
    /// </summary>
    private static string MapName(string cssName)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.MapName", 2d, $"ReportStyleSheet.MapName(cssName={cssName})");
        }

        if (cssName == "-unity-font-style")
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.MapName:37", 2d,
                    $"ReportStyleSheet.MapName: returns \"unityFontStyleAndWeight\" (line 37) - inputs " +
                    $"(cssName={cssName})");
            }

            return "unityFontStyleAndWeight";
        }

        string name = cssName.TrimStart('-');
        var builder = new StringBuilder(name.Length);
        bool upper = false;

        foreach (char c in name)
        {
            if (c == '-')
            {
                upper = true;
            }
            else
            {
                builder.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }
        }

        {
            string toString = builder.ToString();
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.MapName:56", 2d,
                    $"ReportStyleSheet.MapName: returns {toString} (line 56)");
            }

            return toString;
        }
    }

    private bool ParseDeclaration(string name, string value, List<Declaration> output, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseDeclaration", 2d,
                $"ReportStyleSheet.ParseDeclaration(name={name}, value={value}, output={output})");
        }

        switch (name)
        {
            case "margin":
            {
                bool expandBox = ExpandBox(new[] { "marginTop", "marginRight", "marginBottom", "marginLeft" }, value,
                    output, out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:65", 2d,
                        $"ReportStyleSheet.ParseDeclaration: returns {expandBox} (line 65)");
                }

                return expandBox;
            }

            case "padding":
            {
                bool parseDeclaration =
                    ExpandBox(new[] { "paddingTop", "paddingRight", "paddingBottom", "paddingLeft" }, value, output,
                        out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:68", 2d,
                        $"ReportStyleSheet.ParseDeclaration: returns {parseDeclaration} (line 68)");
                }

                return parseDeclaration;
            }

            case "border-width":
            {
                bool parseDeclarationResult =
                    ExpandBox(new[] { "borderTopWidth", "borderRightWidth", "borderBottomWidth", "borderLeftWidth" },
                        value, output, out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:71", 2d,
                        $"ReportStyleSheet.ParseDeclaration: returns {parseDeclarationResult} (line 71)");
                }

                return parseDeclarationResult;
            }

            case "border-color":
            {
                bool expandBoxResult =
                    ExpandBox(new[] { "borderTopColor", "borderRightColor", "borderBottomColor", "borderLeftColor" },
                        value, output, out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:74", 2d,
                        $"ReportStyleSheet.ParseDeclaration: returns {expandBoxResult} (line 74)");
                }

                return expandBoxResult;
            }

            case "border-radius":
            {
                bool expandBoxValue =
                    ExpandBox(
                        new[]
                        {
                            "borderTopLeftRadius", "borderTopRightRadius", "borderBottomRightRadius",
                            "borderBottomLeftRadius"
                        }, value, output, out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:77", 2d,
                        $"ReportStyleSheet.ParseDeclaration: returns {expandBoxValue} (line 77)");
                }

                return expandBoxValue;
            }

            default:
            {
                bool parseSingle = ParseSingle(MapName(name), value, output, out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:80", 2d,
                        $"ReportStyleSheet.ParseDeclaration: returns {parseSingle} (line 80)");
                }

                return parseSingle;
            }
        }
    }

    /// <summary>
    ///     The 1 to 4 value shorthand (top right bottom left; for border-radius top-left top-right bottom-right
    ///     bottom-left).
    /// </summary>
    private bool ExpandBox(string[] properties, string value, List<Declaration> output, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ExpandBox", 2d,
                $"ReportStyleSheet.ExpandBox(properties={properties}, value={value}, output={output})");
        }

        List<string> tokens = Tokenize(value);
        problem = null;

        if (tokens.Count < 1 || tokens.Count > 4)
        {
            problem = "expected one to four values.";
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ExpandBox:94", 2d,
                        $"ReportStyleSheet.ExpandBox: returns false (line 94) - inputs (properties={properties}, " +
                        $"value={value}, output={output})");
                }

                return false;
            }
        }

        string top = tokens[0];
        string right = tokens.Count > 1 ? tokens[1] : top;
        string bottom = tokens.Count > 2 ? tokens[2] : top;
        string left = tokens.Count > 3 ? tokens[3] : right;
        string[] values = { top, right, bottom, left };

        var parsed = new List<Declaration>();
        for (int i = 0; i < 4; i++)
        {
            if (!ParseSingle(properties[i], values[i], parsed, out problem))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ExpandBox:107", 2d,
                        $"ReportStyleSheet.ExpandBox: returns false (line 107) - inputs (properties={properties}, " +
                        $"value={value}, output={output})");
                }

                return false;
            }
        }

        output.AddRange(parsed);
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.ExpandBox:111", 2d,
                    $"ReportStyleSheet.ExpandBox: returns true (line 111) - inputs (properties={properties}, " +
                    $"value={value}, output={output})");
            }

            return true;
        }
    }

    private bool ParseSingle(string property, string value, List<Declaration> output, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseSingle", 2d,
                $"ReportStyleSheet.ParseSingle(property={property}, value={value}, output={output})");
        }

        problem = null;

        PropertyInfo info;
        if (!StyleProperties.TryGetValue(property, out info))
        {
            problem = "unknown property.";
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseSingle:123", 2d,
                        $"ReportStyleSheet.ParseSingle: returns false (line 123) - inputs (property={property}, " +
                        $"value={value}, output={output})");
                }

                return false;
            }
        }

        object parsed = ParseValue(info.PropertyType, value);
        if (parsed == null)
        {
            problem = "the value is not valid for this property.";
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseSingle:130", 2d,
                        $"ReportStyleSheet.ParseSingle: returns false (line 130) - inputs (property={property}, " +
                        $"value={value}, output={output})");
                }

                return false;
            }
        }

        var declaration = new Declaration();
        declaration.Property = property;
        declaration.Value = parsed;
        output.Add(declaration);
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.ParseSingle:137", 2d,
                    $"ReportStyleSheet.ParseSingle: returns true (line 137) - inputs (property={property}, " +
                    $"value={value}, output={output})");
            }

            return true;
        }
    }

    /// <summary>Splits on spaces that are not inside parentheses (so rgba(1, 2, 3, 4) stays one token).</summary>
    private static List<string> Tokenize(string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.Tokenize", 2d, $"ReportStyleSheet.Tokenize(value={value})");
        }

        var tokens = new List<string>();
        var current = new StringBuilder();
        int depth = 0;

        foreach (char c in value)
        {
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
            }

            if (char.IsWhiteSpace(c) && depth <= 0)
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Length = 0;
                }
            }
            else
            {
                current.Append(c);
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        {
            List<string> tokenize = tokens;
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.Tokenize:172", 2d,
                    $"ReportStyleSheet.Tokenize: returns {tokenize} (line 172)");
            }

            return tokenize;
        }
    }

    /// <summary>
    ///     The boxed StyleColor, StyleLength, StyleFloat or StyleEnum for a value, or null when it does not fit.
    /// </summary>
    private static object ParseValue(Type styleType, string value)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseValue", 2d,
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
                    ModLog.Every("ReportStyleSheet.ParseValue:185", 2d,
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
                        ModLog.Every("ReportStyleSheet.ParseValue:190", 2d,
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
                        ModLog.Every("ReportStyleSheet.ParseValue:196", 2d,
                            $"ReportStyleSheet.ParseValue: returns {parseValueValue} (line 196)");
                    }

                    return parseValueValue;
                }

                if (lower == "none")
                {
                    var parseValue2 = new StyleLength(StyleKeyword.None);
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:199", 2d,
                            $"ReportStyleSheet.ParseValue: returns {parseValue2} (line 199)");
                    }

                    return parseValue2;
                }

                Length length;
                {
                    object parseValue3 = TryParseLength(lower, out length) ? new StyleLength(length) : null;
                    if (RuleLog.IsOn())
                    {
                        ModLog.Every("ReportStyleSheet.ParseValue:202", 2d,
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
                        ModLog.Every("ReportStyleSheet.ParseValue:211", 2d,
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
                        ModLog.Every("ReportStyleSheet.ParseValue:219", 2d,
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
                            ModLog.Every("ReportStyleSheet.ParseValue:235", 2d,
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
                ModLog.Every("ReportStyleSheet.ParseValue:244", 2d,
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
            ModLog.Every("ReportStyleSheet.TryParseNumber", 2d, $"ReportStyleSheet.TryParseNumber(text={text})");
        }

        {
            bool parse = float.TryParse(text, NumberStyles.Float, Inv, out number);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseNumber:250", 2d,
                    $"ReportStyleSheet.TryParseNumber: returns {parse} (line 250)");
            }

            return parse;
        }
    }

    private static bool TryParseLength(string lower, out Length length)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.TryParseLength", 2d, $"ReportStyleSheet.TryParseLength(lower={lower})");
        }

        length = default;
        float number;

        if (lower.EndsWith("%", StringComparison.Ordinal))
        {
            if (!TryParseNumber(lower.Substring(0, lower.Length - 1), out number))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseLength:262", 2d,
                        $"ReportStyleSheet.TryParseLength: returns false (line 262) - inputs (lower={lower})");
                }

                return false;
            }

            length = new Length(number, LengthUnit.Percent);
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseLength:265", 2d,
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
                ModLog.Every("ReportStyleSheet.TryParseLength:270", 2d,
                    $"ReportStyleSheet.TryParseLength: returns false (line 270) - inputs (lower={lower})");
            }

            return false;
        }

        length = new Length(number, LengthUnit.Pixel);
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseLength:273", 2d,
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
            ModLog.Every("ReportStyleSheet.TryParseColor", 2d, $"ReportStyleSheet.TryParseColor(text={text})");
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
                    ModLog.Every("ReportStyleSheet.TryParseColor:288", 2d,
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
                    ModLog.Every("ReportStyleSheet.TryParseColor:294", 2d,
                        $"ReportStyleSheet.TryParseColor: returns false (line 294) - inputs (text={text})");
                }

                return false;
            }

            float r, g, b;
            float a = 1f;

            if (!TryParseNumber(parts[0], out r) || !TryParseNumber(parts[1], out g) ||
                !TryParseNumber(parts[2], out b))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseColor:300", 2d,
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
                        ModLog.Every("ReportStyleSheet.TryParseColor:308", 2d,
                            $"ReportStyleSheet.TryParseColor: returns false (line 308) - inputs (text={text})");
                    }

                    return false;
                }

                if (percent)
                {
                    a /= 100f;
                }
            }

            color = new Color(Mathf.Clamp01(r / 255f), Mathf.Clamp01(g / 255f), Mathf.Clamp01(b / 255f),
                Mathf.Clamp01(a));
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.TryParseColor:315", 2d,
                        $"ReportStyleSheet.TryParseColor: returns true (line 315) - inputs (text={text})");
                }

                return true;
            }
        }

        {
            bool tryParseColor = ColorUtility.TryParseHtmlString(lower, out color);
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.TryParseColor:318", 2d,
                    $"ReportStyleSheet.TryParseColor: returns {tryParseColor} (line 318)");
            }

            return tryParseColor;
        }
    }
}
