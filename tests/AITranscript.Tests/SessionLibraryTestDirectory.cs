using AITranscript.Domain;
using AITranscript.Infrastructure;

namespace AITranscript.Tests;

internal sealed class SessionLibraryTestDirectory : IAsyncDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "AITranscript.Tests", Guid.NewGuid().ToString("N"));
    public SqliteRecordingStore Library { get; }

    public SessionLibraryTestDirectory() => Library = new SqliteRecordingStore(Root);

    public static RecordingSession Session(DateTimeOffset? started = null, bool incomplete = false) =>
        SessionTestData.CreateSession(started, incomplete);

    public async Task WriteLegacyAsync(RecordingSession session)
    {
        var store = new JsonRecordingStore(Root);
        await store.SaveAsync(session);
        var directory = store.GetDirectory(session.Id);
        // Synthetic bytes; these files are never recorded or played.
        await File.WriteAllBytesAsync(Path.Combine(directory, "0001-microphone.wav"), [1, 2, 3], TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(directory, "0001-system.wav"), [4, 5, 6], TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await Library.DisposeAsync();
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }
}
