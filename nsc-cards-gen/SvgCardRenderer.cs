using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;
using Svg.Skia;

namespace SvgPdfGenerator;

public sealed partial class SvgCardRenderer
{
    private static readonly XNamespace SvgNs = "http://www.w3.org/2000/svg";
    private static readonly Regex SkillDicePattern = new(
        @"^(?<label>.*?)(?:\s+(?<dice>d(?:4|6|8|10|12)))?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly HashSet<string> ShapeElementNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "rect", "circle", "ellipse", "path", "polygon", "line", "polyline"
    };

    private readonly IReadOnlyDictionary<string, FieldConfiguration> fields;
    private readonly XElement svgRootTemplate;
    private readonly string? templateGroupId;
    private readonly string? templateViewBox;
    private readonly bool centerContent;
    private readonly bool rotateToPortrait;

    public SvgCardRenderer(
        string svgTemplatePath,
        string? templateGroupId = null,
        string? templateViewBox = null, IReadOnlyDictionary<string, FieldConfiguration>? fields = null,
        IReadOnlyList<string>? variantGroups = null, string? visibleVariant = null, bool printPortrait = false)
    {
        if (string.IsNullOrWhiteSpace(svgTemplatePath))
        {
            throw new ArgumentException("SVG template path must not be empty.", nameof(svgTemplatePath));
        }

        if (!File.Exists(svgTemplatePath))
        {
            throw new FileNotFoundException("SVG template file was not found.", svgTemplatePath);
        }

        XDocument document = XDocument.Load(svgTemplatePath);
        this.svgRootTemplate = document.Root
            ?? throw new InvalidOperationException("SVG root element was not found.");

        this.fields = fields ?? new Dictionary<string, FieldConfiguration>(StringComparer.OrdinalIgnoreCase);
        FieldConfiguration.Validate(this.fields);
        this.templateGroupId = templateGroupId;
        this.templateViewBox = templateViewBox;
        if (variantGroups != null)
        {
            SelectVariant(variantGroups, visibleVariant);
            centerContent = true;
        }

        EnsureTemplateExists();
        if (printPortrait)
        {
            var size = SizePt;
            rotateToPortrait = size.Width > size.Height;
        }
    }

    public byte[] RenderCardAsPng(
        IReadOnlyDictionary<string, string> values,
        int targetWidthPx,
        int targetHeightPx)
    {
        if (values == null)
        {
            throw new ArgumentNullException(nameof(values));
        }

        if (targetWidthPx <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetWidthPx));
        }

        if (targetHeightPx <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(targetHeightPx));
        }

