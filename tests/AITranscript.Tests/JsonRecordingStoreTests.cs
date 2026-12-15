using System.Text.Json;
using AITranscript.Domain;
using AITranscript.Infrastructure;

namespace AITranscript.Tests;

public sealed class JsonRecordingStoreTests
{
    [Fact]
    public async Task ManifestPreservesSeparateFilesAndReplacesPreviousSnapshot()
    {
        var root = Path.Combine(Path.GetTempPath(), "AITranscript.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new JsonRecordingStore(root);
            var started = DateTimeOffset.Parse("2026-12-14T14:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
            var session = new RecordingSession(Guid.NewGuid(), started, null, "mic", "render", false,
                [new RecordingSegment(1, started, null, "0001-microphone.wav", "0001-system.wav")]);
            await store.SaveAsync(session);
            await store.SaveAsync(session with { StoppedAt = started.AddMinutes(1) });

            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(
                Path.Combine(store.GetDirectory(session.Id), "session.json"), TestContext.Current.CancellationToken));
            var manifest = document.RootElement;
            Assert.NotEqual(JsonValueKind.Null, manifest.GetProperty("StoppedAt").ValueKind);
            var segment = manifest.GetProperty("Segments")[0];
            Assert.Equal("0001-microphone.wav", segment.GetProperty("MicrophoneFile").GetString());
            Assert.Equal("0001-system.wav", segment.GetProperty("SystemAudioFile").GetString());
            Assert.False(File.Exists(Path.Combine(store.GetDirectory(session.Id), "session.json.tmp")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void SessionDirectoriesCannotEscapeTheConfiguredRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "AITranscript.Tests");
        var store = new JsonRecordingStore(root);

        var directory = store.GetDirectory(Guid.Parse("79c304b9-8953-4c31-b647-42473d7c5511"));

        Assert.Equal(Path.Combine(root, "79c304b989534c31b64742473d7c5511"), directory);
    }
}
