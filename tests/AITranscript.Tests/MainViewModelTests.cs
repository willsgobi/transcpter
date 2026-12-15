using AITranscript.Application;
using AITranscript.Domain;

namespace AITranscript.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task DeviceDiscoveryDoesNotStartRecording()
    {
        var factory = new ForbiddenCaptureFactory();
        await using var controller = new RecordingController(factory, new ForbiddenStore());
        using var viewModel = new Desktop.MainViewModel(new DeviceDiscovery(
            [new AudioDevice("mic", "Microfone", AudioSourceKind.Microphone),
             new AudioDevice("out", "Saída", AudioSourceKind.SystemAudio)]), controller);

        await viewModel.RefreshDevicesCommand.ExecuteAsync(null);

        Assert.Single(viewModel.Microphones);
        Assert.Single(viewModel.SystemAudioDevices);
        Assert.True(viewModel.StartCommand.CanExecute(null));
        Assert.False(viewModel.PauseCommand.CanExecute(null));
        Assert.Equal(RecordingState.Idle, controller.State);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task MissingDevicesDisableStartAndProvideAnActionableMessage()
    {
        await using var controller = new RecordingController(new ForbiddenCaptureFactory(), new ForbiddenStore());
        using var viewModel = new Desktop.MainViewModel(new DeviceDiscovery([]), controller);

        await viewModel.RefreshDevicesCommand.ExecuteAsync(null);

        Assert.False(viewModel.StartCommand.CanExecute(null));
        Assert.True(viewModel.HasError);
        Assert.Contains("Conecte", viewModel.Error);
    }

    [Fact]
    public async Task DiscoveryErrorsAreHandledWithoutExposingTechnicalDetails()
    {
        await using var controller = new RecordingController(new ForbiddenCaptureFactory(), new ForbiddenStore());
        using var viewModel = new Desktop.MainViewModel(new FailingDiscovery(), controller);

        await viewModel.RefreshDevicesCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasError);
        Assert.DoesNotContain("sensitive", viewModel.Error);
        Assert.False(viewModel.IsBusy);
    }

    private sealed class DeviceDiscovery(IReadOnlyList<AudioDevice> devices) : IAudioDeviceDiscovery
    {
        public Task<IReadOnlyList<AudioDevice>> DiscoverAsync() => Task.FromResult(devices);
    }

    private sealed class FailingDiscovery : IAudioDeviceDiscovery
    {
        public Task<IReadOnlyList<AudioDevice>> DiscoverAsync() => throw new IOException("sensitive-device-details");
    }

    private sealed class ForbiddenCaptureFactory : IAudioCaptureFactory
    {
        public IAudioCapture Create(AudioSourceKind kind) => throw new InvalidOperationException("Discovery must never acquire devices.");
    }

    private sealed class ForbiddenStore : IRecordingStore
    {
        public string GetDirectory(Guid sessionId) => throw new InvalidOperationException("No session exists.");
        public Task SaveAsync(RecordingSession session) => throw new InvalidOperationException("Discovery must never create sessions.");
    }
}
