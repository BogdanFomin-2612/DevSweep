using System.Windows;
using DevSweep.App.ViewModels;

namespace DevSweep.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new ShellViewModel(Confirm);
        StateChanged += (_, _) => UpdateWindowState();
    }

    private static bool Confirm(string message) =>
        MessageBox.Show(message, "DevSweep", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
        == MessageBoxResult.Yes;

    private void UpdateWindowState()
    {
        var maximized = WindowState == WindowState.Maximized;
        // A window without a system frame overflows the screen edge when maximized.
        RootGrid.Margin = maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
        MaximizeGlyph.Text = maximized ? "\uE923" : "\uE922";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