//        Console.WriteLine($"Creating SVG of {(values.TryGetValue("name", out var name) || values.TryGetValue("name_short", out name) ? name : "<unknown>")}");

        string svgContent = BuildFilledSvg(values);
        return RenderSvgToPng(svgContent, targetWidthPx, targetHeightPx, centerContent, rotateToPortrait);
    }

    private void SelectVariant(IReadOnlyList<string> variantGroups, string? visibleVariant)
    {
        string? VariantName(XElement group) => (string?)group.Attribute("data-field") ?? (string?)group.Attribute("id");
        var groups = variantGroups.Select(name =>
            svgRootTemplate.Descendants(SvgNs + "g").SingleOrDefault(group => VariantName(group) == name)
            ?? throw new InvalidOperationException($"SVG-Variantengruppe '{name}' fehlt.")).ToList();
        var selected = groups.SingleOrDefault(group => VariantName(group) == visibleVariant)
            ?? throw new InvalidOperationException($"SVG-Variante '{visibleVariant}' fehlt.");

        // Hide other motif layers, including their common background shapes.
        foreach (var layer in groups.Select(group => group.Parent!).Distinct())
            SetDisplay(layer, ReferenceEquals(layer, selected.Parent));
        foreach (var group in groups)
            SetDisplay(group, ReferenceEquals(group, selected));
    }

    private void EnsureTemplateExists()
    {
        XElement? template = FindTemplateRoot(new XElement(this.svgRootTemplate));
        if (template == null)
        {
            throw new InvalidOperationException(
                this.templateGroupId == null
                    ? "SVG template root was not found."
                    : $"Template group with id='{this.templateGroupId}' was not found.");
        }
    }

    public string BuildFilledSvg(IReadOnlyDictionary<string, string> values)
    {
        XElement svgRootClone = new XElement(this.svgRootTemplate);
        ApplyViewBoxOverride(svgRootClone, this.templateViewBox);

        XElement template = FindTemplateRoot(svgRootClone)
            ?? throw new InvalidOperationException("Template group was not found in SVG clone.");

        FillBoundFields(template, values);
        FillTemplateFields(template, values);

        return svgRootClone.ToString(SaveOptions.DisableFormatting);
    }

    private XElement? FindTemplateRoot(XElement root)
    {
        if (string.IsNullOrWhiteSpace(this.templateGroupId))
        {
            return root;
        }

        return root
            .Descendants(SvgNs + "g")
            .FirstOrDefault(e => string.Equals(
                (string?)e.Attribute("id"),
                this.templateGroupId,
                StringComparison.Ordinal));
    }


    private void FillTemplateFields(
        XElement templateClone,
        IReadOnlyDictionary<string, string> values)
    {
        var elements = templateClone.DescendantsAndSelf()
            .Where(e => e.Attribute("data-field") != null && e.Attribute("data-bind") == null).ToList();
        var prepared = new Dictionary<string, (string Text, List<SkillEntry> Skills, bool Present)>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, rule) in fields)
        {
            string? raw = null;
            bool present = new[] { rule.Source ?? name }.Concat(rule.Aliases)
                .Any(source => values.TryGetValue(source, out raw));
            raw = present ? raw : rule.DefaultValue;
            present |= rule.DefaultValue != null;
            raw ??= string.Empty;
            var mapping = rule.ValueMap.FirstOrDefault(pair => string.Equals(pair.Key, raw, StringComparison.OrdinalIgnoreCase));
            if (mapping.Key != null) raw = mapping.Value;
            var skills = raw.Split(rule.Separators.ToCharArray(), StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(ParseSkillEntry).Where(entry => !string.IsNullOrWhiteSpace(entry.Label)).ToList();
            string display = rule.Type switch
            {
                "skillLabels" => string.Join('\n', skills.Select(entry => entry.Label)),
                "list" => string.Join('\n', raw.Replace("\r\n", "\n").Split(rule.Separators.ToCharArray(), StringSplitOptions.TrimEntries)),
                _ => raw
            };
            if (rule.WrapLength is int length)
                display = string.Join('\n', display.Replace("\r\n", "\n").Split('\n')
                    .SelectMany(line => string.IsNullOrEmpty(line) ? new[] { "" } : SplitTextLength(line, length)));
            prepared[name] = (display, skills, present);
        }

        double LineHeight(string name)
        {
            fields.TryGetValue(name, out var rule);
            var element = elements.FirstOrDefault(e => string.Equals((string?)e.Attribute("data-field"), name, StringComparison.OrdinalIgnoreCase));
            return rule?.LineHeight ?? (element == null ? 7.5 : GetLineHeight(element));
        }

        foreach (var element in elements)
        {
            string name = (string)element.Attribute("data-field")!;
            if (!fields.TryGetValue(name, out var rule))
            {
                if (values.TryGetValue(name, out var value)) ApplyFieldValue(element, value);
                continue;
            }
            var data = prepared[name];
            if (!data.Present) continue;
            double offset = rule.OffsetY;
            foreach (string dependency in rule.OffsetAfter)
                offset += Math.Max(0, CountTextLines(prepared[dependency].Text) - 1) * LineHeight(dependency);
            ApplyVerticalOffset(element, offset);
            if (rule.LineHeight.HasValue) element.SetAttributeValue("data-line-height", FormatNumber(rule.LineHeight.Value));
            switch (rule.Type)
            {
                case "auto": ApplyFieldValue(element, data.Text); break;
                case "text":
                case "list":
                case "skillLabels": ApplyTextValue(element, data.Text); break;
                case "skillDice": ApplySkillDiceIcons(element, data.Skills, LineHeight(rule.LineHeightFrom ?? name)); break;
                case "selection": TryApplyGroupSelection(element, data.Text); break;
                case "visibility":
                    if (!TryParseBooleanLike(data.Text, out bool visible))
                        throw new InvalidOperationException($"Feld '{name}': '{data.Text}' ist kein Wahrheitswert.");
                    element.SetAttributeValue("display", visible ? null : "none");
                    break;
                case "fill": element.SetAttributeValue("fill", data.Text); break;
            }
        }
    }
    private static void ApplyFieldValue(XElement element, string value)
    {
        if (TryApplyGroupSelection(element, value))
        {
            return;
        }

        if (TryApplyVisibility(element, value))
        {
            return;
        }

        if (TryApplyFillColor(element, value))
        {
            return;
        }

        ApplyTextValue(element, value);
    }

    private static bool TryApplyGroupSelection(XElement element, string value)
    {
        List<XElement> directSelectionElements = element
            .Elements()
            .Where(child => child.Attribute("data-field") != null)
            .ToList();

        if (directSelectionElements.Count == 0)
        {
            return false;
        }

        string normalizedValue = NormalizeSelectionValue(value);
        XElement? matchingElement = string.IsNullOrWhiteSpace(normalizedValue)
            ? null
            : directSelectionElements.FirstOrDefault(child =>
                SelectionValuesMatch((string?)child.Attribute("data-field"), normalizedValue));

        foreach (XElement childElement in directSelectionElements)
        {
            bool isMatch = ReferenceEquals(childElement, matchingElement);
            childElement.SetAttributeValue("display", isMatch ? null : "none");
        }

        if (string.Equals(element.Name.LocalName, "g", StringComparison.OrdinalIgnoreCase))
        {
            element.SetAttributeValue("display", matchingElement == null ? "none" : null);
        }

        ApplyDefaultSiblingVisibility(element, matchingElement == null);

        return true;
    }

    private static void ApplyDefaultSiblingVisibility(XElement element, bool isVisible)
    {
        XElement? parent = element.Parent;
        if (parent == null)
        {
            return;
        }

        foreach (XElement sibling in parent.Elements().Where(sibling =>
            !ReferenceEquals(sibling, element)
            && string.Equals(
                (string?)sibling.Attribute("data-field"),
                "default",
                StringComparison.OrdinalIgnoreCase)))
        {
            sibling.SetAttributeValue("display", isVisible ? null : "none");
        }
    }

    private static bool SelectionValuesMatch(string? candidate, string normalizedValue)
    {
        string normalizedCandidate = NormalizeSelectionValue(candidate ?? string.Empty);
        if (string.Equals(normalizedCandidate, normalizedValue, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(
            TrimGermanPluralSuffix(normalizedCandidate),
            TrimGermanPluralSuffix(normalizedValue),
            StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeSelectionValue(string value)
    {
        return value.Trim();
    }

    private static string TrimGermanPluralSuffix(string value)
    {
        return value.EndsWith("en", StringComparison.OrdinalIgnoreCase) && value.Length > 2
            ? value[..^2]
            : value;
    }

    private static bool TryApplyVisibility(XElement element, string value)
    {
        if (!string.Equals(element.Name.LocalName, "g", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!TryParseBooleanLike(value, out bool isVisible))
        {
            return false;
        }

        element.SetAttributeValue("display", isVisible ? null : "none");
        return true;
    }

    private static bool TryApplyFillColor(XElement element, string value)
    {
        if (!ShapeElementNames.Contains(element.Name.LocalName))
        {
            return false;
        }

        if (element.Attribute("fill") == null)
        {
            return false;
        }

        element.SetAttributeValue("fill", value);
        return true;
    }

    private static void ApplyTextValue(XElement element, string value)
    {
        if (!string.Equals(element.Name.LocalName, "text", StringComparison.OrdinalIgnoreCase))
        {
            element.Value = value;
            return;
        }

        List<XElement> existingTspans = element.Elements(SvgNs + "tspan").ToList();
        if (existingTspans.Count > 1 && element.Attribute("data-line-height") == null)
        {
            string[] parts = SplitTextParts(value);

            for (int index = 0; index < existingTspans.Count; index++)
            {
                existingTspans[index].Value = index < parts.Length ? parts[index] : string.Empty;
            }

            if (parts.Length > existingTspans.Count)
            {
                existingTspans[^1].Value = string.Join(", ", parts.Skip(existingTspans.Count - 1));
            }

            return;
        }

        string[] lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        if (lines.Length <= 1)
        {
            element.Value = value;
            return;
        }

        string? textX = (string?)element.Attribute("x");
        string? inheritedX = existingTspans
            .Select(tspan => (string?)tspan.Attribute("x"))
            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
        string? lineX = textX ?? inheritedX;

        double lineHeight = GetLineHeight(element);

        element.Nodes().Remove();

        for (int index = 0; index < lines.Length; index++)
        {
            var tspan = new XElement(SvgNs + "tspan", lines[index]);

            if (!string.IsNullOrWhiteSpace(lineX))
            {
                tspan.SetAttributeValue("x", lineX);
            }

            if (index > 0)
            {
                tspan.SetAttributeValue("dy", $"{lineHeight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}px");
            }

            element.Add(tspan);
        }
    }

    private static int CountTextLines(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return 0;
        }

        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Length;
    }

    private static void ApplyVerticalOffset(XElement element, double offsetY)
    {
        if (offsetY == 0)
        {
            return;
        }

        string offsetTransform = $"translate(0 {FormatNumber(offsetY)})";
        element.SetAttributeValue(
            "transform",
            CombineTransforms((string?)element.Attribute("transform"), offsetTransform));
    }

    private static double GetLineHeight(XElement textElement)
    {
        if (double.TryParse((string?)textElement.Attribute("data-line-height"), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double configuredHeight)) return configuredHeight;
        const double fallbackFontSize = 3.18;
        const double lineHeightFactor = 1.2;

        string? fontSizeText = (string?)textElement.Attribute("font-size");
        if (string.IsNullOrWhiteSpace(fontSizeText))
        {
            return fallbackFontSize * lineHeightFactor;
        }

        string normalized = fontSizeText.Replace("px", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        if (!double.TryParse(
                normalized,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out double fontSize))
        {
            return fallbackFontSize * lineHeightFactor;
        }

        return fontSize * lineHeightFactor;
    }

    private static string[] SplitTextParts(string value)
    {
        return value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split([',', '\n'], StringSplitOptions.TrimEntries);
    }

    private static IEnumerable<string> SplitTextLength(string value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield break;
        }

        if (maxLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLength));
        }

        string remaining = value.Trim();
        while (remaining.Length > maxLength)
        {
            int splitIndex = remaining.LastIndexOf(' ', maxLength);
            if (splitIndex <= 0)
            {
                splitIndex = maxLength;
            }

            string line = remaining[..splitIndex].Trim();
            if (line.Length > 0)
            {
                yield return line;
            }

            remaining = remaining[splitIndex..].TrimStart();
        }

        if (remaining.Length > 0)
        {
            yield return remaining;
        }

    }


    private static void ApplySkillsField(
        XElement? skillsTextElement,       
        string skillsText)
    {
        bool hasSkillsText = !string.IsNullOrEmpty(skillsText);

        if (!hasSkillsText)
        {
            return;
        }

        List<SkillEntry> skillEntries = ParseSkillEntries(skillsText);

        if (skillsTextElement != null)
        {
            string displayText = skillEntries.Count > 0
                ? string.Join('\n', skillEntries.Select(entry => entry.Label))
                : skillsText;

            ApplyTextValue(skillsTextElement, displayText);
        }
    }

    private static List<SkillEntry> ParseSkillEntries(string rawSkillsText)
    {
        return rawSkillsText
            .Split([',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParseSkillEntry)
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Label))
            .ToList();
    }

    private static SkillEntry ParseSkillEntry(string rawEntry)
    {
        Match match = SkillDicePattern.Match(rawEntry.Trim());
        if (!match.Success)
        {
            return new SkillEntry(rawEntry.Trim(), null);
        }

        string label = match.Groups["label"].Value.Trim();
        string? dice = match.Groups["dice"].Success
            ? match.Groups["dice"].Value.ToLowerInvariant()
            : null;

        return new SkillEntry(label, dice);
    }

    private static void ApplySkillDiceIcons(
        XElement skillsDiceElement,
        IReadOnlyList<SkillEntry> skillEntries,
        double lineHeight)
    {
        double localLineHeight = lineHeight / GetTransformScaleY((string?)skillsDiceElement.Attribute("transform"));

        List<XElement> diceTemplates = skillsDiceElement
            .Elements(SvgNs + "g")
            .Where(child => child.Attribute("data-field") != null)
            .ToList();

        var diceTemplatesByField = diceTemplates.ToDictionary(
            child => ((string?)child.Attribute("data-field") ?? string.Empty).ToLowerInvariant(),
            child => child,
            StringComparer.OrdinalIgnoreCase);

        skillsDiceElement.Elements().Remove();
        skillsDiceElement.SetAttributeValue("display", null);

        for (int index = 0; index < skillEntries.Count; index++)
        {
            string? dice = skillEntries[index].Dice;
            if (string.IsNullOrWhiteSpace(dice))
            {
                continue;
            }

            if (!diceTemplatesByField.TryGetValue(dice, out XElement? templateGroup))
            {
                continue;
            }

            XElement clone = new(templateGroup);
            clone.SetAttributeValue("display", null);

            string? existingTransform = (string?)clone.Attribute("transform");
            clone.SetAttributeValue("transform", CombineTransforms(existingTransform, localLineHeight * index));

            skillsDiceElement.Add(clone);
        }
    }

    private static string CombineTransforms(string? existingTransform, double dy)
    {
        if (string.IsNullOrWhiteSpace(existingTransform))
        {
            return $"translate(0 {FormatNumber(dy)})";
        }

        if (TryParseSingleTranslate(existingTransform, out double x, out double y))
        {
            return $"translate({FormatNumber(x)} {FormatNumber(y + dy)})";
        }

        string extraTranslate = $"translate(0 {FormatNumber(dy)})";
        return CombineTransforms(existingTransform, extraTranslate);
    }

    private static bool TryParseSingleTranslate(string transform, out double x, out double y)
    {
        x = 0;
        y = 0;

        Match match = Regex.Match(
            transform.Trim(),
            @"^translate\(\s*(?<x>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)\s*(?:(?:,|\s)\s*(?<y>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?))?\s*\)$",
            RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            return false;
        }

        if (!double.TryParse(match.Groups["x"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x))
        {
            return false;
        }

        return !match.Groups["y"].Success
            || double.TryParse(match.Groups["y"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out y);
    }

    private static double GetTransformScaleY(string? transform)
    {
        if (string.IsNullOrWhiteSpace(transform))
        {
            return 1;
        }

        Match matrix = Regex.Match(
            transform,
            @"matrix\(\s*(?<a>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)\s*(?:,|\s)\s*(?<b>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)\s*(?:,|\s)\s*(?<c>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)\s*(?:,|\s)\s*(?<d>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)",
            RegexOptions.IgnoreCase);

        if (matrix.Success
            && double.TryParse(matrix.Groups["c"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double c)
            && double.TryParse(matrix.Groups["d"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            double scaleY = Math.Sqrt((c * c) + (d * d));
            return scaleY > 0 ? scaleY : 1;
        }

        Match scale = Regex.Match(
            transform,
            @"scale\(\s*(?<x>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?)(?:\s*(?:,|\s)\s*(?<y>[-+]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][-+]?\d+)?))?",
            RegexOptions.IgnoreCase);

        if (scale.Success)
        {
            string value = scale.Groups["y"].Success
                ? scale.Groups["y"].Value
                : scale.Groups["x"].Value;

            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double scaleY) && scaleY != 0)
            {
                return Math.Abs(scaleY);
            }
        }

        return 1;
    }

    private static string CombineTransforms(string? first, string second)
    {
        if (string.IsNullOrWhiteSpace(first))
        {
            return second;
        }

        return $"{first} {second}";
    }

    private static string FormatNumber(double value)
    {
        return value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool TryParseBooleanLike(string value, out bool result)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "1":
            case "true":
            case "yes":
            case "ja":
            case "y":
            case "on":
                result = true;
                return true;
            case "0":
            case "false":
            case "no":
            case "nein":
            case "n":
            case "off":
            case "":
                result = false;
                return true;
            default:
                result = false;
                return false;
        }
    }

    private static void ApplyViewBoxOverride(XElement root, string? templateViewBox)
    {
        if (string.IsNullOrWhiteSpace(templateViewBox))
        {
            return;
        }

        root.SetAttributeValue("viewBox", templateViewBox);

        string[] parts = templateViewBox
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length != 4)
        {
            return;
        }

        root.SetAttributeValue("width", parts[2]);
        root.SetAttributeValue("height", parts[3]);
    }

    private sealed record SkillEntry(string Label, string? Dice);

    private static byte[] RenderSvgToPng(string svgContent, int widthPx, int heightPx, bool centerContent, bool rotateToPortrait)
    {
        var svg = new SKSvg();

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svgContent));
        SKPicture? picture = svg.Load(stream);

        if (picture == null)
        {
            throw new InvalidOperationException("SVG could not be rendered.");
        }

        SKRect bounds = picture.CullRect;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            throw new InvalidOperationException("SVG has invalid bounds.");
        }

        int contentWidth = rotateToPortrait ? heightPx : widthPx;
        int contentHeight = rotateToPortrait ? widthPx : heightPx;
        float scaleX = contentWidth / bounds.Width;
        float scaleY = contentHeight / bounds.Height;
        float scale = Math.Min(scaleX, scaleY);

        using var bitmap = new SKBitmap(widthPx, heightPx);
        using var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.White);
        if (rotateToPortrait)
        {
            canvas.Translate(widthPx, 0);
            canvas.RotateDegrees(90);
        }
        if (centerContent)
            canvas.Translate((contentWidth - bounds.Width * scale) / 2, (contentHeight - bounds.Height * scale) / 2);
        canvas.Scale(scale);
        canvas.Translate(-bounds.Left, -bounds.Top);
        canvas.DrawPicture(picture);
        canvas.Flush();

        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);

        return data.ToArray();
    }
}
