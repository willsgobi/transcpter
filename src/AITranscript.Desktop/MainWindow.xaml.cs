using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace AITranscript.Desktop;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly SessionLibraryViewModel _library;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _closing;
    private bool _allowClose;

    public MainWindow(MainViewModel viewModel, SessionLibraryViewModel library)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _library = library;
        LibraryPanel.DataContext = library;
        DataContext = viewModel;
        _timer.Tick += (_, _) => _viewModel.RefreshElapsed();
    }

    private async void OnLoaded(object sender, RoutedEventArgs args)
    {
        _timer.Start();
        await _library.RefreshCommand.ExecuteAsync(null);
        if (!_library.IsReady)
            MainTabs.SelectedIndex = 1;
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
        _library.Dispose();
        _allowClose = true;
        Close();
    }
}
