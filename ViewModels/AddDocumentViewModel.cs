using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AddDocumentViewModel(
    ContainerWithDetailDto container, ContainerDocumentOperation operation, IApiService apiService,
    ITaskExecutionService tasks, ICommandFactory commands, Func<string?> pickFile,
    Func<int, Task<string?>>? saveIssueWord = null) : ViewModelBase
{
    private readonly string _searchKey = $"container-operation-documents-{Guid.NewGuid()}";
    private readonly CancellationTokenSource _windowLifetime = new();
    private IReadOnlyList<DocumentDto> _documents = [];
    private IReadOnlyList<DocumentTypeDto> _documentTypes = [];
    private DocumentDto? _selectedDocument;
    private DocumentTypeDto? _selectedDocumentType;
    private RelayCommand? _pickFileCommand;
    private AsyncRelayCommand? _saveCommand;
    private AsyncRelayCommand? _generateWordCommand;
    private string _documentFilter = string.Empty;
    private string _filePath = string.Empty;
    private string _description = string.Empty;
    private string _count = string.Empty;
    private int _mode;
    private bool _isSearching;
    private bool _isLoadingTypes;
    private bool _typesLoaded;
    private bool _isSaving;
    private bool _isGeneratingWord;
    private bool? _dialogResult;
    private string _searchError = string.Empty;
    private string _typesError = string.Empty;
    private string _errorMessage = string.Empty;
    private string _wordStatus = string.Empty;

    public string Title => operation switch
    {
        ContainerDocumentOperation.Reserve => "Резервирование",
        ContainerDocumentOperation.Issue => "Выдача",
        _ => "Отмена резервирования"
    };
    public string ContainerTitle => $"Контейнер №{container.DisplayName} · {container.ElementName}";
    public bool NeedsCount => operation != ContainerDocumentOperation.CancelReservation;
    public bool CanGenerateWord => operation == ContainerDocumentOperation.Issue && saveIssueWord is not null;
    public string CountHint => NeedsCount
        ? $"Доступно: {container.Count} шт."
        : $"Будет снят резерв со всех {container.Count} шт. в контейнере.";

    public IReadOnlyList<DocumentDto> Documents
    {
        get => _documents;
        private set => Set(ref _documents, value);
    }
    public IReadOnlyList<DocumentTypeDto> DocumentTypes
    {
        get => _documentTypes;
        private set => Set(ref _documentTypes, value);
    }
    public DocumentDto? SelectedDocument
    {
        get => _selectedDocument;
        set => Set(ref _selectedDocument, value);
    }
    public DocumentTypeDto? SelectedDocumentType
    {
        get => _selectedDocumentType;
        set => Set(ref _selectedDocumentType, value);
    }
    public string DocumentFilter
    {
        get => _documentFilter;
        set => Set(ref _documentFilter, value);
    }
    public string Description
    {
        get => _description;
        set => Set(ref _description, value);
    }
    public string Count
    {
        get => _count;
        set => Set(ref _count, value);
    }
    public int Mode
    {
        get => _mode;
        set => Set(ref _mode, value);
    }
    public string FileName => string.IsNullOrEmpty(_filePath) ? "Файл не выбран" : Path.GetFileName(_filePath);
    public bool IsSaving
    {
        get => _isSaving;
        private set => Set(ref _isSaving, value);
    }
    public bool IsGeneratingWord
    {
        get => _isGeneratingWord;
        private set => Set(ref _isGeneratingWord, value);
    }
    public bool CanEdit => !IsSaving && !IsGeneratingWord;
    public bool IsBusy => !CanEdit;
    public string WordStatus
    {
        get => _wordStatus;
        private set => Set(ref _wordStatus, value);
    }
    public bool HasWordStatus => WordStatus.Length > 0;
    public bool? DialogResult
    {
        get => _dialogResult;
        private set => Set(ref _dialogResult, value);
    }
    public string ErrorMessage
    {
        get => _errorMessage;
        private set => Set(ref _errorMessage, value);
    }
    public string SearchStatus => _isSearching ? "Загрузка документов…"
        : _searchError.Length > 0 ? _searchError
        : Documents.Count == 0 ? "Документы не найдены" : string.Empty;
    public string TypesStatus => _isLoadingTypes ? "Загрузка типов документов…" : _typesError;
    public ICommand PickFileCommand => _pickFileCommand ??= commands.CreateCommand(ChooseFile);
    public ICommand GenerateWordCommand => _generateWordCommand ??= commands.CreateCommand(
        GenerateWordAsync, "Создание заявки Word", message => ErrorMessage = message,
        () => CanGenerateWord && CanEdit && TryReadCount(out _));
    public ICommand SaveCommand => _saveCommand ??= commands.CreateCommand(
        SaveAsync, Title, message => ErrorMessage = message, () => CanEdit && (Mode == 0
            ? SelectedDocument is { Id: > 0 }
            : _filePath.Length > 0 && SelectedDocumentType is { Id: > 0 }));

    public void Load() => SearchDocuments(0);

    public void Close()
    {
        tasks.CancelDebounce(_searchKey);
        _windowLifetime.Cancel();
        _windowLifetime.Dispose();
    }

    private void SearchDocuments(int delayMs)
    {
        SelectedDocument = null;
        Documents = [];
        _searchError = string.Empty;
        _isSearching = true;
        OnPropertyChanged(nameof(SearchStatus));

        string filter = DocumentFilter;
        _ = tasks.ExecuteWithDebounceAsync(_searchKey, async token =>
        {
            var documents = await apiService.GetDocumentsAsync(null, filter, token);
            token.ThrowIfCancellationRequested();
            Documents = documents;
            CompleteSearch(string.Empty);
        }, delayMs, "Загрузка документов", CompleteSearch);
    }

    private void CompleteSearch(string error)
    {
        _isSearching = false;
        _searchError = error;
        OnPropertyChanged(nameof(SearchStatus));
    }

    private async Task LoadTypesAsync()
    {
        _isLoadingTypes = true;
        _typesError = string.Empty;
        OnPropertyChanged(nameof(TypesStatus));
        CancellationToken token = _windowLifetime.Token;
        await tasks.ExecuteAsync(async () =>
        {
            var types = await apiService.GetDocumentTypesAsync(token);
            if (token.IsCancellationRequested) return;
            DocumentTypes = types;
            _typesLoaded = true;
        }, "Загрузка типов документов", message =>
        {
            if (!token.IsCancellationRequested) _typesError = message;
        });
        _isLoadingTypes = false;
        if (!token.IsCancellationRequested) OnPropertyChanged(nameof(TypesStatus));
    }

    private void ChooseFile()
    {
        if (pickFile() is { Length: > 0 } path)
        {
            _filePath = path;
            OnPropertyChanged(nameof(FileName));
        }
    }

    private bool TryReadCount(out int amount) =>
        int.TryParse(Count, out amount) && amount > 0 && amount <= container.Count;

    private async Task GenerateWordAsync()
    {
        if (saveIssueWord is null || !TryReadCount(out int amount)) return;

        WordStatus = ErrorMessage = string.Empty;
        IsGeneratingWord = true;
        try { WordStatus = await saveIssueWord(amount) ?? string.Empty; }
        finally { IsGeneratingWord = false; }
    }

    private async Task SaveAsync()
    {
        ErrorMessage = string.Empty;
        int? count = null;
        if (NeedsCount)
        {
            if (!TryReadCount(out int enteredCount))
            {
                ErrorMessage = $"Укажите целое количество от 1 до {container.Count}.";
                return;
            }
            count = enteredCount;
        }

        ContainerOperationDocument document = Mode == 0
            ? new(SelectedDocument)
            : new(null, _filePath, SelectedDocumentType?.Id, Description.Trim());
        try
        {
            IsSaving = true;
            await apiService.ApplyContainerOperationAsync(operation, container.Id, count, document);
        }
        finally
        {
            IsSaving = false;
        }
        DialogResult = true;
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(DocumentFilter):
                SearchDocuments(250);
                break;
            case nameof(Mode):
                if (Mode == 1 && !_typesLoaded && !_isLoadingTypes) _ = LoadTypesAsync();
                _saveCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(SelectedDocument):
            case nameof(SelectedDocumentType):
            case nameof(FileName):
                _saveCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(IsSaving):
            case nameof(IsGeneratingWord):
                OnPropertyChanged(nameof(CanEdit));
                OnPropertyChanged(nameof(IsBusy));
                _saveCommand?.RaiseCanExecuteChanged();
                _generateWordCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(Count):
                _generateWordCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(WordStatus):
                OnPropertyChanged(nameof(HasWordStatus));
                break;
        }
    }
}
