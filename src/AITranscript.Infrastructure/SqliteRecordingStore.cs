using System.Text.Json;
using AITranscript.Application;
using AITranscript.Domain;
using AITranscript.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AITranscript.Infrastructure;

public sealed class SqliteRecordingStore : IRecordingStore, IRecordingLibrary, IAsyncDisposable
{
    private readonly string _root;
    private readonly string _trash;
    private readonly string _database;
    private readonly JsonRecordingStore _manifests;
    private readonly DbContextOptions<RecordingDbContext> _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FileStream? _lease;
    private Guid? _activeSession;
    private bool _initialized;
    private bool _disposed;
    private SessionImportResult _importResult = new(0, 0);

    public SqliteRecordingStore(string recordingsDirectory)
    {
        _root = Path.GetFullPath(recordingsDirectory);
        if (new Uri(_root).IsUnc)
            throw new ArgumentException("A biblioteca precisa de um diretório local.", nameof(recordingsDirectory));
        _trash = Path.Combine(_root, ".trash");
        _database = Path.Combine(_root, "library.db");
        _manifests = new JsonRecordingStore(_root);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _database,
            ForeignKeys = true,
            Pooling = false
        }.ToString();
        _options = new DbContextOptionsBuilder<RecordingDbContext>().UseSqlite(connectionString).Options;
    }

    public string GetDirectory(Guid sessionId)
    {
        if (sessionId == Guid.Empty)
            throw new ArgumentException("Identificador de sessão inválido.", nameof(sessionId));
        return Path.Combine(_root, sessionId.ToString("N"));
    }

    public Task<SessionImportResult> InitializeAsync(CancellationToken cancellationToken = default) =>
        RunAsync((_, _) => Task.FromResult(_importResult), cancellationToken);

    public Task SaveAsync(RecordingSession session) => RunAsync(async (db, cancellationToken) =>
    {
        ValidateManifest(session, session.Id);
        if (_activeSession is not null && _activeSession != session.Id)
            throw new InvalidOperationException("Já existe uma sessão de gravação ativa.");
        var entry = await db.Sessions.FindAsync([session.Id], cancellationToken).ConfigureAwait(false);
        if (entry?.IsDeleted == true || Directory.Exists(TrashDirectory(session.Id)))
            throw new InvalidOperationException("Restaure a sessão antes de modificá-la.");
        _activeSession = session.StoppedAt is null ? session.Id : null;
        EnsureSafeDirectory(GetDirectory(session.Id));
        // Disk first: startup reconciles the catalog from manifests after an interrupted write.
        await _manifests.SaveAsync(session).ConfigureAwait(false);
        if (entry is null)
        {
            entry = new RecordingEntry { Id = session.Id };
            db.Sessions.Add(entry);
        }
        UpdateEntry(entry, session, deleted: false);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }, CancellationToken.None);

    public Task<IReadOnlyList<SessionSummary>> ListAsync(bool deleted = false, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<SessionSummary>>(async (db, token) =>
        {
            var rows = await db.Sessions.AsNoTracking().Where(entry => entry.IsDeleted == deleted)
                .OrderByDescending(entry => entry.StartedAtUtcTicks).ThenBy(entry => entry.Id)
                .Select(entry => new { entry.Id, entry.StartedAtUtcTicks, entry.StoppedAtUtcTicks, entry.Failed, entry.SegmentCount, entry.IsDeleted })
                .ToArrayAsync(token).ConfigureAwait(false);
            return rows.Select(entry => new SessionSummary(entry.Id, new DateTimeOffset(entry.StartedAtUtcTicks, TimeSpan.Zero),
                entry.StoppedAtUtcTicks is long stopped ? new DateTimeOffset(stopped, TimeSpan.Zero) : null,
                entry.Failed, entry.SegmentCount, entry.IsDeleted)).ToArray();
        }, cancellationToken);

    public Task<SessionDetails?> OpenAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        RunAsync<SessionDetails?>(async (db, token) =>
        {
            var entry = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(row => row.Id == sessionId, token).ConfigureAwait(false);
            if (entry is null)
                return null;
            var session = JsonSerializer.Deserialize<RecordingSession>(entry.SessionJson) ?? throw new InvalidDataException("Sessão inválida.");
            ValidateManifest(session, sessionId);
            var directory = entry.IsDeleted ? TrashDirectory(sessionId) : GetDirectory(sessionId);
            EnsureSafeDirectory(directory);
            var files = session.Segments.SelectMany(segment => new[]
            {
                new SessionAudioFile(segment.Number, AudioSourceKind.Microphone, segment.MicrophoneFile,
                    File.Exists(Path.Combine(directory, segment.MicrophoneFile))),
                new SessionAudioFile(segment.Number, AudioSourceKind.SystemAudio, segment.SystemAudioFile,
                    File.Exists(Path.Combine(directory, segment.SystemAudioFile)))
            }).ToArray();
            return new SessionDetails(session, directory, entry.IsDeleted, files);
        }, cancellationToken);

    public Task MoveToTrashAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        ChangeLocationAsync(sessionId, deleted: true, cancellationToken);

    public Task RestoreAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        ChangeLocationAsync(sessionId, deleted: false, cancellationToken);

    private Task ChangeLocationAsync(Guid sessionId, bool deleted, CancellationToken cancellationToken) => RunAsync(async (db, token) =>
    {
        EnsureInactive(sessionId);
        var entry = await db.Sessions.SingleOrDefaultAsync(row => row.Id == sessionId, token).ConfigureAwait(false)
            ?? throw new FileNotFoundException("Sessão não encontrada.");
        if (entry.IsDeleted == deleted)
            return true;
        var source = entry.IsDeleted ? TrashDirectory(sessionId) : GetDirectory(sessionId);
        var destination = deleted ? TrashDirectory(sessionId) : GetDirectory(sessionId);
        EnsureSafePath(_trash);
        EnsureSafeDirectory(source);
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("O destino já existe; os arquivos foram preservados.");
        if (!deleted && !Directory.Exists(source))
            throw new DirectoryNotFoundException("Os arquivos da sessão não estão disponíveis para restauração.");
        var moved = Directory.Exists(source);
        if (moved)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            Directory.Move(source, destination);
        }
        try
        {
            entry.IsDeleted = deleted;
            await db.SaveChangesAsync(token).ConfigureAwait(false);
        }
        catch
        {
            if (moved)
                Directory.Move(destination, source);
            throw;
        }
        return true;
    }, cancellationToken);

    public Task PurgeAsync(Guid sessionId, CancellationToken cancellationToken = default) => RunAsync(async (db, token) =>
    {
        EnsureInactive(sessionId);
        var entry = await db.Sessions.SingleOrDefaultAsync(row => row.Id == sessionId, token).ConfigureAwait(false);
        if (entry is null)
            return true;
        if (!entry.IsDeleted)
            throw new InvalidOperationException("Mova a sessão para a lixeira antes de excluí-la definitivamente.");
        var directory = TrashDirectory(sessionId);
        EnsureSafePath(_trash);
        EnsureSafeDirectory(directory);
        if (Directory.Exists(GetDirectory(sessionId)))
            throw new IOException("Existe uma cópia fora da lixeira; os arquivos foram preservados.");
        if (Directory.Exists(directory))
        {
            foreach (var file in Directory.GetFiles(directory))
                File.Delete(file);
            Directory.Delete(directory); // Flat, verified directory only; never recursively follow links.
        }
        db.Sessions.Remove(entry);
        await db.SaveChangesAsync(token).ConfigureAwait(false);
        return true;
    }, cancellationToken);

    private Task<T> RunAsync<T>(Func<RecordingDbContext, CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                await InitializeCoreAsync(cancellationToken).ConfigureAwait(false);
                await using var db = new RecordingDbContext(_options);
                return await operation(db, cancellationToken).ConfigureAwait(false);
            }
            finally { _gate.Release(); }
        }, cancellationToken);

    private async Task InitializeCoreAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
            return;
        Directory.CreateDirectory(_root);
        EnsureSafePath(_root);
        EnsureSafePath(_database);
        var leasePath = Path.Combine(_root, ".library.lock");
        EnsureSafePath(leasePath);
        _lease = new FileStream(leasePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var existingDatabase = File.Exists(_database);
            await using var db = new RecordingDbContext(_options);
            var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToArray();
            if (existingDatabase && pending.Length > 0)
                BackupDatabase();
            await db.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            _importResult = await ImportManifestsAsync(db, cancellationToken).ConfigureAwait(false);
            _initialized = true;
        }
        catch
        {
            _lease.Dispose();
            _lease = null;
            throw;
        }
    }

    private void BackupDatabase()
    {
        var directory = Path.Combine(_root, ".backups");
        EnsureSafeDirectory(directory);
        Directory.CreateDirectory(directory);
        var backup = Path.Combine(directory, $"library-{DateTime.UtcNow:yyyyMMddTHHmmss}-{Guid.NewGuid():N}.db");
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _database, Pooling = false }.ToString());
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backup, Pooling = false }.ToString());
        source.Open();
        destination.Open();
        source.BackupDatabase(destination);
    }

    private async Task<SessionImportResult> ImportManifestsAsync(RecordingDbContext db, CancellationToken token)
    {
        EnsureSafePath(_trash);
        var candidates = Directory.GetDirectories(_root).Select(path => (Path: path, Deleted: false)).ToList();
        if (Directory.Exists(_trash))
            candidates.AddRange(Directory.GetDirectories(_trash).Select(path => (Path: path, Deleted: true)));
        var imported = 0;
        var invalid = 0;
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(Path.GetFileName(candidate.Path), "N", out var id) || id == Guid.Empty)
                continue;
            try
            {
                EnsureSafeDirectory(candidate.Path);
                var manifest = Path.Combine(candidate.Path, "session.json");
                if (Directory.Exists(GetDirectory(id)) && Directory.Exists(TrashDirectory(id)))
                    throw new InvalidDataException("Sessão duplicada entre biblioteca e lixeira.");
                var size = new FileInfo(manifest).Length;
                if (size > 16 * 1024 * 1024)
                    throw new InvalidDataException("Manifesto excede o limite de importação.");
                var json = await File.ReadAllTextAsync(manifest, token).ConfigureAwait(false);
                var session = JsonSerializer.Deserialize<RecordingSession>(json) ?? throw new InvalidDataException("Manifesto vazio.");
                ValidateManifest(session, id);
                var entry = await db.Sessions.FindAsync([id], token).ConfigureAwait(false);
                if (entry is null)
                {
                    entry = new RecordingEntry { Id = id };
                    db.Sessions.Add(entry);
                    imported++;
                }
                UpdateEntry(entry, session, candidate.Deleted);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                invalid++;
            }
        }
        await db.SaveChangesAsync(token).ConfigureAwait(false);
        return new SessionImportResult(imported, invalid);
    }

    private static void UpdateEntry(RecordingEntry entry, RecordingSession session, bool deleted)
    {
        entry.StartedAtUtcTicks = session.StartedAt.UtcTicks;
        entry.StoppedAtUtcTicks = session.StoppedAt?.UtcTicks;
        entry.Failed = session.Failed;
        entry.SegmentCount = session.Segments.Count;
        entry.IsDeleted = deleted;
        entry.SessionJson = JsonSerializer.Serialize(session);
    }

    private static void ValidateManifest(RecordingSession session, Guid expectedId)
    {
        if (session.Id != expectedId || session.Id == Guid.Empty || session.Segments is null ||
            session.StartedAt == default || string.IsNullOrWhiteSpace(session.MicrophoneDeviceId) || string.IsNullOrWhiteSpace(session.SystemAudioDeviceId))
            throw new InvalidDataException("Identidade ou metadados inválidos.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < session.Segments.Count; index++)
        {
            var segment = session.Segments[index];
            if (segment is null || segment.Number != index + 1)
                throw new InvalidDataException("Sequência de segmentos inválida.");
            foreach (var name in new[] { segment.MicrophoneFile, segment.SystemAudioFile })
            {
                if (string.IsNullOrWhiteSpace(name) || name != Path.GetFileName(name) ||
                    name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                    !name.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) || !names.Add(name))
                    throw new InvalidDataException("Nome de arquivo de áudio inválido.");
            }
        }
    }

    private static void EnsureSafePath(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Links não são permitidos na biblioteca.");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    private static void EnsureSafeDirectory(string directory)
    {
        EnsureSafePath(directory);
        if (!Directory.Exists(directory))
            return;
        foreach (var entry in Directory.GetFileSystemEntries(directory))
        {
            var attributes = File.GetAttributes(entry);
            if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new IOException("A pasta da sessão contém links ou subpastas; seus arquivos foram preservados.");
        }
    }

    private string TrashDirectory(Guid sessionId) => Path.Combine(_trash, sessionId.ToString("N"));

    private void EnsureInactive(Guid sessionId)
    {
        if (_activeSession == sessionId)
            throw new InvalidOperationException("Encerre a gravação antes de alterar esta sessão.");
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
                return;
            _disposed = true;
            _lease?.Dispose();
            _lease = null;
        }
        finally { _gate.Release(); }
    }
}
