using System.Text.Json;
using System.Text.Json.Serialization;
using DevSweep.Core.Engine;

namespace DevSweep.Core;

public static class ReportWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Saves the report as JSON and returns the file path.</summary>
    public static string Save(CleanupReport report, string directory)
    {
        Directory.CreateDirectory(directory);
        var name = $"report-{report.StartedAt.ToLocalTime():yyyyMMdd-HHmmss}.json";
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, JsonSerializer.Serialize(report, JsonOptions));
        return path;
    }
}
