namespace AITranscript.Domain;

public enum AudioSourceKind { Microphone, SystemAudio }

public enum RecordingState { Idle, Recording, Paused, Faulted }

public sealed record AudioDevice(string Id, string Name, AudioSourceKind Kind);

public sealed record RecordingSegment(
    int Number,
    DateTimeOffset StartedAt,
    DateTimeOffset? StoppedAt,
    string MicrophoneFile,
    string SystemAudioFile);

public sealed record RecordingSession(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? StoppedAt,
    string MicrophoneDeviceId,
    string SystemAudioDeviceId,
    bool Failed,
    IReadOnlyList<RecordingSegment> Segments);
