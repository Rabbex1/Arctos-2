using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Arctos.Options;

public sealed record OptionCondition(string Path, object Expected)
{
    public bool Matches(OptionsEdit draft) => OptionDefinition.Same(draft.Get<object>(Path), Expected);
}

public sealed class OptionDefinition
{
    public required string Path { get; init; }
    public required string Label { get; init; }
    public string? Description { get; init; }
    public int Order { get; init; }
    public ImmutableArray<OptionDefinition> Items { get; init; } = [];
    public OptionCondition? EnabledWhen { get; init; }
    public OptionCondition? VisibleWhen { get; init; }
    public string? Editor { get; init; }
    public ImmutableArray<KeyValuePair<string, string>> Choices { get; init; } = [];
    public double? Min { get; init; }
    public double? Max { get; init; }
    public object? Default { get; init; }
    public bool IsGroup => !Items.IsEmpty;

    internal object Read(JsonElement value)
    {
        object? result = Default switch
        {
            int when value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) => number,
            double when value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) => number,
            bool when value.ValueKind is JsonValueKind.True or JsonValueKind.False => value.GetBoolean(),
            string when value.ValueKind == JsonValueKind.String => value.GetString(),
            ImmutableArray<string> when value.ValueKind == JsonValueKind.Array =>
                value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String
                    ? item.GetString()! : throw Error("Expected an array of strings.")).ToImmutableArray(),
            _ => null
        };
        Validate(result);
        return result!;
    }

    internal void Validate(object? value)
    {
        if (value == null || value.GetType() != Default?.GetType())
            throw Error($"Expected {Default?.GetType().Name}.");
        if (value is int or double)
        {
            var number = Convert.ToDouble(value);
            if (!double.IsFinite(number) || number < Min || number > Max)
                throw Error($"Expected a finite number in the range {Min}..{Max}.");
        }
        if (value is string text)
        {
            if (!Choices.IsEmpty && !Choices.Any(pair => pair.Key == text))
                throw Error($"Unknown choice '{text}'.");
            if (Editor == "color" && !Regex.IsMatch(text, @"\A#[0-9a-fA-F]{8}\z"))
                throw Error("Expected #RRGGBBAA.");
            if (Editor == "folder" && text.Length > 0 &&
                (!System.IO.Path.IsPathFullyQualified(text) || text.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0))
                throw Error("Expected an absolute folder path or an empty string.");
        }
        if (value is ImmutableArray<string> list && (list.IsDefault || list.Any(s => s == null)))
            throw Error("Expected an array of strings.");
    }

    internal static bool Same(object left, object right) =>
        left is ImmutableArray<string> a && right is ImmutableArray<string> b ? a.SequenceEqual(b) : left.Equals(right);

    internal InvalidDataException Error(string message) => new($"{Path}: {message}");
}

public sealed class OptionsDefinition
{
    public ImmutableArray<OptionDefinition> Sections { get; }
    public IReadOnlyDictionary<string, OptionDefinition> Fields { get; }

    private OptionsDefinition(ImmutableArray<OptionDefinition> sections)
    {
        Sections = sections;
        var nodes = Flatten(sections).ToArray();
        Fields = nodes.Where(node => !node.IsGroup).ToImmutableDictionary(node => node.Path);
        foreach (var node in nodes)
        {
            foreach (var condition in new[] { node.EnabledWhen, node.VisibleWhen })
            {
                if (condition == null) continue;
                if (!Fields.TryGetValue(condition.Path, out var target))
                    throw node.Error($"Unknown condition path '{condition.Path}'.");
                try { target.Validate(condition.Expected); }
                catch (InvalidDataException ex) { throw node.Error(ex.Message); }
            }
        }
    }

    private static IEnumerable<OptionDefinition> Flatten(IEnumerable<OptionDefinition> items) =>
        items.SelectMany(item => Flatten(item.Items).Prepend(item));

