// ReportStyleSheet.Values.cs - USS name to IStyle property name: background-color to backgroundColor, ...

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ReportStyleSheet
{
    private const int Number4 = 4;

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
            ModLog.Every("ReportStyleSheet.MapName", Number2, $"ReportStyleSheet.MapName(cssName={cssName})");
        }

        if (cssName == "-unity-font-style")
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.MapName:37", Number2,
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
                ModLog.Every("ReportStyleSheet.MapName:56", Number2,
                    $"ReportStyleSheet.MapName: returns {toString} (line 56)");
            }

            return toString;
        }
    }

    private bool ParseDeclaration(string name, string value, List<Declaration> output, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseDeclaration", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:65", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:68", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:71", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:74", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:77", Number2,
                        $"ReportStyleSheet.ParseDeclaration: returns {expandBoxValue} (line 77)");
                }

                return expandBoxValue;
            }

            default:
            {
                bool parseSingle = ParseSingle(MapName(name), value, output, out problem);
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ParseDeclaration:80", Number2,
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
            ModLog.Every("ReportStyleSheet.ExpandBox", Number2,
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
                    ModLog.Every("ReportStyleSheet.ExpandBox:94", Number2,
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
        for (int i = 0; i < Number4; i++)
        {
            if (!ParseSingle(properties[i], values[i], parsed, out problem))
            {
                if (RuleLog.IsOn())
                {
                    ModLog.Every("ReportStyleSheet.ExpandBox:107", Number2,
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
                ModLog.Every("ReportStyleSheet.ExpandBox:111", Number2,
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
            ModLog.Every("ReportStyleSheet.ParseSingle", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseSingle:123", Number2,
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
                    ModLog.Every("ReportStyleSheet.ParseSingle:130", Number2,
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
                ModLog.Every("ReportStyleSheet.ParseSingle:137", Number2,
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
            ModLog.Every("ReportStyleSheet.Tokenize", Number2, $"ReportStyleSheet.Tokenize(value={value})");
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
            else
            {
                // nothing else to do for this case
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
                ModLog.Every("ReportStyleSheet.Tokenize:172", Number2,
                    $"ReportStyleSheet.Tokenize: returns {tokenize} (line 172)");
            }

            return tokenize;
        }
    }
}
