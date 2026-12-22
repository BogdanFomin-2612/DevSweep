using System.Globalization;

namespace DevSweep.App;

/// <summary>Russian number and size formatting for the interface.</summary>
internal static class Fmt
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly string[] Units = { "Б", "КБ", "МБ", "ГБ", "ТБ" };

    public static (string Value, string Unit) BytesParts(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var text = unit == 0
            ? bytes.ToString("N0", Ru)
            : value.ToString(value >= 100 ? "0" : "0.#", Ru);
        return (text, Units[unit]);
    }

    public static string Bytes(long bytes)
    {
        var (value, unit) = BytesParts(bytes);
        return $"{value} {unit}";
    }

    public static string Files(long count)
    {
        var last = count % 10;
        var lastTwo = count % 100;
        var word = last == 1 && lastTwo != 11
            ? "файл"
            : last is >= 2 and <= 4 && lastTwo is not (>= 12 and <= 14)
                ? "файла"
                : "файлов";
        return $"{count.ToString("N0", Ru)} {word}";
    }

    private static readonly Dictionary<string, string> ProgramTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Chrome",
        ["msedge"] = "Edge",
        ["firefox"] = "Firefox",
        ["brave"] = "Brave",
    };

    /// <summary>Readable names for the programs that block a cleanup rule.</summary>
    public static string Programs(IEnumerable<string> processNames) =>
        string.Join(", ", processNames
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => ProgramTitles.TryGetValue(n, out var title) ? title : n));
}
