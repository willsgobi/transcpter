using System.Text.Json;
using AITranscript.Application;
using AITranscript.Domain;

namespace AITranscript.Infrastructure;

public sealed class JsonRecordingStore(string rootDirectory) : IRecordingStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    public string GetDirectory(Guid sessionId) => Path.Combine(rootDirectory, sessionId.ToString("N"));

    public Task SaveAsync(RecordingSession session) => Task.Run(async () =>
    {
        var directory = GetDirectory(session.Id);
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, "session.json");
        var temporary = Path.Combine(directory, "session.json.tmp");
        await using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write,
            FileShare.None, 4096, FileOptions.Asynchronous))
        {
            await JsonSerializer.SerializeAsync(stream, session, Options).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
        }
        File.Move(temporary, destination, overwrite: true);
    });
}
