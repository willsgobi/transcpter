namespace AITranscript.Domain;

public sealed record SessionSummary(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? StoppedAt,
    bool Failed,
    int SegmentCount,
    bool IsDeleted);

public sealed record SessionAudioFile(int SegmentNumber, AudioSourceKind Source, string FileName, bool Exists);

public sealed record SessionDetails(
    RecordingSession Session,
    string Directory,
    bool IsDeleted,
    IReadOnlyList<SessionAudioFile> Files)
{
    public bool IsIncomplete => Session.StoppedAt is null || Session.Failed || Files.Count == 0 || Files.Any(file => !file.Exists);
}

public sealed record SessionImportResult(int ImportedCount, int InvalidCount);
