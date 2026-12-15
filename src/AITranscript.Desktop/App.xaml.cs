using System.Windows;
using AITranscript.Application;
using AITranscript.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace AITranscript.Desktop;

public partial class App : System.Windows.Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var services = new ServiceCollection();
        var root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AITranscript", "Recordings");
        services.AddSingleton<IAudioDeviceDiscovery, WasapiDeviceDiscovery>();
        services.AddSingleton<IAudioCaptureFactory, WasapiAudioCaptureFactory>();
        services.AddSingleton(new SqliteRecordingStore(root));
        services.AddSingleton<IRecordingStore>(provider => provider.GetRequiredService<SqliteRecordingStore>());
        services.AddSingleton<IRecordingLibrary>(provider => provider.GetRequiredService<SqliteRecordingStore>());
        services.AddSingleton<RecordingController>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<SessionLibraryViewModel>();
        services.AddSingleton<MainWindow>();
        _services = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        MainWindow = _services.GetRequiredService<MainWindow>();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // The window has already awaited capture shutdown before allowing application exit.
        _services?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
