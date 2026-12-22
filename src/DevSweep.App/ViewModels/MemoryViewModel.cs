using System.Windows.Input;
using System.Windows.Threading;
using DevSweep.Core.Platform;

namespace DevSweep.App.ViewModels;

public sealed class MemoryViewModel : ObservableObject
{
    private readonly bool _elevated;
    private readonly DispatcherTimer _timer;
    private double _usedPercent;
    private string _usedText = "—";
    private string _availableText = "—";
    private string _totalText = "—";
    private string _resultText = "";
    private bool _isBusy;

    public MemoryViewModel(bool elevated)
    {
        _elevated = elevated;
        CleanCommand = new AsyncRelayCommand(CleanAsync, () => !_isBusy);

        Refresh();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
    }

    public ICommand CleanCommand { get; }

    public bool NeedsAdmin => !_elevated;

    public double UsedPercent
    {
        get => _usedPercent;
        private set
        {
            if (Set(ref _usedPercent, value))
            {
                Raise(nameof(UsedPercentText));
            }
        }
    }

    public string UsedPercentText => $"{_usedPercent:0}% занято";

    public string UsedText
    {
        get => _usedText;
        private set => Set(ref _usedText, value);
    }

    public string AvailableText
    {
        get => _availableText;
        private set => Set(ref _availableText, value);
    }

    public string TotalText
    {
        get => _totalText;
        private set => Set(ref _totalText, value);
    }

    public string ResultText
    {
        get => _resultText;
        private set
        {
            if (Set(ref _resultText, value))
            {
                Raise(nameof(HasResult));
            }
        }
    }

    public bool HasResult => !string.IsNullOrEmpty(_resultText);

    private void Refresh()
    {
        var status = MemoryCleaner.GetStatus();
        if (status is null)
        {
            return;
        }

        UsedPercent = status.UsedPercent;
        UsedText = Fmt.Bytes(status.TotalBytes - status.AvailableBytes);
        AvailableText = Fmt.Bytes(status.AvailableBytes);
        TotalText = Fmt.Bytes(status.TotalBytes);
    }

    private async Task CleanAsync()
    {
        if (!_elevated)
        {
            ResultText = "Нужны права администратора. Запустите приложение от имени администратора.";
            return;
        }

        _isBusy = true;
        try
        {
            var result = await Task.Run(() => MemoryCleaner.Clean(MemoryCleaner.DefaultTargets));
            Refresh();

            if (result.Performed.Count == 0)
            {
                ResultText = "Не удалось очистить память: " + string.Join("; ", result.Errors);
            }
            else if (result.Before is { } before && result.After is { } after)
            {
                ResultText =
                    $"Было занято {Fmt.Bytes(before.TotalBytes - before.AvailableBytes)} → стало {Fmt.Bytes(after.TotalBytes - after.AvailableBytes)}. " +
                    $"Освобождено: {Fmt.Bytes(result.FreedBytes)}";
            }
            else
            {
                ResultText = "Готово.";
            }
        }
        finally
        {
            _isBusy = false;
        }
    }
}
