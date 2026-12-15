using AITranscript.Domain;

namespace AITranscript.Application;

public sealed class RecordingController(IAudioCaptureFactory factory, IRecordingStore store) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CapturePair? _active;
    private bool _disposed;

    public RecordingState State { get; private set; } = RecordingState.Idle;
    public RecordingSession? Session { get; private set; }
    public string? LastError { get; private set; }
    public string? SessionDirectory => Session is null ? null : store.GetDirectory(Session.Id);
    public event EventHandler? StateChanged;

    public Task StartAsync(string microphoneId, string systemAudioId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(microphoneId);
        ArgumentException.ThrowIfNullOrWhiteSpace(systemAudioId);
        return ExecuteAsync([RecordingState.Idle, RecordingState.Faulted], async () =>
        {
            LastError = null;
            Session = new RecordingSession(Guid.NewGuid(), DateTimeOffset.UtcNow, null,
                microphoneId, systemAudioId, false, []);
            await BeginSegmentAsync().ConfigureAwait(false);
        });
    }

    public Task PauseAsync() => ExecuteAsync([RecordingState.Recording], async () =>
    {
        await StopCapturesAsync().ConfigureAwait(false);
        await SaveClosedSegmentAsync().ConfigureAwait(false);
        State = RecordingState.Paused;
    });

    public Task ResumeAsync() => ExecuteAsync([RecordingState.Paused], BeginSegmentAsync);

    public Task StopAsync() => ExecuteAsync(
        [RecordingState.Idle, RecordingState.Recording, RecordingState.Paused, RecordingState.Faulted],
        async () =>
        {
            if (State is RecordingState.Idle or RecordingState.Faulted)
                return;
            await StopCapturesAsync().ConfigureAwait(false);
            await SaveClosedSegmentAsync().ConfigureAwait(false);
            Session = Session! with { StoppedAt = DateTimeOffset.UtcNow };
            await store.SaveAsync(Session).ConfigureAwait(false);
            State = RecordingState.Idle;
        });

    private async Task BeginSegmentAsync()
    {
        var session = Session!;
        var number = session.Segments.Count + 1;
        var segment = new RecordingSegment(number, DateTimeOffset.UtcNow, null,
            $"{number:D4}-microphone.wav", $"{number:D4}-system.wav");
        Session = session with { Segments = [.. session.Segments, segment] };
        // Persist the intent first so an interrupted recording remains identifiable.
        await store.SaveAsync(Session).ConfigureAwait(false);
        var directory = store.GetDirectory(session.Id);
        var microphone = factory.Create(AudioSourceKind.Microphone);
        _active = new CapturePair(microphone, null);
        var system = factory.Create(AudioSourceKind.SystemAudio);
        var pair = new CapturePair(microphone, system);
        _active = pair;
        await Task.WhenAll(
            microphone.StartAsync(session.MicrophoneDeviceId, Path.Combine(directory, segment.MicrophoneFile)),
            system.StartAsync(session.SystemAudioDeviceId, Path.Combine(directory, segment.SystemAudioFile)))
            .ConfigureAwait(false);
        State = RecordingState.Recording;
        _ = ObserveAsync(pair);
    }

    private async Task ExecuteAsync(RecordingState[] allowed, Func<Task> action)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!allowed.Contains(State))
                throw new InvalidOperationException("Transição de gravação inválida.");
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await FailAsync().ConfigureAwait(false);
                throw new RecordingException(LastError!, ex);
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        finally { _gate.Release(); }
    }

    private async Task ObserveAsync(CapturePair pair)
    {
        var completed = await Task.WhenAny(pair.Microphone.Completion, pair.System!.Completion).ConfigureAwait(false);
        // Observe faults even if the user has already requested a normal stop.
        try { await completed.ConfigureAwait(false); }
        catch (Exception) { /* The pair is finalized and the session marked below. */ }
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed || !ReferenceEquals(_active, pair))
                return;
            await FailAsync().ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private async Task StopCapturesAsync()
    {
        var pair = _active;
        _active = null;
        if (pair is null)
            return;
        await Task.WhenAll(FinalizeAsync(pair.Microphone), FinalizeAsync(pair.System)).ConfigureAwait(false);
    }

    private static async Task FinalizeAsync(IAudioCapture? capture)
    {
        if (capture is null)
            return;
        try { await capture.StopAsync().ConfigureAwait(false); }
        finally { await capture.DisposeAsync().ConfigureAwait(false); }
    }

    private async Task SaveClosedSegmentAsync(DateTimeOffset? stoppedAt = null)
    {
        if (Session is null || Session.Segments.Count == 0 || Session.Segments[^1].StoppedAt is not null)
            return;
        var segments = Session.Segments.ToArray();
        segments[^1] = segments[^1] with { StoppedAt = stoppedAt ?? DateTimeOffset.UtcNow };
        Session = Session with { Segments = segments };
        await store.SaveAsync(Session).ConfigureAwait(false);
    }

    private async Task FailAsync()
    {
        LastError = "A gravação foi interrompida. Verifique os dispositivos e o espaço em disco. Os arquivos parciais foram preservados.";
        try { await StopCapturesAsync().ConfigureAwait(false); }
        catch (Exception) { /* Continue finalizing metadata even when a device or disk has failed. */ }
        if (Session is not null)
        {
            Session = Session with { Failed = true, StoppedAt = DateTimeOffset.UtcNow };
            try
            {
                await SaveClosedSegmentAsync(Session.StoppedAt).ConfigureAwait(false);
                await store.SaveAsync(Session).ConfigureAwait(false);
            }
            catch (Exception)
            {
                LastError += " Não foi possível atualizar o manifesto local.";
            }
        }
        State = RecordingState.Faulted;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
                return;
            if (State is RecordingState.Recording or RecordingState.Paused)
            {
                try
                {
                    await StopCapturesAsync().ConfigureAwait(false);
                    await SaveClosedSegmentAsync().ConfigureAwait(false);
                    Session = Session! with { StoppedAt = DateTimeOffset.UtcNow };
                    await store.SaveAsync(Session).ConfigureAwait(false);
                    State = RecordingState.Idle;
                }
                catch (Exception) { await FailAsync().ConfigureAwait(false); }
            }
            _disposed = true;
        }
        finally { _gate.Release(); }
    }

    private sealed record CapturePair(IAudioCapture Microphone, IAudioCapture? System);
}

public sealed class RecordingException(string message, Exception innerException) : Exception(message, innerException);
