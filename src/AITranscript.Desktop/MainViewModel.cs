using System.Collections.ObjectModel;
using System.Globalization;
using AITranscript.Application;
using AITranscript.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AITranscript.Desktop;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly IAudioDeviceDiscovery _discovery;
    private readonly RecordingController _controller;
    private readonly SynchronizationContext _context;
    private AudioDevice? _selectedMicrophone;
    private AudioDevice? _selectedSystemAudio;
    private bool _isBusy;
    private bool _disposed;
    private string? _error;

    public MainViewModel(IAudioDeviceDiscovery discovery, RecordingController controller)
    {
        _discovery = discovery;
        _controller = controller;
        _context = SynchronizationContext.Current ?? new SynchronizationContext();
        RefreshDevicesCommand = new AsyncRelayCommand(() => RunAsync(RefreshDevicesAsync), () => CanSelectDevices);
        StartCommand = new AsyncRelayCommand(() => RunAsync(() =>
            _controller.StartAsync(SelectedMicrophone!.Id, SelectedSystemAudio!.Id)), CanStart);
        PauseCommand = new AsyncRelayCommand(() => RunAsync(_controller.PauseAsync),
            () => !IsBusy && State == RecordingState.Recording);
        ResumeCommand = new AsyncRelayCommand(() => RunAsync(_controller.ResumeAsync),
            () => !IsBusy && State == RecordingState.Paused);
        StopCommand = new AsyncRelayCommand(() => RunAsync(_controller.StopAsync),
            () => !IsBusy && State is RecordingState.Recording or RecordingState.Paused);
        _controller.StateChanged += OnStateChanged;
    }

    public ObservableCollection<AudioDevice> Microphones { get; } = [];
    public ObservableCollection<AudioDevice> SystemAudioDevices { get; } = [];
    public IAsyncRelayCommand RefreshDevicesCommand { get; }
    public IAsyncRelayCommand StartCommand { get; }
    public IAsyncRelayCommand PauseCommand { get; }
    public IAsyncRelayCommand ResumeCommand { get; }
    public IAsyncRelayCommand StopCommand { get; }

    public AudioDevice? SelectedMicrophone
    {
        get => _selectedMicrophone;
        set { if (SetProperty(ref _selectedMicrophone, value)) StartCommand.NotifyCanExecuteChanged(); }
    }

    public AudioDevice? SelectedSystemAudio
    {
        get => _selectedSystemAudio;
        set { if (SetProperty(ref _selectedSystemAudio, value)) StartCommand.NotifyCanExecuteChanged(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { if (SetProperty(ref _isBusy, value)) RefreshState(); }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(Error);
    public RecordingState State => _controller.State;
    public bool CanSelectDevices => !IsBusy && State is RecordingState.Idle or RecordingState.Faulted;
    public string SessionDirectory => _controller.SessionDirectory ?? "Os arquivos aparecerão aqui após iniciar a gravação.";
    public string StatusText => IsBusy ? "Processando…" : State switch
    {
        RecordingState.Recording => "Gravando",
        RecordingState.Paused => "Pausado · captura desligada",
        RecordingState.Faulted => "Gravação interrompida",
        _ => "Pronto para gravar"
    };

    public string ElapsedText
    {
        get
        {
            var now = DateTimeOffset.UtcNow;
            var elapsed = TimeSpan.FromTicks(_controller.Session?.Segments.Sum(segment =>
                Math.Max(0, ((segment.StoppedAt ?? now) - segment.StartedAt).Ticks)) ?? 0);
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}",
                (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);
        }
    }

    public void RefreshElapsed() => OnPropertyChanged(nameof(ElapsedText));

    private bool CanStart() => CanSelectDevices && SelectedMicrophone is not null && SelectedSystemAudio is not null;

    private async Task RefreshDevicesAsync()
    {
        var devices = await _discovery.DiscoverAsync();
        var microphoneId = SelectedMicrophone?.Id;
        var systemId = SelectedSystemAudio?.Id;
        Microphones.Clear();
        SystemAudioDevices.Clear();
        foreach (var device in devices)
        {
            if (device.Kind == AudioSourceKind.Microphone)
                Microphones.Add(device);
            else
                SystemAudioDevices.Add(device);
        }
        SelectedMicrophone = Microphones.FirstOrDefault(device => device.Id == microphoneId) ?? Microphones.FirstOrDefault();
        SelectedSystemAudio = SystemAudioDevices.FirstOrDefault(device => device.Id == systemId) ?? SystemAudioDevices.FirstOrDefault();
        if (SelectedMicrophone is null || SelectedSystemAudio is null)
            Error = "Conecte um microfone e um dispositivo de saída. Depois, atualize os dispositivos.";
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy || _disposed)
            return;
        IsBusy = true;
        Error = null;
        try { await action(); }
        catch (RecordingException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Não foi possível concluir a operação. Verifique os dispositivos e as permissões de áudio do Windows."; }
        finally { IsBusy = false; }
    }

    private void OnStateChanged(object? sender, EventArgs args) => _context.Post(_ =>
    {
        if (_disposed)
            return;
        Error = _controller.LastError;
        RefreshState();
    }, null);

    private void RefreshState()
    {
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(CanSelectDevices));
        OnPropertyChanged(nameof(SessionDirectory));
        RefreshElapsed();
        RefreshDevicesCommand.NotifyCanExecuteChanged();
        StartCommand.NotifyCanExecuteChanged();
        PauseCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    public async Task ShutdownAsync()
    {
        IsBusy = true;
        await _controller.DisposeAsync();
        Dispose();
    }

    public void Dispose()
    {
        _disposed = true;
        _controller.StateChanged -= OnStateChanged;
    }
}
