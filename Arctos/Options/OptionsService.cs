using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Arctos.Options;

public sealed class OptionsSnapshot
{
    public ImmutableDictionary<string, object> Values { get; }

    internal OptionsSnapshot(IEnumerable<KeyValuePair<string, object>> values) =>
        Values = values.ToImmutableDictionary(StringComparer.Ordinal);

    public T Get<T>(string path) => (T)Values[path];
}

public sealed record SettingsChangedMessage(OptionsSnapshot Current, ImmutableArray<string> ChangedPaths);

public interface IOptionsService
{
    OptionsDefinition Definition { get; }
    OptionsSnapshot Current { get; }
    IReadOnlyList<string> Diagnostics { get; }
    OptionsEdit BeginEdit();
}

public sealed class OptionsEdit
{
    private readonly OptionsService _service;
    private OptionsSnapshot _baseline;
    private readonly Dictionary<string, object> _values;

    internal OptionsEdit(OptionsService service)
    {
        _service = service;
        _baseline = service.Current;
        _values = new(_baseline.Values);
    }

    public OptionsSnapshot Snapshot => new(_values);
    public T Get<T>(string path) => (T)_values[path];

    public void Set(string path, object value)
    {
        if (value is IEnumerable<string> list) value = list.ToImmutableArray();
        _service.Definition.Fields[path].Validate(value);
        _values[path] = value;
    }

    public void RestoreDefaults(string? path = null)
    {
        var found = false;
        foreach (var (key, field) in _service.Definition.Fields)
        {
            if (path == null || key == path || key.StartsWith(path + ".", StringComparison.Ordinal))
            {
                _values[key] = field.Default!;
                found = true;
            }
        }
        if (!found) throw new KeyNotFoundException(path);
    }

    public void Apply() => _baseline = _service.Commit(_baseline, Snapshot);
}

public sealed class OptionsService : IOptionsService
{
    private readonly string _file;
    private readonly IMessenger _messenger;
    private readonly List<string> _diagnostics = [];
    private readonly object _gate = new();
    private volatile OptionsSnapshot _current;
    private bool _preserveCorruptFile;
    private bool _publishing;

    public OptionsDefinition Definition { get; }
    public OptionsSnapshot Current => _current;
    public IReadOnlyList<string> Diagnostics => _diagnostics.AsReadOnly();
    public OptionsEdit BeginEdit() => new(this);

    public OptionsService(string applicationId, IMessenger messenger, string? baseDirectory = null, string? localAppData = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationId);
        if (applicationId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || applicationId is "." or ".."
            || applicationId.EndsWith('.') || applicationId.Trim() != applicationId)
            throw new ArgumentException("Use a stable application folder name.", nameof(applicationId));

        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        var defaults = Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "settings.defaults.json");
        _file = Path.Combine(localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            applicationId, "settings.json");
        try { Definition = OptionsDefinition.Parse(File.ReadAllText(defaults)); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"{defaults}: {ex.Message}", ex);
        }

        var values = Definition.Fields.ToDictionary(pair => pair.Key, pair => pair.Value.Default!);
        try
        {
            using var stream = File.OpenRead(_file);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("Expected an object at the root.");
            LoadOverrides(document.RootElement, Definition.Sections, values, "");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _diagnostics.Add($"{_file}: {ex.Message}");
            _preserveCorruptFile = true;
        }

        _current = new OptionsSnapshot(values);
    }

    private void LoadOverrides(JsonElement parent, ImmutableArray<OptionDefinition> children,
        Dictionary<string, object> values, string prefix)
    {
        foreach (var entries in parent.EnumerateObject().GroupBy(p => p.Name))
        {
            var path = prefix + entries.Key;
            var node = children.FirstOrDefault(child => child.Path == path);
            if (node == null || entries.Count() != 1)
            {
                _diagnostics.Add($"{path}: Unknown or duplicate override.");
                continue;
            }
            var value = entries.First().Value;
            if (node.IsGroup)
            {
                if (value.ValueKind == JsonValueKind.Object)
                    LoadOverrides(value, node.Items, values, path + ".");
                else
                    _diagnostics.Add($"{path}: Expected an object.");
                continue;
            }
            try { values[path] = node.Read(value); }
            catch (InvalidDataException ex) { _diagnostics.Add(ex.Message); }
        }
    }

    internal OptionsSnapshot Commit(OptionsSnapshot baseline, OptionsSnapshot proposed)
    {
        lock (_gate)
        {
            if (_publishing || baseline != _current)
                throw new InvalidOperationException("Options changed during editing. Reopen the dialog.");

            var changed = ImmutableArray.CreateBuilder<string>();
            var overrides = new JsonObject();
            foreach (var (path, field) in Definition.Fields)
            {
                var value = proposed.Values[path];
                field.Validate(value);
                if (!OptionDefinition.Same(value, baseline.Values[path])) changed.Add(path);
                if (OptionDefinition.Same(value, field.Default!)) continue;

                var parts = path.Split('.');
                var parent = overrides;
                foreach (var part in parts[..^1])
                    parent = (JsonObject)(parent[part] ??= new JsonObject());
                parent[parts[^1]] = JsonSerializer.SerializeToNode(value);
            }

            if (changed.Count == 0) return baseline;
            Save(overrides);
            _current = proposed;
            _publishing = true;
            try { _messenger.Send(new SettingsChangedMessage(proposed, changed.ToImmutable())); }
            finally { _publishing = false; }
            return proposed;
        }
    }

    private void Save(JsonObject overrides)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        var temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, overrides, new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }

            if (_preserveCorruptFile)
                File.Copy(_file, _file + "." + Guid.NewGuid().ToString("N") + ".bak");
            File.Move(temporary, _file, overwrite: true);
            _preserveCorruptFile = false;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

public static class OptionsServiceCollectionExtensions
{
    public static IServiceCollection AddArctosOptions(this IServiceCollection services, string applicationId,
        string? baseDirectory = null, string? localAppData = null)
    {
        return services.AddSingleton<IOptionsService>(provider =>
            new OptionsService(applicationId, provider.GetRequiredService<IMessenger>(), baseDirectory, localAppData));
    }
}
