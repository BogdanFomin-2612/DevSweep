using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using DevSweep.Core;
using DevSweep.Core.Engine;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

namespace DevSweep.App.ViewModels;

public sealed class HomeViewModel : ObservableObject
{
    private static readonly string[] BrowserProcesses = { "chrome", "msedge", "firefox", "brave" };

    private readonly Func<string, bool> _confirm;
    private readonly bool _elevated;
    private readonly CleanupEngine _engine = new(PathGuard.CreateDefault());

    private bool _isBusy;
    private bool _hasScanned;
    private string _statusText = "Нажмите «Сканировать», чтобы увидеть, что можно очистить.";
    private string _lastCleanText = "Последняя очистка: —";
    private string _infoText = "";

    public HomeViewModel(Func<string, bool> confirm, bool elevated, MemoryViewModel memory)
    {
        _confirm = confirm;
        _elevated = elevated;
        Memory = memory;

        var catalog = RuleCatalog.LoadDefault(elevated ? null : AppPaths.UserRulesDir);
        var rules = RuleCatalog.ForProfile(catalog.Rules, "quick");

        var categories = rules
            .GroupBy(r => r.Group == "Browsers" ? "browsers" : r.Id)
            .Select(g => new CategoryViewModel(g.Key, g.ToList()))
            .OrderBy(c => c.Key switch { "win.user-temp" => 0, "browsers" => 1, _ => 2 });

        foreach (var category in categories)
        {
            category.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(CategoryViewModel.IsEnabled))
                {
                    RaiseTotals();
                }
            };
            Categories.Add(category);
        }

        if (catalog.Errors.Count > 0)
        {
            StatusText = $"Ошибки в правилах очистки: {catalog.Errors.Count}";
        }

        ScanCommand = new AsyncRelayCommand(ScanAsync, () => !IsBusy);
        CleanCommand = new AsyncRelayCommand(CleanAsync, () => !IsBusy);
    }

    public MemoryViewModel Memory { get; }

    public ObservableCollection<CategoryViewModel> Categories { get; } = new();

    public ICommand ScanCommand { get; }

    public ICommand CleanCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set => Set(ref _isBusy, value);
    }

    public bool HasScanned
    {
        get => _hasScanned;
        private set => Set(ref _hasScanned, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public string LastCleanText
    {
        get => _lastCleanText;
        private set => Set(ref _lastCleanText, value);
    }

    public string InfoText
    {
        get => _infoText;
        private set
        {
            if (Set(ref _infoText, value))
            {
                Raise(nameof(HasInfo));
            }
        }
    }

    public bool HasInfo => !string.IsNullOrEmpty(_infoText);

    public string TotalValue => _hasScanned ? Fmt.BytesParts(TotalBytes).Value : "—";

    public string TotalUnit => _hasScanned ? Fmt.BytesParts(TotalBytes).Unit : "";

    public string HeadlineText => _hasScanned ? "можно освободить" : "нажмите «Сканировать»";

    public string ModeGlyph => _elevated ? "\uE73E" : "\uE7BA";

    public string ModeTitle => _elevated ? "Администратор" : "Обычный режим";

    public string ModeHint => _elevated
        ? "Доступна очистка памяти. Файлы в этом режиме не удаляются"
        : "Очистка памяти требует прав администратора";

    private long TotalBytes => Categories.Where(c => c.IsEnabled).Sum(c => c.BytesFound);

    private void RaiseTotals()
    {
        Raise(nameof(TotalValue));
        Raise(nameof(TotalUnit));
        Raise(nameof(HeadlineText));
    }

    private IReadOnlyList<CleanupRule> AllRules() => Categories.SelectMany(c => c.Rules).ToList();

    private CleanupOptions Options(bool dryRun) => new() { DryRun = dryRun, IsElevated = _elevated };

    private void ApplyReport(CleanupReport report)
    {
        foreach (var category in Categories)
        {
            var ids = category.Rules.Select(r => r.Id).ToHashSet();
            category.ApplyResults(report.Results.Where(r => ids.Contains(r.RuleId)));
        }

        HasScanned = true;
        RaiseTotals();
    }

    private static bool BrowserIsRunning() =>
        BrowserProcesses.Any(name => Process.GetProcessesByName(name).Length > 0);

    private async Task ScanAsync()
    {
        IsBusy = true;
        StatusText = "Сканирование…";
        try
        {
            var rules = AllRules();
            var report = await Task.Run(() => _engine.Run(rules, Options(dryRun: true)));
            ApplyReport(report);
            InfoText = _elevated
                ? "Режим администратора: файлы не очищаются. Для очистки файлов запустите приложение без прав администратора."
                : BrowserIsRunning() ? "Браузер открыт. Часть кеша может быть пропущена." : "";
            StatusText = "Сканирование завершено.";
        }
        catch (Exception ex)
        {
            StatusText = "Ошибка сканирования: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task CleanAsync()
    {
        if (!HasScanned)
        {
            await ScanAsync();
        }

        var selected = Categories.Where(c => c.IsEnabled).ToList();
        if (selected.Count == 0)
        {
            StatusText = "Не выбрано ни одной категории.";
            return;
        }

        var total = selected.Sum(c => c.BytesFound);
        if (total == 0)
        {
            StatusText = "Нечего очищать.";
            return;
        }

        var message = $"Будет освобождено около {Fmt.Bytes(total)}.";
        if (selected.Any(c => c.IsIrreversible && c.BytesFound > 0))
        {
            message += "\n\nКорзина будет очищена безвозвратно.";
        }

        message += "\n\nПродолжить?";
        if (!_confirm(message))
        {
            return;
        }

        IsBusy = true;
        StatusText = "Очистка…";
        try
        {
            var rules = selected.SelectMany(c => c.Rules).ToList();
            var report = await Task.Run(() => _engine.Run(rules, Options(dryRun: false)));

            var freed = report.TotalBytesFreed;
            var skipped = report.Results.Sum(r => r.FilesSkipped);
            var browserSkipped = report.Results.Any(r => r.FilesSkipped > 0 && r.Group == "Browsers");

            LastCleanText = $"Последняя очистка: сегодня, {DateTime.Now:HH:mm} • +{Fmt.Bytes(freed)}";
            StatusText = $"Готово. Освобождено {Fmt.Bytes(freed)}.";
            InfoText = skipped == 0
                ? ""
                : (browserSkipped
                    ? "Браузер открыт. Часть кеша пропущена."
                    : "Часть файлов используется другими программами и пропущена.")
                  + $" Пропущено: {Fmt.Files(skipped)}.";

            var rules2 = AllRules();
            var rescan = await Task.Run(() => _engine.Run(rules2, Options(dryRun: true)));
            ApplyReport(rescan);
        }
        catch (Exception ex)
        {
            StatusText = "Ошибка очистки: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
