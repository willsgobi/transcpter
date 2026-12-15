using AITranscript.Application;
using AITranscript.Domain;

namespace AITranscript.Tests;

public sealed class RecordingControllerTests
{
    private const string MicrophoneId = "microphone-1";
    private const string SystemId = "render-1";

    [Fact]
    public async Task OpeningTheApplicationDoesNotStartCapturing()
    {
        var factory = new FakeCaptureFactory();
        await using var controller = new RecordingController(factory, new MemoryStore());

        Assert.Equal(RecordingState.Idle, controller.State);
        Assert.Empty(factory.Captures);
    }

    [Fact]
    public async Task ExplicitStartUsesSeparateDevicesAndFiles()
    {
        var factory = new FakeCaptureFactory();
        var store = new MemoryStore();
        await using var controller = new RecordingController(factory, store);

        await controller.StartAsync(MicrophoneId, SystemId);

        Assert.Equal(RecordingState.Recording, controller.State);
        Assert.Equal(2, factory.Captures.Count);
        var microphone = Assert.Single(factory.Captures, capture => capture.Kind == AudioSourceKind.Microphone);
        var system = Assert.Single(factory.Captures, capture => capture.Kind == AudioSourceKind.SystemAudio);
        Assert.Equal(MicrophoneId, microphone.DeviceId);
        Assert.Equal(SystemId, system.DeviceId);
        Assert.NotEqual(microphone.FilePath, system.FilePath);
        Assert.All(factory.Captures, capture => Assert.True(capture.IsCapturing));
        Assert.NotNull(store.Session);
        Assert.Null(store.Session.StoppedAt);
    }

    [Fact]
    public async Task PauseReleasesBothDevicesAndResumeCreatesNewSegments()
    {
        var factory = new FakeCaptureFactory();
        var store = new MemoryStore();
        await using var controller = new RecordingController(factory, store);
        await controller.StartAsync(MicrophoneId, SystemId);
        var id = controller.Session!.Id;

        await controller.PauseAsync();

        Assert.Equal(RecordingState.Paused, controller.State);
        Assert.All(factory.Captures, capture => Assert.False(capture.IsCapturing));
        Assert.All(factory.Captures, capture => Assert.True(capture.IsDisposed));
        Assert.NotNull(controller.Session.Segments[0].StoppedAt);

        await controller.ResumeAsync();

        Assert.Equal(id, controller.Session.Id);
        Assert.Equal(RecordingState.Recording, controller.State);
        Assert.Equal(4, factory.Captures.Count);
        Assert.Equal(4, factory.Captures.Select(capture => capture.FilePath).Distinct().Count());
        Assert.Equal(2, controller.Session.Segments.Count);
        Assert.Equal("0002-system.wav", controller.Session.Segments[1].SystemAudioFile);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopFinalizesTheSessionFromRecordingOrPaused(bool pauseFirst)
    {
        var factory = new FakeCaptureFactory();
        var store = new MemoryStore();
        await using var controller = new RecordingController(factory, store);
        await controller.StartAsync(MicrophoneId, SystemId);
        if (pauseFirst)
            await controller.PauseAsync();

        await controller.StopAsync();
        await controller.StopAsync();

        Assert.Equal(RecordingState.Idle, controller.State);
        Assert.All(factory.Captures, capture => Assert.True(capture.IsDisposed));
        Assert.NotNull(store.Session!.StoppedAt);
        Assert.NotNull(store.Session.Segments[0].StoppedAt);
        Assert.False(store.Session.Failed);
    }

    [Fact]
    public async Task StopWaitsForBothWritersBeforeReportingIdle()
    {
        var factory = new FakeCaptureFactory { DelayStop = true };
        await using var controller = new RecordingController(factory, new MemoryStore());
        await controller.StartAsync(MicrophoneId, SystemId);

        var stopping = controller.StopAsync();
        try
        {
            Assert.False(stopping.IsCompleted);
            Assert.Equal(RecordingState.Recording, controller.State);
        }
        finally
        {
            foreach (var capture in factory.Captures)
                capture.AllowStop.TrySetResult();
        }
        await stopping;
        Assert.Equal(RecordingState.Idle, controller.State);
    }

    [Fact]
    public async Task FailureStartingOneSourceReleasesTheOtherAndMarksSessionIncomplete()
    {
        var factory = new FakeCaptureFactory { FailSystemStart = true };
        var store = new MemoryStore();
        await using var controller = new RecordingController(factory, store);

        await Assert.ThrowsAsync<RecordingException>(() => controller.StartAsync(MicrophoneId, SystemId));

        Assert.Equal(RecordingState.Faulted, controller.State);
        Assert.All(factory.Captures, capture => Assert.True(capture.IsDisposed));
        Assert.All(factory.Captures, capture => Assert.False(capture.IsCapturing));
        Assert.True(store.Session!.Failed);
        Assert.NotNull(store.Session.StoppedAt);
        Assert.Equal(store.Session.StoppedAt, store.Session.Segments[0].StoppedAt);
    }

    [Fact]
    public async Task DeviceFailureDuringRecordingStopsBothSourcesAndDoesNotRestartThem()
    {
        var factory = new FakeCaptureFactory();
        var store = new MemoryStore();
        await using var controller = new RecordingController(factory, store);
        await controller.StartAsync(MicrophoneId, SystemId);
        var faulted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.StateChanged += (_, _) =>
        {
            if (controller.State == RecordingState.Faulted)
                faulted.TrySetResult();
        };

        factory.Captures[1].Fail();
        await faulted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.All(factory.Captures, capture => Assert.True(capture.IsDisposed));
        Assert.Equal(2, factory.Captures.Count);
        Assert.True(store.Session!.Failed);
        Assert.NotNull(controller.LastError);
    }

    [Fact]
    public async Task StorageFailureBeforeStartNeverOpensAnAudioDevice()
    {
        var factory = new FakeCaptureFactory();
        await using var controller = new RecordingController(factory, new MemoryStore { FailSave = true });

        await Assert.ThrowsAsync<RecordingException>(() => controller.StartAsync(MicrophoneId, SystemId));

        Assert.Empty(factory.Captures);
        Assert.Equal(RecordingState.Faulted, controller.State);
        Assert.Contains("manifesto", controller.LastError);
    }

    [Fact]
    public async Task InvalidTransitionsDoNotStartCaptureOrDisturbAnActiveSession()
    {
        var factory = new FakeCaptureFactory();
        await using var controller = new RecordingController(factory, new MemoryStore());
        await Assert.ThrowsAsync<InvalidOperationException>(controller.PauseAsync);
        await Assert.ThrowsAsync<InvalidOperationException>(controller.ResumeAsync);
        Assert.Empty(factory.Captures);
        await controller.StartAsync(MicrophoneId, SystemId);
        var id = controller.Session!.Id;

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.StartAsync(MicrophoneId, SystemId));

        Assert.Equal(id, controller.Session.Id);
        Assert.Equal(RecordingState.Recording, controller.State);
        Assert.Equal(2, factory.Captures.Count);
    }