    public static OptionsDefinition Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new OptionsDefinition(ReadItems(document.RootElement, ""));
    }

    private static ImmutableArray<OptionDefinition> ReadItems(JsonElement items, string parent)
    {
        if (items.ValueKind != JsonValueKind.Object || !items.EnumerateObject().Any())
            throw new InvalidDataException($"{parent}items: Expected a nonempty object.");
        var keys = new HashSet<string>();
        var result = new List<OptionDefinition>();
        foreach (var (key, value) in items.EnumerateObject().Select(p => (p.Name, p.Value)))
        {
            var path = parent + key;
            if (string.IsNullOrWhiteSpace(key) || key.Contains('.') || !keys.Add(key))
                throw new InvalidDataException($"{path}: Blank, dotted or duplicate key.");
            try
            {
                var node = ReadNode(key, path, value);
                if (parent.Length == 0 && !node.IsGroup)
                    throw new InvalidDataException("A section requires items.");
                result.Add(node);
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException or InvalidDataException)
            {
                throw new InvalidDataException($"{path}: {ex.Message}", ex);
            }
        }
        return [.. result.OrderBy(node => node.Order)];
    }

    private static OptionDefinition ReadNode(string key, string path, JsonElement value)
    {
        var metadata = value.ValueKind == JsonValueKind.Object;
        var group = metadata && value.TryGetProperty("items", out _);
        var properties = metadata
            ? Properties(value, group ? ["items"] : ["default", "editor", "choices", "min", "max"],
                ["label", "description", "order", "enabledWhen", "visibleWhen"])
            : new Dictionary<string, JsonElement>();

        var editor = properties.TryGetValue("editor", out var hint) ? Text(hint) : null;
        var choices = properties.TryGetValue("choices", out var options) ? ReadChoices(options) : [];
        var initial = group ? null : Scalar(metadata ? Required(properties, "default") : value, editor);
        var node = new OptionDefinition
        {
            Path = path,
            Label = properties.TryGetValue("label", out var label) ? Text(label) : key.SplitCamelCase().FirstCharToUpper(),
            Description = properties.TryGetValue("description", out var description) ? Text(description) : null,
            Order = properties.TryGetValue("order", out var order) ? order.GetInt32() : 0,
            EnabledWhen = Condition(properties, "enabledWhen"),
            VisibleWhen = Condition(properties, "visibleWhen"),
            Items = group ? ReadItems(properties["items"], path + ".") : [],
            Editor = editor,
            Choices = choices,
            Min = properties.TryGetValue("min", out var min) ? min.GetDouble() : null,
            Max = properties.TryGetValue("max", out var max) ? max.GetDouble() : null,
            Default = initial
        };

        if (group) return node;
        if (editor != null && !(initial is string && editor is "color" or "folder" or "font" or "multiline" or "text"
            || initial is double && editor == "double"))
            throw node.Error($"Unknown or incompatible editor '{editor}'.");
        if (!choices.IsEmpty && (initial is not string || editor != null))
            throw node.Error("Choices require a string default and supply their own editor.");
        if (node.Min != null || node.Max != null)
        {
            if (initial is not (int or double) || node.Min > node.Max)
                throw node.Error("Expected numeric bounds with min <= max.");
            foreach (var bound in new[] { node.Min, node.Max }.OfType<double>())
                if (!double.IsFinite(bound) || initial is int && (bound < int.MinValue || bound > int.MaxValue || bound != Math.Truncate(bound)))
                    throw node.Error("Invalid numeric bound.");
        }
        node.Validate(initial);
        return node;
    }

    private static Dictionary<string, JsonElement> Properties(JsonElement value, string[] allowed, string[]? common = null)
    {
        var properties = new Dictionary<string, JsonElement>();
        foreach (var property in value.EnumerateObject())
        {
            if (!allowed.Contains(property.Name) && common?.Contains(property.Name) != true || !properties.TryAdd(property.Name, property.Value))
                throw new InvalidDataException($"Unknown or duplicate property '{property.Name}'.");
        }
        return properties;
    }

    private static JsonElement Required(Dictionary<string, JsonElement> map, string key) =>
        map.TryGetValue(key, out var value) ? value : throw new InvalidDataException($"Missing '{key}'.");

    private static string Text(JsonElement value) =>
        !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : throw new InvalidDataException("Expected nonempty text.");

    private static object Scalar(JsonElement value, string? editor) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => value.GetBoolean(),
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number when editor != "double" && value.TryGetInt32(out var number) => number,
        JsonValueKind.Number => value.GetDouble(),
        JsonValueKind.Array => value.EnumerateArray().Select(item => item.GetString()
            ?? throw new InvalidDataException("Expected strings.")).ToImmutableArray(),
        _ => throw new InvalidDataException("Expected a boolean, number, string or string array.")
    };

    private static OptionCondition? Condition(Dictionary<string, JsonElement> properties, string key)
    {
        if (!properties.TryGetValue(key, out var value)) return null;
        var condition = Properties(value, ["path", "equals"]);
        return new OptionCondition(Text(Required(condition, "path")), Scalar(Required(condition, "equals"), null));
    }

    private static ImmutableArray<KeyValuePair<string, string>> ReadChoices(JsonElement options)
    {
        var choices = new Dictionary<string, string>();
        if (options.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in options.EnumerateArray())
                if (!choices.TryAdd(Text(item), Text(item))) throw new InvalidDataException("Duplicate choice.");
        }
        else
        {
            foreach (var item in options.EnumerateObject())
                if (string.IsNullOrWhiteSpace(item.Name) || !choices.TryAdd(item.Name, Text(item.Value)))
                    throw new InvalidDataException("Empty or duplicate choice ID.");
        }
        if (choices.Count == 0) throw new InvalidDataException("Expected at least one choice.");
        return [.. choices];
    }
}
