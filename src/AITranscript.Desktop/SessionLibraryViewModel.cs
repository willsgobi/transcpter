using System.Collections.ObjectModel;
using AITranscript.Application;
using AITranscript.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AITranscript.Desktop;

public sealed class SessionLibraryViewModel : ObservableObject, IDisposable
{
    private readonly IRecordingLibrary _library;
    private readonly RecordingController _controller;
    private readonly SynchronizationContext _context;
    private bool _isReady;
    private bool _isBusy;
    private bool _showTrash;
    private bool _disposed;
    private SessionListItem? _selectedSession;
    private SessionDetails? _details;
    private Guid? _pendingDeletion;
    private bool _pendingPurge;
    private string? _error;
    private string? _importNotice;

    public SessionLibraryViewModel(IRecordingLibrary library, RecordingController controller)
    {
        _library = library;
        _controller = controller;
        _context = SynchronizationContext.Current ?? new SynchronizationContext();
        RefreshCommand = new AsyncRelayCommand(() => RunAsync(RefreshAsync), () => CanManage);
        ToggleTrashCommand = new AsyncRelayCommand(() => RunAsync(async () =>
        {
            ShowTrash = !ShowTrash;
            await RefreshAsync();
        }), () => CanManage && IsReady);
        OpenCommand = new AsyncRelayCommand(() => RunAsync(OpenSelectedAsync), () => CanManage && SelectedSession is not null);
        DeleteCommand = new RelayCommand(PrepareDeletion, () => CanManage && SelectedSession is not null);
        ConfirmDeleteCommand = new AsyncRelayCommand(() => RunAsync(ConfirmDeletionAsync), () => CanManage && HasPendingDeletion);
        CancelDeleteCommand = new RelayCommand(CancelDeletion);
        RestoreCommand = new AsyncRelayCommand(() => RunAsync(async () =>
        {
            await _library.RestoreAsync(SelectedSession!.Summary.Id);
            await RefreshAsync();
        }), () => CanManage && SelectedSession?.Summary.IsDeleted == true);
        _controller.StateChanged += OnRecordingStateChanged;
    }

    public ObservableCollection<SessionListItem> Sessions { get; } = [];
    public IAsyncRelayCommand RefreshCommand { get; }
    public IAsyncRelayCommand ToggleTrashCommand { get; }
    public IAsyncRelayCommand OpenCommand { get; }
    public IRelayCommand DeleteCommand { get; }
    public IAsyncRelayCommand ConfirmDeleteCommand { get; }
    public IRelayCommand CancelDeleteCommand { get; }
    public IAsyncRelayCommand RestoreCommand { get; }

    public bool IsReady
    {
        get => _isReady;
        private set { if (SetProperty(ref _isReady, value)) NotifyCommands(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set { if (SetProperty(ref _isBusy, value)) NotifyCommands(); }
    }

    public bool CanManage => !IsBusy && !_disposed && _controller.State is RecordingState.Idle or RecordingState.Faulted;
    public bool CanSelectSession => CanManage && !HasPendingDeletion;
    public bool HasPendingDeletion => _pendingDeletion.HasValue;
    public bool HasError => !string.IsNullOrWhiteSpace(Error);
    public bool HasDetails => Details is not null;
    public string ToggleTrashText => ShowTrash ? "Ver biblioteca" : "Ver lixeira";
    public string DeleteText => ShowTrash ? "Excluir definitivamente" : "Mover para lixeira";
    public string RetentionNotice => "Retenção manual: nada expira automaticamente. Encerre a gravação para gerenciar sessões. Backups locais do catálogo podem preservar metadados.";
    public string DeletionPrompt => _pendingPurge
        ? "Excluir definitivamente todos os arquivos desta sessão? Esta ação não pode ser desfeita."
        : "Mover esta sessão para a lixeira? Os arquivos serão preservados até a exclusão definitiva.";
    public string? DetailsWarning => Details?.IsIncomplete == true
        ? "Sessão incompleta, com falha ou com arquivos ausentes. Os WAVs parciais foram preservados; seus cabeçalhos podem precisar de reparo."
        : null;
    public string? ImportNotice => _importNotice;

    public bool ShowTrash
    {
        get => _showTrash;
        private set
        {
            if (!SetProperty(ref _showTrash, value))
                return;
            OnPropertyChanged(nameof(ToggleTrashText));
            OnPropertyChanged(nameof(DeleteText));
        }
    }

    public string? Error
    {
        get => _error;
        private set { if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HasError)); }
    }

