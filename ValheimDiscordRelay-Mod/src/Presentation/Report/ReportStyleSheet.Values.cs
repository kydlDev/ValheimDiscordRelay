// ReportStyleSheet.Values.cs - USS name to IStyle property name: background-color to backgroundColor, ...

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using KydlCore.Common;
using UnityEngine.UIElements;
using ValheimDiscordRelay.Core;

namespace ValheimDiscordRelay.Presentation.Report;

internal sealed partial class ReportStyleSheet
{
    private const int MostBoxSides = 4;

    /// <summary>The short names for four sides, and the property of each side (top, right, bottom, left).</summary>
    private static readonly Dictionary<string, string[]> BoxSides = new(StringComparer.Ordinal)
    {
        { "margin", new[] { "marginTop", "marginRight", "marginBottom", "marginLeft" } },
        { "padding", new[] { "paddingTop", "paddingRight", "paddingBottom", "paddingLeft" } },
        {
            "border-width",
            new[] { "borderTopWidth", "borderRightWidth", "borderBottomWidth", "borderLeftWidth" }
        },
        {
            "border-color",
            new[] { "borderTopColor", "borderRightColor", "borderBottomColor", "borderLeftColor" }
        },
        {
            "border-radius",
            new[]
            {
                "borderTopLeftRadius", "borderTopRightRadius", "borderBottomRightRadius", "borderBottomLeftRadius"
            }
        }
    };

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
            ModLog.Every("ReportStyleSheet.MapName", LogSeconds, $"ReportStyleSheet.MapName(cssName={cssName})");
        }

        if (cssName == "-unity-font-style")
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ReportStyleSheet.MapName:37", LogSeconds,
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
                ModLog.Every("ReportStyleSheet.MapName:56", LogSeconds,
                    $"ReportStyleSheet.MapName: returns {toString} (line 56)");
            }

            return toString;
        }
    }

    private bool ParseDeclaration(string name, string value, List<Declaration> output, out string problem)
    {
        string[] sides;
        bool parsed = BoxSides.TryGetValue(name, out sides)
            ? ExpandBox(sides, value, output, out problem)
            : ParseSingle(MapName(name), value, output, out problem);
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseDeclaration", LogSeconds,
                $"ReportStyleSheet.ParseDeclaration: name={name}, value={value}: returns {parsed}");
        }

        return parsed;
    }

    /// <summary>
    ///     The 1 to 4 value shorthand (top right bottom left; for border-radius top-left top-right bottom-right
    ///     bottom-left).
    /// </summary>
    private bool ExpandBox(string[] properties, string value, List<Declaration> output, out string problem)
    {
        List<string> tokens = Tokenize(value);
        bool valid = tokens.Count >= 1 && tokens.Count <= MostBoxSides;
        problem = valid ? null : "expected one to four values.";

        string[] values = valid ? FourValues(tokens) : Array.Empty<string>();
        var parsed = new List<Declaration>();
        for (int i = 0; valid && i < values.Length; i++)
        {
            valid = ParseSingle(properties[i], values[i], parsed, out problem);
        }

        if (valid)
        {
            output.AddRange(parsed);
        }

        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ExpandBox", LogSeconds,
                $"ReportStyleSheet.ExpandBox: value={value}, problem={problem}: returns {valid}");
        }

        return valid;
    }

    /// <summary>One to four values as top, right, bottom and left, like in CSS.</summary>
    private static string[] FourValues(List<string> tokens)
    {
        string top = tokens[0];
        string right = tokens.Count > 1 ? tokens[1] : top;
        string bottom = tokens.Count > 2 ? tokens[2] : top;
        string left = tokens.Count > 3 ? tokens[3] : right;
        string[] values = { top, right, bottom, left };
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.FourValues", LogSeconds,
                $"ReportStyleSheet.FourValues: returns {top} {right} {bottom} {left}");
        }

        return values;
    }

    private bool ParseSingle(string property, string value, List<Declaration> output, out string problem)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ReportStyleSheet.ParseSingle", LogSeconds,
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
                    ModLog.Every("ReportStyleSheet.ParseSingle:123", LogSeconds,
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
                    ModLog.Every("ReportStyleSheet.ParseSingle:130", LogSeconds,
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
                ModLog.Every("ReportStyleSheet.ParseSingle:137", LogSeconds,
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
            ModLog.Every("ReportStyleSheet.Tokenize", LogSeconds, $"ReportStyleSheet.Tokenize(value={value})");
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
                ModLog.Every("ReportStyleSheet.Tokenize:172", LogSeconds,
                    $"ReportStyleSheet.Tokenize: returns {tokenize} (line 172)");
            }

            return tokenize;
        }
    }
}
