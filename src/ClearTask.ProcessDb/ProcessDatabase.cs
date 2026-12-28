using ClearTask.Core;
using Json.Schema;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ClearTask.ProcessDb;

public sealed class ProcessDatabase : IProcessDatabase
{
    private sealed record Dataset(string Id, string Path, int Priority);
    private sealed record Manifest(string SchemaVersion, string DataVersion, DateOnly UpdatedAt,
        string DefaultLocale, string[] SupportedLocales, string[] AllowedEnvVars, Dataset[] Datasets);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false) }
    };

    private readonly Dictionary<string, List<ProcessRule>> index = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> errors = [];
    public IReadOnlyList<string> Errors => errors.AsReadOnly();
    public int Count { get; private set; }
    public IReadOnlyList<ProcessRule> Find(string executableName) =>
        index.TryGetValue(executableName, out var rules) ? rules.AsReadOnly() : [];

    private static string Read(string root, string relative)
    {
        string path = root;
        foreach (var part in relative.Split('/'))
        {
            if (part.Length == 0 || part is "." or ".." || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid dataset path.");
            path = Path.Combine(path, part);
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Dataset links are not supported.");
        }
        return File.ReadAllText(path, new System.Text.UTF8Encoding(false, true));
    }

    public static ProcessDatabase Load(string root)
    {
        var db = new ProcessDatabase();
        try
        {
            var manifest = JsonSerializer.Deserialize<Manifest>(Read(root, "manifest.json"), Options);
            if (manifest is not { SchemaVersion: "1.0.0", DefaultLocale: "ko", Datasets.Length: > 0,
                    AllowedEnvVars.Length: 6, SupportedLocales.Length: > 0 } ||
                !manifest.SupportedLocales.Contains("ko") || !Version.TryParse(manifest.DataVersion, out _) ||
                manifest.UpdatedAt == default || !PathGlob.Roots.ToHashSet().SetEquals(manifest.AllowedEnvVars) ||
                manifest.Datasets.Any(d => d == null || string.IsNullOrWhiteSpace(d.Id) ||
                    d.Path == null || !d.Path.EndsWith(".json", StringComparison.Ordinal)) ||
                manifest.Datasets.DistinctBy(d => d.Id).Count() != manifest.Datasets.Length ||
                manifest.Datasets.DistinctBy(d => d.Path, StringComparer.OrdinalIgnoreCase).Count() != manifest.Datasets.Length)
                throw new InvalidDataException("Invalid database manifest.");

            var definition = Read(root, "schema.json");
            var schemaNode = JsonNode.Parse(definition);
            if (schemaNode?["$defs"]?["processEntry"] == null ||
                schemaNode["properties"]?["schemaVersion"]?["const"]?.GetValue<string>() != manifest.SchemaVersion)
                throw new InvalidDataException("Unsupported database schema.");
            var schema = JsonSchema.FromText(definition, new BuildOptions { SchemaRegistry = new() });
            var ids = new HashSet<string>();
            foreach (var dataset in manifest.Datasets.OrderBy(d => d.Priority))
            {
                try
                {
                    var json = Read(root, dataset.Path);
                    var node = JsonSerializer.Deserialize<JsonElement>(json, Options);
                    if (!schema.Evaluate(node).IsValid || node.GetProperty("schemaVersion").GetString() != manifest.SchemaVersion)
                        throw new InvalidDataException("Dataset schema validation failed.");
                    var entries = node.GetProperty("entries").Deserialize<ProcessRule[]>(Options)!;
                    var local = new HashSet<string>();
                    foreach (var entry in entries)
                    {
                        var safety = entry.Safety;
                        if (ids.Contains(entry.Id) || !local.Add(entry.Id))
                            throw new InvalidDataException($"Duplicate id: {entry.Id}");
                        if (!entry.Match.PathGlobs.All(PathGlob.Allowed) ||
                            entry.Match.MinWindowsBuild > entry.Match.MaxWindowsBuild ||
                            safety.Level == SafetyLevel.Forbidden && safety.Action != RecommendedAction.None ||
                            safety.Action == RecommendedAction.None && safety.RequiresConfirmation)
                            throw new InvalidDataException($"Invalid rule: {entry.Id}");
                    }

                    // Publish only after the entire dataset passes validation.
                    ids.UnionWith(local);
                    db.Count += entries.Length;
                    foreach (var rule in entries)
                    foreach (var name in rule.Match.ExecutableNames.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!db.index.TryGetValue(name, out var list)) db.index[name] = list = [];
                        list.Add(rule);
                    }
                }
                catch (Exception ex) when (IsDataError(ex))
                {
                    db.errors.Add($"{dataset.Id}: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (IsDataError(ex))
        {
            db.errors.Add($"Database: {ex.Message}");
        }
        return db;
    }

    private static bool IsDataError(Exception error) =>
        error is JsonException or IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or FormatException || error.GetType().Namespace == typeof(JsonSchema).Namespace;
}