    [Fact]
    public async Task ConcurrentStartRequestsCannotOpenDuplicateStreams()
    {
        var allowStart = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var factory = new FakeCaptureFactory { StartGate = allowStart.Task };
        await using var controller = new RecordingController(factory, new MemoryStore());
        var starting = controller.StartAsync(MicrophoneId, SystemId);
        var duplicate = controller.StartAsync(MicrophoneId, SystemId);
        try { Assert.False(duplicate.IsCompleted); }
        finally { allowStart.TrySetResult(); }
        await starting;
        await Assert.ThrowsAsync<InvalidOperationException>(() => duplicate);

        Assert.Equal(2, factory.Captures.Count);
    }

    [Fact]
    public async Task ExplicitStartAfterStopCreatesANewSession()
    {
        var factory = new FakeCaptureFactory();
        await using var controller = new RecordingController(factory, new MemoryStore());
        await controller.StartAsync(MicrophoneId, SystemId);
        var first = controller.Session!.Id;
        await controller.StopAsync();
        await controller.StartAsync(MicrophoneId, SystemId);

        Assert.NotEqual(first, controller.Session.Id);
        Assert.Single(controller.Session.Segments);
    }

    [Fact]
    public async Task ApplicationShutdownFinalizesCapturesAndRejectsFurtherRecording()
    {
        var factory = new FakeCaptureFactory();
        var store = new MemoryStore();
        var controller = new RecordingController(factory, store);
        await controller.StartAsync(MicrophoneId, SystemId);

        await controller.DisposeAsync();
        await controller.DisposeAsync();

        Assert.All(factory.Captures, capture => Assert.True(capture.IsDisposed));
        Assert.NotNull(store.Session!.StoppedAt);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => controller.StartAsync(MicrophoneId, SystemId));
    }

    private sealed class MemoryStore : IRecordingStore
    {
        public RecordingSession? Session { get; private set; }
        public bool FailSave { get; init; }
        public string GetDirectory(Guid sessionId) => Path.Combine(Path.GetTempPath(), sessionId.ToString("N"));
        public Task SaveAsync(RecordingSession session)
        {
            if (FailSave)
                throw new IOException("Disk unavailable.");
            Session = session;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCaptureFactory : IAudioCaptureFactory
    {
        public List<FakeCapture> Captures { get; } = [];
        public bool FailSystemStart { get; init; }
        public bool DelayStop { get; init; }
        public Task? StartGate { get; init; }
        public IAudioCapture Create(AudioSourceKind kind)
        {
            var capture = new FakeCapture(kind)
            {
                FailStart = FailSystemStart && kind == AudioSourceKind.SystemAudio,
                DelayStop = DelayStop,
                StartGate = StartGate
            };
            Captures.Add(capture);
            return capture;
        }
    }

    private sealed class FakeCapture(AudioSourceKind kind) : IAudioCapture
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public AudioSourceKind Kind { get; } = kind;
        public bool IsCapturing { get; private set; }
        public bool IsDisposed { get; private set; }
        public bool FailStart { get; init; }
        public bool DelayStop { get; init; }
        public Task? StartGate { get; init; }
        public string? DeviceId { get; private set; }
        public TaskCompletionSource AllowStop { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? FilePath { get; private set; }
        public Task Completion => _completion.Task;
        public async Task StartAsync(string deviceId, string filePath)
        {
            if (FailStart)
                throw new IOException("Device unavailable.");
            if (StartGate is not null)
                await StartGate;
            DeviceId = deviceId;
            IsCapturing = true;
            FilePath = filePath;
        }
        public async Task StopAsync()
        {
            if (DelayStop)
                await AllowStop.Task;
            IsCapturing = false;
            _completion.TrySetResult();
        }
        public void Fail() => _completion.TrySetException(new IOException("Device disconnected."));
        public async ValueTask DisposeAsync()
        {
            await StopAsync();
            IsDisposed = true;
        }
    }
}
