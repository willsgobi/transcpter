using AITranscript.Domain;

namespace AITranscript.Application;

public interface IRecordingLibrary
{
    Task<SessionImportResult> InitializeAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SessionSummary>> ListAsync(bool deleted = false, CancellationToken cancellationToken = default);
    Task<SessionDetails?> OpenAsync(Guid sessionId, CancellationToken cancellationToken = default);
    Task MoveToTrashAsync(Guid sessionId, CancellationToken cancellationToken = default);
    Task RestoreAsync(Guid sessionId, CancellationToken cancellationToken = default);
    Task PurgeAsync(Guid sessionId, CancellationToken cancellationToken = default);
}
