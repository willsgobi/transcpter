using AITranscript.Domain;
using AITranscript.Infrastructure;
using AITranscript.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AITranscript.Tests;

public sealed class SessionLibraryTests
{
    [Fact]
    public async Task SavedSessionsRemainAvailableAfterReopeningTheLibrary()
    {
        var root = Path.Combine(Path.GetTempPath(), "AITranscript.Tests", Guid.NewGuid().ToString("N"));
        try
        {
            var started = DateTimeOffset.Parse("2026-12-15T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
            var session = new RecordingSession(Guid.NewGuid(), started, started.AddMinutes(1), "mic", "render", false,
                [new RecordingSegment(1, started, started.AddMinutes(1), "0001-microphone.wav", "0001-system.wav")]);
            await using (var library = new SqliteRecordingStore(root))
                await library.SaveAsync(session);

            await using var reopened = new SqliteRecordingStore(root);
            var summaries = await reopened.ListAsync(cancellationToken: TestContext.Current.CancellationToken);
            var summary = Assert.Single(summaries);
            Assert.Equal(session.Id, summary.Id);
            Assert.Equal(started, summary.StartedAt);
            var details = await reopened.OpenAsync(session.Id, TestContext.Current.CancellationToken);
            Assert.NotNull(details);
            Assert.Equal(session.Segments, details.Session.Segments);
            Assert.Equal(2, details.Files.Count);
            Assert.True(details.IsIncomplete); // No audio was recorded by this test.
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task ImportsLegacyManifestsWithoutChangingTheirContentsOrStartingCapture()
    {
        await using var test = new SessionLibraryTestDirectory();
        var session = SessionLibraryTestDirectory.Session(incomplete: true);
        await test.WriteLegacyAsync(session);
        var manifest = Path.Combine(test.Library.GetDirectory(session.Id), "session.json");
        var before = await File.ReadAllBytesAsync(manifest, TestContext.Current.CancellationToken);

        var report = await test.Library.InitializeAsync(TestContext.Current.CancellationToken);
        var details = await test.Library.OpenAsync(session.Id, TestContext.Current.CancellationToken);

        Assert.Equal(1, report.ImportedCount);
        Assert.Equal(0, report.InvalidCount);
        Assert.NotNull(details);
        Assert.True(details.IsIncomplete);
        Assert.Null(details.Session.StoppedAt);
        Assert.All(details.Files, file => Assert.True(file.Exists));
        Assert.Equal(before, await File.ReadAllBytesAsync(manifest, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReimportIsIdempotentAndSortsSessionsInUtcOrder()
    {
        await using var test = new SessionLibraryTestDirectory();
        var older = SessionLibraryTestDirectory.Session(DateTimeOffset.Parse("2000-01-01T12:00:00+03:00", System.Globalization.CultureInfo.InvariantCulture));
        var newer = SessionLibraryTestDirectory.Session(DateTimeOffset.Parse("2000-01-01T08:00:00-03:00", System.Globalization.CultureInfo.InvariantCulture));
        await test.WriteLegacyAsync(older);
        await test.WriteLegacyAsync(newer);
        await test.Library.InitializeAsync(TestContext.Current.CancellationToken);
        await test.Library.DisposeAsync();
        await using var reopened = new SqliteRecordingStore(test.Root);

        var report = await reopened.InitializeAsync(TestContext.Current.CancellationToken);
        var sessions = await reopened.ListAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(0, report.ImportedCount);
        Assert.Equal(new[] { newer.Id, older.Id }, sessions.Select(session => session.Id));
        Assert.True(Directory.Exists(test.Library.GetDirectory(older.Id))); // Retention has no automatic expiry.
    }

    [Theory]
    [InlineData("../outside.wav")]
    [InlineData("..\\outside.wav")]
    [InlineData("C:\\outside.wav")]
    [InlineData("audio.wav:secret")]
    public async Task UnsafeManifestPathsAreSkippedAndTheOriginalFilesRemain(string fileName)
    {
        await using var test = new SessionLibraryTestDirectory();
        var session = SessionLibraryTestDirectory.Session();
        session = session with { Segments = [session.Segments[0] with { MicrophoneFile = fileName }] };
        await test.WriteLegacyAsync(session);

        var report = await test.Library.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, report.InvalidCount);
        Assert.Empty(await test.Library.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(test.Library.GetDirectory(session.Id), "session.json")));
    }

    [Fact]
    public async Task AManifestCannotClaimAnotherSessionDirectory()
    {
        await using var test = new SessionLibraryTestDirectory();
        var session = SessionLibraryTestDirectory.Session();
        await test.WriteLegacyAsync(session);
        var destination = test.Library.GetDirectory(Guid.NewGuid());
        Directory.Move(test.Library.GetDirectory(session.Id), destination);

        var report = await test.Library.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, report.InvalidCount);
        Assert.Empty(await test.Library.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(destination, "session.json")));
    }

    [Fact]
    public async Task TrashAndRestorePreserveBothAudioStreamsAndSupportMultipleSessions()
    {
        await using var test = new SessionLibraryTestDirectory();
        var first = SessionLibraryTestDirectory.Session();
        var second = SessionLibraryTestDirectory.Session();
        await test.WriteLegacyAsync(first);
        await test.WriteLegacyAsync(second);
        await test.Library.InitializeAsync(TestContext.Current.CancellationToken);

        await test.Library.MoveToTrashAsync(first.Id, TestContext.Current.CancellationToken);
        await test.Library.MoveToTrashAsync(second.Id, TestContext.Current.CancellationToken);
        Assert.Empty(await test.Library.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(2, (await test.Library.ListAsync(deleted: true, cancellationToken: TestContext.Current.CancellationToken)).Count);
        var deleted = await test.Library.OpenAsync(first.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(deleted);
        Assert.True(deleted.IsDeleted);
        Assert.All(deleted.Files, file => Assert.True(file.Exists));

        await test.Library.RestoreAsync(first.Id, TestContext.Current.CancellationToken);
        Assert.Single(await test.Library.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(
            Path.Combine(test.Library.GetDirectory(first.Id), "0001-microphone.wav"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task PermanentDeletionRequiresTrashAndDoesNotDeleteOtherSessions()
    {
        await using var test = new SessionLibraryTestDirectory();
        var first = SessionLibraryTestDirectory.Session();
        var other = SessionLibraryTestDirectory.Session();
        await test.WriteLegacyAsync(first);
        await test.WriteLegacyAsync(other);
        await test.Library.InitializeAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<InvalidOperationException>(() => test.Library.PurgeAsync(first.Id, TestContext.Current.CancellationToken));

        await test.Library.MoveToTrashAsync(first.Id, TestContext.Current.CancellationToken);
        await test.Library.PurgeAsync(first.Id, TestContext.Current.CancellationToken);
        await test.Library.PurgeAsync(first.Id, TestContext.Current.CancellationToken);

        Assert.Null(await test.Library.OpenAsync(first.Id, TestContext.Current.CancellationToken));
        Assert.True(File.Exists(Path.Combine(test.Library.GetDirectory(other.Id), "0001-system.wav")));
        Assert.Single(await test.Library.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ActiveRecordingCannotBeMovedOrPurged()
    {
        await using var test = new SessionLibraryTestDirectory();
        var session = SessionLibraryTestDirectory.Session(incomplete: true);
        await test.Library.SaveAsync(session);

        await Assert.ThrowsAsync<InvalidOperationException>(() => test.Library.MoveToTrashAsync(session.Id, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => test.Library.PurgeAsync(session.Id, TestContext.Current.CancellationToken));

        Assert.True(File.Exists(Path.Combine(test.Library.GetDirectory(session.Id), "session.json")));
    }

    [Fact]
    public async Task StartupReconcilesADirectoryMoveInterruptedBeforeTheDatabaseUpdate()
    {
        await using var test = new SessionLibraryTestDirectory();
        var session = SessionLibraryTestDirectory.Session();
        await test.WriteLegacyAsync(session);
        await test.Library.InitializeAsync(TestContext.Current.CancellationToken);
        await test.Library.DisposeAsync();
        var trash = Path.Combine(test.Root, ".trash");
        Directory.CreateDirectory(trash);
        Directory.Move(test.Library.GetDirectory(session.Id), Path.Combine(trash, session.Id.ToString("N")));

        await using var reopened = new SqliteRecordingStore(test.Root);
        Assert.Empty(await reopened.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Single(await reopened.ListAsync(deleted: true, cancellationToken: TestContext.Current.CancellationToken));
        await reopened.RestoreAsync(session.Id, TestContext.Current.CancellationToken);
        Assert.Single(await reopened.ListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MissingAudioIsReportedWithoutModifyingTheManifest()
    {
        await using var test = new SessionLibraryTestDirectory();
        var session = SessionLibraryTestDirectory.Session();
        await test.WriteLegacyAsync(session);
        File.Delete(Path.Combine(test.Library.GetDirectory(session.Id), "0001-system.wav"));

        var details = await test.Library.OpenAsync(session.Id, TestContext.Current.CancellationToken);

        Assert.NotNull(details);
        Assert.True(details.IsIncomplete);
        Assert.False(Assert.Single(details.Files, file => file.Source == AudioSourceKind.SystemAudio).Exists);
        Assert.Equal(session.StoppedAt, details.Session.StoppedAt);
    }

    [Fact]
    public async Task AnotherInstanceCannotManageALibraryWhileItsOwnerIsRunning()
    {
        await using var test = new SessionLibraryTestDirectory();
        await test.Library.InitializeAsync(TestContext.Current.CancellationToken);
        await using var second = new SqliteRecordingStore(test.Root);

        await Assert.ThrowsAsync<IOException>(() => second.InitializeAsync(TestContext.Current.CancellationToken));
        await test.Library.DisposeAsync();
        await second.InitializeAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExistingDatabaseIsBackedUpBeforeItsFirstCatalogMigration()
    {
        await using var test = new SessionLibraryTestDirectory();
        Directory.CreateDirectory(test.Root);
        var connectionString = new SqliteConnectionStringBuilder { DataSource = Path.Combine(test.Root, "library.db"), Pooling = false }.ToString();
        await using (var connection = new SqliteConnection(connectionString))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            Assert.Equal("3.53.3", connection.ServerVersion);
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE Legacy(Value TEXT NOT NULL); INSERT INTO Legacy VALUES ('preserved');";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await test.Library.InitializeAsync(TestContext.Current.CancellationToken);

        var backup = Assert.Single(Directory.GetFiles(Path.Combine(test.Root, ".backups"), "*.db"));
        await using var restored = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backup, Pooling = false }.ToString());
        await restored.OpenAsync(TestContext.Current.CancellationToken);
        using var query = restored.CreateCommand();
        query.CommandText = "SELECT Value FROM Legacy";
        Assert.Equal("preserved", await query.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        await using var db = new RecordingDbContext(new DbContextOptionsBuilder<RecordingDbContext>().UseSqlite(connectionString).Options);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(new[] { "20261215000100_InitialSessionLibrary" }, await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken));
    }
}
