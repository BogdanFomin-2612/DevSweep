using DevSweep.Core.Engine;
using DevSweep.Core.Rules;

namespace DevSweep.App.ViewModels;

/// <summary>One row in the list of cleanup categories (may group several rules, e.g. all browsers).</summary>
public sealed class CategoryViewModel : ObservableObject
{
    private bool _isEnabled = true;
    private bool _scanned;
    private long _bytesFound;
    private long _filesFound;
    private string _blockedText = "";

    public CategoryViewModel(string key, IReadOnlyList<CleanupRule> rules)
    {
        Key = key;
        Rules = rules;

        (Name, Glyph) = key switch
        {
            "win.user-temp" => ("Временные файлы", "\uE8B7"),
            "browsers" => ("Кеш браузеров", "\uE774"),
            "win.recycle-bin" => ("Корзина", "\uE74D"),
            _ => (rules[0].Name, "\uE8B7"),
        };

        var risk = rules.Max(r => r.Risk);
        RiskKey = risk.ToString().ToLowerInvariant();
        RiskText = risk switch
        {
            RiskLevel.Low => "Низкий риск",
            RiskLevel.Medium => "Средний риск",
            _ => "Высокий риск",
        };

        IsIrreversible = rules.Any(r => r.Type == RuleType.RecycleBin);
    }

    public string Key { get; }

    public IReadOnlyList<CleanupRule> Rules { get; }

    public string Name { get; }

    public string Glyph { get; }

    public string RiskKey { get; }

    public string RiskText { get; }

    public bool IsIrreversible { get; }

    public bool HasWarning => IsIrreversible;

    public string WarningText => "Удаление необратимо!";

    public long BytesFound => _bytesFound;

    public bool IsEnabled
    {
        get => _isEnabled;
        set => Set(ref _isEnabled, value);
    }

    public string DetailText =>
        _blockedText.Length > 0
            ? _blockedText
            : _scanned ? $"{Fmt.Bytes(_bytesFound)} • {Fmt.Files(_filesFound)}" : "Ещё не сканировалось";

    public void ApplyResults(IEnumerable<RuleResult> results)
    {
        _bytesFound = 0;
        _filesFound = 0;
        var blocked = new List<string>();
        foreach (var result in results)
        {
            _bytesFound += result.BytesFound;
            _filesFound += result.FilesFound;
            blocked.AddRange(result.BlockedBy);
        }

        _blockedText = blocked.Count == 0 ? "" : "Закройте браузер: " + Fmt.Programs(blocked);

        _scanned = true;
        Raise(nameof(DetailText));
        Raise(nameof(BytesFound));
    }
}
