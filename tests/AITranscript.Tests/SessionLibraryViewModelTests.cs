using AITranscript.Application;
using AITranscript.Desktop;
using AITranscript.Domain;

namespace AITranscript.Tests;

public sealed class SessionLibraryViewModelTests
{
    [Fact]
    public async Task OpeningTheLibraryDoesNotAcquireAudioDevices()
    {
        var library = new MemoryLibrary();
        await using var controller = new RecordingController(new ForbiddenCaptureFactory(), new ForbiddenRecordingStore());
        using var viewModel = new SessionLibraryViewModel(library, controller);

        await viewModel.RefreshCommand.ExecuteAsync(null);
        viewModel.SelectedSession = Assert.Single(viewModel.Sessions);
        await viewModel.OpenCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsReady);
        Assert.NotNull(viewModel.Details);
        Assert.Equal(RecordingState.Idle, controller.State);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task DeleteRequiresConfirmationAndCanBeCancelled()
    {
        var library = new MemoryLibrary();
        await using var controller = new RecordingController(new ForbiddenCaptureFactory(), new ForbiddenRecordingStore());
        using var viewModel = new SessionLibraryViewModel(library, controller);
        await viewModel.RefreshCommand.ExecuteAsync(null);
        viewModel.SelectedSession = Assert.Single(viewModel.Sessions);

        viewModel.DeleteCommand.Execute(null);
        Assert.True(viewModel.HasPendingDeletion);
        Assert.False(library.Deleted);
        viewModel.CancelDeleteCommand.Execute(null);
        Assert.False(viewModel.HasPendingDeletion);
        Assert.False(library.Deleted);

        viewModel.DeleteCommand.Execute(null);
        await viewModel.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.True(library.Deleted);
        Assert.Empty(viewModel.Sessions);
    }

    [Fact]
    public async Task RestoringASessionNeverStartsCaptureAndPermanentDeletionRequiresAnotherConfirmation()
    {
        var library = new MemoryLibrary { Deleted = true };
        await using var controller = new RecordingController(new ForbiddenCaptureFactory(), new ForbiddenRecordingStore());
        using var viewModel = new SessionLibraryViewModel(library, controller);
        await viewModel.RefreshCommand.ExecuteAsync(null);
        await viewModel.ToggleTrashCommand.ExecuteAsync(null);
        viewModel.SelectedSession = Assert.Single(viewModel.Sessions);
        await viewModel.RestoreCommand.ExecuteAsync(null);
        Assert.False(library.Deleted);
        Assert.Equal(RecordingState.Idle, controller.State);

        library.Deleted = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);
        viewModel.SelectedSession = Assert.Single(viewModel.Sessions);
        viewModel.DeleteCommand.Execute(null);
        Assert.Contains("não pode ser desfeita", viewModel.DeletionPrompt);
        Assert.False(library.Purged);
        await viewModel.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.True(library.Purged);
    }

    [Fact]
    public async Task InitializationFailureLeavesRecordingUnavailableAndDoesNotExposeTechnicalDetails()
    {
        await using var controller = new RecordingController(new ForbiddenCaptureFactory(), new ForbiddenRecordingStore());
        using var viewModel = new SessionLibraryViewModel(new MemoryLibrary { FailInitialize = true }, controller);

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.False(viewModel.IsReady);
        Assert.True(viewModel.HasError);
        Assert.DoesNotContain("sensitive", viewModel.Error);
        Assert.False(viewModel.IsBusy);
    }

    private sealed class MemoryLibrary : IRecordingLibrary
    {
        private readonly RecordingSession _session = SessionTestData.CreateSession();
        public bool Deleted { get; set; }
        public bool Purged { get; private set; }
        public bool FailInitialize { get; init; }
        public Task<SessionImportResult> InitializeAsync(CancellationToken cancellationToken = default) => FailInitialize
            ? throw new IOException("sensitive-database-details") : Task.FromResult(new SessionImportResult(0, 0));
        public Task<IReadOnlyList<SessionSummary>> ListAsync(bool deleted = false, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SessionSummary>>(Purged || Deleted != deleted ? [] :
                [new SessionSummary(_session.Id, _session.StartedAt, _session.StoppedAt, false, 1, Deleted)]);
        public Task<SessionDetails?> OpenAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<SessionDetails?>(new SessionDetails(_session, "local-test-folder", Deleted, []));
        public Task MoveToTrashAsync(Guid sessionId, CancellationToken cancellationToken = default) { Deleted = true; return Task.CompletedTask; }
        public Task RestoreAsync(Guid sessionId, CancellationToken cancellationToken = default) { Deleted = false; return Task.CompletedTask; }
        public Task PurgeAsync(Guid sessionId, CancellationToken cancellationToken = default) { Purged = true; return Task.CompletedTask; }
    }

    private sealed class ForbiddenCaptureFactory : IAudioCaptureFactory
    {
        public IAudioCapture Create(AudioSourceKind kind) => throw new InvalidOperationException("Library must never acquire devices.");
    }

    private sealed class ForbiddenRecordingStore : IRecordingStore
    {
        public string GetDirectory(Guid sessionId) => throw new InvalidOperationException("No recording was requested.");
        public Task SaveAsync(RecordingSession session) => throw new InvalidOperationException("No recording was requested.");
    }
}
