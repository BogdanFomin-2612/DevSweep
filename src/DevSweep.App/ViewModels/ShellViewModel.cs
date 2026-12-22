using System.Collections.ObjectModel;
using System.Windows.Input;
using DevSweep.Core;

namespace DevSweep.App.ViewModels;

public sealed class NavItemViewModel : ObservableObject
{
    private bool _isSelected;

    public NavItemViewModel(string title, string glyph, object page)
    {
        Title = title;
        Glyph = glyph;
        Page = page;
    }

    public string Title { get; }

    public string Glyph { get; }

    public object Page { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}

public sealed class PlaceholderViewModel
{
    public PlaceholderViewModel(string title) => Title = title;

    public string Title { get; }
}

public sealed class ShellViewModel : ObservableObject
{
    private NavItemViewModel _current;

    public ShellViewModel(Func<string, bool> confirm)
    {
        var elevated = ElevationHelper.IsElevated();
        var memory = new MemoryViewModel(elevated);
        var home = new HomeViewModel(confirm, elevated, memory);

        NavItems = new ObservableCollection<NavItemViewModel>
        {
            new NavItemViewModel("Главная", "\uE80F", home),
            new NavItemViewModel("Память", "\uE950", memory),
            new NavItemViewModel("Расписание", "\uE823", new PlaceholderViewModel("Расписание")),
            new NavItemViewModel("История", "\uE81C", new PlaceholderViewModel("История")),
            new NavItemViewModel("Настройки", "\uE713", new PlaceholderViewModel("Настройки")),
        };

        _current = NavItems[0];
        _current.IsSelected = true;
        SelectCommand = new RelayCommand(Select);
    }

    public ObservableCollection<NavItemViewModel> NavItems { get; }

    public ICommand SelectCommand { get; }

    public object CurrentPage => _current.Page;

    private void Select(object? parameter)
    {
        if (parameter is not NavItemViewModel item || ReferenceEquals(item, _current))
        {
            return;
        }

        _current.IsSelected = false;
        _current = item;
        _current.IsSelected = true;
        Raise(nameof(CurrentPage));
    }
}
