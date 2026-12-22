using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace DevSweep.Core.Rules;

/// <summary>Shape of a rule file as written in YAML (snake_case keys).</summary>
public sealed class RuleFileDto
{
    public List<RuleDto>? Rules { get; set; }
}

public sealed class RuleDto
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Group { get; set; }
    public string? Description { get; set; }
    public string? Type { get; set; }
    public string? Risk { get; set; }
    public bool Admin { get; set; }
    public bool? Enabled { get; set; }
    public List<string>? Paths { get; set; }
    public List<string>? Include { get; set; }
    public int? OlderThanDays { get; set; }
    public string? Command { get; set; }
    public int? TimeoutSec { get; set; }
    public List<string>? BlockingProcesses { get; set; }
    public List<string>? Profiles { get; set; }
}

public sealed class RuleLoadResult
{
    public List<CleanupRule> Rules { get; } = new();
    public List<string> Errors { get; } = new();
}

public static class RuleLoader
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    private static readonly Regex IdPattern = new("^[a-z0-9][a-z0-9._-]*$", RegexOptions.Compiled);
    private static readonly Regex ProcessNamePattern = new("^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.Compiled);

    public static RuleLoadResult LoadDirectory(string directory, RuleSource source)
    {
        var result = new RuleLoadResult();
        if (!Directory.Exists(directory))
        {
            return result;
        }

        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = Directory.EnumerateFiles(directory, "*.*", SearchOption.TopDirectoryOnly)
            .Where(f => f.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase) ||
                        f.EndsWith(".yml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            string yaml;
            try
            {
                yaml = File.ReadAllText(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Errors.Add($"{Path.GetFileName(file)}: cannot read file: {ex.Message}");
                continue;
            }

            var part = LoadYaml(yaml, source, Path.GetFileName(file), seenIds);
            result.Rules.AddRange(part.Rules);
            result.Errors.AddRange(part.Errors);
        }

        return result;
    }

    public static RuleLoadResult LoadYaml(
        string yaml,
        RuleSource source,
        string origin = "<memory>",
        HashSet<string>? seenIds = null)
    {
        var result = new RuleLoadResult();
        seenIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        RuleFileDto? file;
        try
        {
            file = Deserializer.Deserialize<RuleFileDto>(yaml);
        }
        catch (Exception ex)
        {
            result.Errors.Add($"{origin}: invalid YAML: {ex.Message}");
            return result;
        }

        if (file?.Rules is null || file.Rules.Count == 0)
        {
            result.Errors.Add($"{origin}: no 'rules' list found");
            return result;
        }

        for (var i = 0; i < file.Rules.Count; i++)
        {
            var dto = file.Rules[i];
            var label = $"{origin}: rule {(string.IsNullOrWhiteSpace(dto?.Id) ? "#" + (i + 1) : dto!.Id)}";
            if (dto is null)
            {
                result.Errors.Add($"{label}: empty entry");
                continue;
            }

            var errors = new List<string>();
            var rule = Build(dto, source, errors);

            if (rule is not null && !seenIds.Add(rule.Id))
            {
                errors.Add("duplicate rule id");
            }

            if (errors.Count > 0 || rule is null)
            {
                result.Errors.AddRange(errors.Select(e => $"{label}: {e}"));
                continue;
            }

            result.Rules.Add(rule);
        }

        return result;
    }

    private static CleanupRule? Build(RuleDto dto, RuleSource source, List<string> errors)
    {
        var id = dto.Id?.Trim();
        if (string.IsNullOrEmpty(id))
        {
            errors.Add("'id' is required");
        }
        else if (!IdPattern.IsMatch(id))
        {
            errors.Add("'id' may contain only lowercase letters, digits, '.', '_' and '-'");
        }

        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            errors.Add("'name' is required");
        }

        if (!TryParseEnum<RuleType>(dto.Type, out var type))
        {
            errors.Add($"'type' must be one of: {string.Join(", ", Enum.GetNames<RuleType>()).ToLowerInvariant()}");
        }

        var risk = RiskLevel.Low;
        if (dto.Risk is not null && !TryParseEnum(dto.Risk, out risk))
        {
            errors.Add($"'risk' must be one of: {string.Join(", ", Enum.GetNames<RiskLevel>()).ToLowerInvariant()}");
        }

        var paths = (dto.Paths ?? new List<string>()).Select(p => p?.Trim() ?? "").ToList();
        if (type == RuleType.Files && (paths.Count == 0 || paths.Any(string.IsNullOrEmpty)))
        {
            errors.Add("a 'files' rule needs a non-empty 'paths' list without blank entries");
        }

        if (type == RuleType.Command && string.IsNullOrWhiteSpace(dto.Command))
        {
            errors.Add("a 'command' rule needs a non-empty 'command'");
        }

        if (dto.OlderThanDays is < 0)
        {
            errors.Add("'older_than_days' cannot be negative");
        }

        var timeout = dto.TimeoutSec ?? 60;
        if (timeout is < 1 or > 7200)
        {
            errors.Add("'timeout_sec' must be between 1 and 7200");
        }

        var blocking = (dto.BlockingProcesses ?? new List<string>()).Select(n => n?.Trim() ?? "").ToList();
        if (blocking.Any(n => !ProcessNamePattern.IsMatch(n)))
        {
            errors.Add("'blocking_processes' entries may contain only letters, digits, '.', '_' and '-'");
        }

        if (source == RuleSource.User && dto.Admin)
        {
            errors.Add("user rules cannot require administrator rights");
        }

        if (errors.Count > 0 || id is null)
        {
            return null;
        }

        var include = (dto.Include ?? new List<string>()).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (include.Count == 0)
        {
            include.Add("*");
        }

        return new CleanupRule
        {
            Id = id,
            Name = dto.Name!.Trim(),
            Group = string.IsNullOrWhiteSpace(dto.Group) ? "Other" : dto.Group.Trim(),
            Description = dto.Description?.Trim() ?? "",
            Enabled = dto.Enabled ?? true,
            Type = type,
            Risk = risk,
            Admin = dto.Admin,
            Paths = paths,
            Include = include,
            OlderThanDays = dto.OlderThanDays,
            Command = dto.Command?.Trim(),
            TimeoutSec = timeout,
            BlockingProcesses = blocking,
            Profiles = (dto.Profiles ?? new List<string>())
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim().ToLowerInvariant())
                .ToList(),
            Source = source,
        };
    }

    private static bool TryParseEnum<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        return !string.IsNullOrWhiteSpace(value)
               && Enum.TryParse(value.Trim(), ignoreCase: true, out result)
               && Enum.IsDefined(result);
    }
}