    public SessionListItem? SelectedSession
    {
        get => _selectedSession;
        set
        {
            if (!SetProperty(ref _selectedSession, value))
                return;
            CancelDeletion();
            Details = null;
            NotifyCommands();
        }
    }

    public SessionDetails? Details
    {
        get => _details;
        private set
        {
            if (!SetProperty(ref _details, value))
                return;
            OnPropertyChanged(nameof(HasDetails));
            OnPropertyChanged(nameof(DetailsWarning));
        }
    }

    private async Task RefreshAsync()
    {
        CancelDeletion();
        if (!IsReady)
        {
            var report = await _library.InitializeAsync();
            _importNotice = $"Importação local: {report.ImportedCount} novas sessões; {report.InvalidCount} manifestos ignorados. Arquivos originais preservados.";
            OnPropertyChanged(nameof(ImportNotice));
            IsReady = true;
        }
        var sessions = await _library.ListAsync(ShowTrash);
        SelectedSession = null;
        Details = null;
        Sessions.Clear();
        foreach (var session in sessions)
            Sessions.Add(new SessionListItem(session));
    }

    private async Task OpenSelectedAsync()
    {
        Details = await _library.OpenAsync(SelectedSession!.Summary.Id);
        if (Details is null)
            Error = "A sessão não está mais disponível. Atualize a biblioteca.";
    }

    private void PrepareDeletion()
    {
        if (SelectedSession is null)
            return;
        _pendingDeletion = SelectedSession.Summary.Id;
        _pendingPurge = SelectedSession.Summary.IsDeleted;
        OnPropertyChanged(nameof(HasPendingDeletion));
        OnPropertyChanged(nameof(DeletionPrompt));
        NotifyCommands();
    }

    private async Task ConfirmDeletionAsync()
    {
        var id = _pendingDeletion!.Value;
        if (_pendingPurge)
            await _library.PurgeAsync(id);
        else
            await _library.MoveToTrashAsync(id);
        CancelDeletion();
        await RefreshAsync();
    }

    private void CancelDeletion()
    {
        _pendingDeletion = null;
        OnPropertyChanged(nameof(HasPendingDeletion));
        NotifyCommands();
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (!CanManage)
            return;
        IsBusy = true;
        Error = null;
        try { await operation(); }
        catch (Exception)
        {
            Error = "Não foi possível acessar ou alterar a biblioteca. Verifique permissões, espaço em disco e se outra instância está aberta. Os arquivos existentes foram preservados quando possível.";
        }
        finally { IsBusy = false; }
    }

    private void OnRecordingStateChanged(object? sender, EventArgs args) => _context.Post(_ =>
    {
        if (_disposed)
            return;
        CancelDeletion();
        NotifyCommands();
    }, null);

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanManage));
        OnPropertyChanged(nameof(CanSelectSession));
        RefreshCommand.NotifyCanExecuteChanged();
        ToggleTrashCommand.NotifyCanExecuteChanged();
        OpenCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        ConfirmDeleteCommand.NotifyCanExecuteChanged();
        RestoreCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _disposed = true;
        _controller.StateChanged -= OnRecordingStateChanged;
    }
}

public sealed record SessionListItem(SessionSummary Summary)
{
    public string Title => Summary.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
    public string Description => $"{Summary.SegmentCount} segmento(s) · {(Summary.StoppedAt is null ? "Interrompida" : Summary.Failed ? "Com falha" : "Concluída")}";
}
