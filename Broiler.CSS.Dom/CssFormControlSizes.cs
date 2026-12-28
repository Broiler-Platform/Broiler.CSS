using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Broiler.Dom;

namespace Broiler.CSS.Dom;

/// <summary>The approximate sizes of form controls that declare none.</summary>
internal static class CssFormControlSizes
{
    // ---- Form-control approximate sizing -----------------------------------

    internal static void ApplyApproximateFormControlComputedSizes(Dictionary<string, string> computed, DomElement element)
    {
        string tag = CssMarkup.TagLower(element);
        if (tag is not ("input" or "button" or "select" or "textarea" or "progress" or "meter"))
            return;

        string writingMode = computed.GetValueOrDefault("writing-mode") ?? "horizontal-tb";
        bool vertical = CssWritingMode.IsVertical(writingMode);

        double logicalInlineSize = 60;
        double logicalBlockSize = 20;

        switch (tag)
        {
            case "input":
                string type = CssMarkup.Attr(element, "type")?.ToLowerInvariant() ?? "text";
                switch (type)
                {
                    case "hidden":
                        logicalInlineSize = 0;
                        logicalBlockSize = 0;
                        break;
                    case "checkbox":
                    case "radio":
                        logicalInlineSize = 13;
                        logicalBlockSize = 13;
                        break;
                    case "submit":
                    case "button":
                    case "reset":
                        logicalInlineSize = 72;
                        logicalBlockSize = 20;
                        ApplyButtonLikeMultilineSizing(ref logicalBlockSize, CssMarkup.Attr(element, "value"));
                        break;
                    default:
                        logicalInlineSize = 173;
                        logicalBlockSize = 16;
                        break;
                }
                break;
            case "button":
                logicalInlineSize = 72;
                logicalBlockSize = 20;
                ApplyButtonLikeMultilineSizing(ref logicalBlockSize, GetElementRenderedText(element));
                break;
            case "select":
                logicalInlineSize = 60;
                logicalBlockSize = 19;
                ApplySelectListBoxSizing(ref logicalInlineSize, ref logicalBlockSize, element);
                break;
            case "textarea":
                logicalInlineSize = 170;
                logicalBlockSize = 40;
                break;
            case "progress":
            case "meter":
                logicalInlineSize = 120;
                logicalBlockSize = 16;
                break;
        }

        double physicalWidth = vertical ? logicalBlockSize : logicalInlineSize;
        double physicalHeight = vertical ? logicalInlineSize : logicalBlockSize;

        if (!HasExplicitSpecifiedSize(computed.GetValueOrDefault("width")) && physicalWidth > 0)
            computed["width"] = FormatPx(physicalWidth);
        if (!HasExplicitSpecifiedSize(computed.GetValueOrDefault("height")) && physicalHeight > 0)
            computed["height"] = FormatPx(physicalHeight);
    }

    /// <summary>
    /// Whether <see cref="ApplyApproximateFormControlComputedSizes"/> reads <paramref name="attribute"/> of
    /// <paramref name="element"/>. It also reads the text of a button.
    /// </summary>
    internal static bool IsReadForFormControlSize(DomElement element, string attribute) => CssMarkup.TagLower(element) switch
    {
        "input" => CssKeywords.IsKeyword(attribute, "type") || CssKeywords.IsKeyword(attribute, "value"),
        "select" => CssKeywords.IsKeyword(attribute, "multiple") || CssKeywords.IsKeyword(attribute, "size"),
        _ => false,
    };

    private static void ApplyButtonLikeMultilineSizing(ref double logicalBlockSize, string? rawText)
    {
        int lineCount = CountRenderedLines(rawText);
        if (lineCount <= 1)
            return;

        logicalBlockSize = 20 * lineCount;
    }

    private static void ApplySelectListBoxSizing(ref double logicalInlineSize, ref double logicalBlockSize, DomElement element)
    {
        int visibleRows = GetSelectVisibleRowCount(element);
        if (visibleRows <= 1)
            return;

        const double rowBlockSize = 16;
        const double chromeBlockSize = 4;
        logicalInlineSize = Math.Max(logicalInlineSize, 72);
        logicalBlockSize = (visibleRows * rowBlockSize) + chromeBlockSize;
    }

    private static int GetSelectVisibleRowCount(DomElement element)
    {
        bool isMultiple = element.HasAttribute("multiple");
        var rawSize = CssMarkup.Attr(element, "size");
        if (rawSize != null &&
            int.TryParse(rawSize, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSize) &&
            parsedSize > 0)
        {
            return parsedSize;
        }

        return isMultiple ? 4 : 1;
    }

    private static int CountRenderedLines(string? rawText)
    {
        if (string.IsNullOrEmpty(rawText))
            return 1;

        return System.Net.WebUtility.HtmlDecode(rawText)
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Length;
    }

    private static string GetElementRenderedText(DomElement element)
    {
        var builder = new StringBuilder();
        AppendRenderedText(element, builder);
        return builder.ToString();
    }

    private static void AppendRenderedText(DomElement element, StringBuilder builder)
    {
        foreach (var child in element.ChildNodes)
        {
            if (child is DomText text)
            {
                if (!string.IsNullOrEmpty(text.Data))
                    builder.Append(text.Data);
                continue;
            }

            if (child is DomElement childElement)
            {
                if (childElement.LocalName.Equals("br", StringComparison.OrdinalIgnoreCase))
                {
                    builder.Append('\n');
                    continue;
                }

                AppendRenderedText(childElement, builder);
            }
        }
    }

    private static bool HasExplicitSpecifiedSize(string? value)
    {
        value = value?.Trim() ?? string.Empty;
        return value.Length > 0 && !string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatPx(double value) =>
        $"{Math.Round(value).ToString(CultureInfo.InvariantCulture)}px";
}
