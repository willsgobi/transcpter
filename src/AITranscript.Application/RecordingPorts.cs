using AITranscript.Domain;

namespace AITranscript.Application;

public interface IAudioDeviceDiscovery
{
    Task<IReadOnlyList<AudioDevice>> DiscoverAsync();
}

// Each instance owns one device, one WAV and one bounded processing queue.
public interface IAudioCapture : IAsyncDisposable
{
    Task Completion { get; }
    Task StartAsync(string deviceId, string filePath);
    Task StopAsync();
}

public interface IAudioCaptureFactory
{
    IAudioCapture Create(AudioSourceKind kind);
}

public interface IRecordingStore
{
    string GetDirectory(Guid sessionId);
    Task SaveAsync(RecordingSession session);
}
