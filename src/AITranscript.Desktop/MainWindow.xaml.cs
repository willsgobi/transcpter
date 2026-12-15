using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace AITranscript.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _closing;
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _timer.Tick += (_, _) => _viewModel.RefreshElapsed();
    }

    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        _timer.Start();
        await _viewModel.RefreshDevicesCommand.ExecuteAsync(null);
    }

    private async void OnClosing(object? sender, CancelEventArgs args)
    {
        if (_allowClose)
            return;
        args.Cancel = true;
        if (_closing)
            return;
        _closing = true;
        IsEnabled = false;
        _timer.Stop();
        await _viewModel.ShutdownAsync();
        _allowClose = true;
        Close();
    }
}
