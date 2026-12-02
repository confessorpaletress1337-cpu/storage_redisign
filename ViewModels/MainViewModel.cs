using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class MainViewModel : ViewModelBase
{
    private const string ContainerLoadKey = "main-containers";
    private const string DocumentSearchKey = "main-documents";
    private const string HistoryLoadKey = "main-container-history";
    private const string ElementPropertiesLoadKey = "main-element-properties";
    private const string ContainerLoadOperation = "Загрузка контейнеров";
    private const int ContainerSearchDelayMs = 500;

    private readonly IApiService _apiService;
    private readonly IAuthStateService _authState;
    private readonly IThemeService _themeService;
    private readonly ITaskExecutionService _taskExecutionService;
    private readonly ICommandFactory _commandFactory;
    private readonly IContainerHistoryGraphLayoutService _historyLayout;
    private readonly IContainerDialogService _containerDialogs;
    private readonly IExcelExportService _excelExportService;
    private AsyncRelayCommand? _refreshCommand;
    private RelayCommand? _clearFiltersCommand;
    private RelayCommand? _toggleThemeCommand;
    private AsyncRelayCommand? _openHistoryDocumentCommand;
    private AsyncRelayCommand? _openFilteredDocumentCommand;
    private AsyncRelayCommand? _exportExcelCommand;
    private RelayCommand? _openPriceEditorCommand;
    private RelayCommand? _copyElementNameCommand;
    private RelayCommand? _cancelPriceEditCommand;
    private AsyncRelayCommand? _savePriceCommand;
    private AsyncRelayCommand? _reserveContainerCommand;
    private AsyncRelayCommand? _issueContainerCommand;
    private AsyncRelayCommand? _cancelReservationCommand;
    private AsyncRelayCommand? _editContainerCommand;
    private AsyncRelayCommand? _openAddContainerCommand;
    private AsyncRelayCommand? _openAddElementCommand;
    private AsyncRelayCommand? _openConstructorCommand;
    private AsyncRelayCommand? _openAdminPanelCommand;
    private AsyncRelayCommand? _showContainersCommand;
    private ViewModelBase? _workspacePage;
    private bool _isWorkspaceConfirmationOpen;

    private ContainerWithDetailDto? _selectedContainer;
    private ContainerWithDetailDto? _priceTarget;
    private string _priceInput = string.Empty;
    private int _priceModeIndex;
    private bool _isSavingPrice;
    private bool _isRunningContainerAction;
    private string _priceError = string.Empty;
    private ContainerHistoryGraphViewModel _historyGraph = ContainerHistoryGraphViewModel.Empty;
    private bool _isHistoryLoading;
    private string _historyError = string.Empty;
    private ElementPropertiesDto? _elementProperties;
    private bool _isElementPropertiesLoading;
    private string _elementPropertiesError = string.Empty;
    private string _containerNumberFilter = string.Empty;
    private string _articleFilter = string.Empty;
    private string _elementFilter = string.Empty;
    private string _cellFilter = string.Empty;
    private string _descriptionFilter = string.Empty;
    private string _documentNameFilter = string.Empty;
    private bool _showReservedOnly;
    private bool _showDefectedOnly;
    private bool _isLoading;
    private string _errorMessage = string.Empty;
    private DocumentTypeDto? _selectedDocumentType;
    private DocumentDto? _selectedDocument;
    private bool _clearingFilters;
    private bool _refreshCountersPending = true;
    private int? _countersDocumentId;

    public MainViewModel(
        IApiService apiService,
        IAuthStateService authState,
        IThemeService themeService,
        ITaskExecutionService taskExecutionService,
        ICommandFactory commandFactory,
        IContainerHistoryGraphLayoutService historyLayout,
        IContainerDialogService containerDialogs,
        IExcelExportService excelExportService)
    {
        _apiService = apiService;
        _authState = authState;
        _themeService = themeService;
        _taskExecutionService = taskExecutionService;
        _commandFactory = commandFactory;
        _historyLayout = historyLayout;
        _containerDialogs = containerDialogs;
        _excelExportService = excelExportService;

        ContainersView = CollectionViewSource.GetDefaultView(Containers);
    }

    public ObservableCollection<ContainerWithDetailDto> Containers { get; } = [];
    public ObservableCollection<DocumentTypeDto> DocumentTypes { get; } = [];
    public ObservableCollection<DocumentDto> Documents { get; } = [];
    public ICollectionView ContainersView { get; }

    public ICommand RefreshCommand => _refreshCommand ??=
        _commandFactory.CreateCommand(LoadAsync, ContainerLoadOperation, ShowError, () => !IsLoading);

    public ICommand ClearFiltersCommand => _clearFiltersCommand ??=
        _commandFactory.CreateCommand(ClearFilters, HasFilters);

    public ICommand ToggleThemeCommand => _toggleThemeCommand ??=
        _commandFactory.CreateCommand(ToggleTheme);

    public ICommand OpenHistoryDocumentCommand => _openHistoryDocumentCommand ??=
        _commandFactory.CreateCommand<ContainerHistoryViewModel>(
            OpenHistoryDocumentAsync, "Открытие документа из истории", ShowError, item => item.HasDocument);

    public ICommand OpenFilteredDocumentCommand => _openFilteredDocumentCommand ??=
        _commandFactory.CreateCommand<DocumentDto>(
            document => OpenDocumentAsync(document.Id), "Открытие документа", ShowError, document => document.Id > 0);

    public ICommand ExportExcelCommand => _exportExcelCommand ??=
        _commandFactory.CreateCommand(ExportExcelAsync, "Экспорт в Excel", ShowError,
            () => IsRegistryVisible && !IsLoading && !ContainersView.IsEmpty);

    public ICommand OpenPriceEditorCommand => _openPriceEditorCommand ??=
        _commandFactory.CreateCommand(OpenPriceEditor, () => SelectedContainer is not null && CanStartContainerAction);

    public ICommand CopyElementNameCommand => _copyElementNameCommand ??=
        _commandFactory.CreateCommand(CopyElementName, CanCopyElementName);

    public ICommand CancelPriceEditCommand => _cancelPriceEditCommand ??=
        _commandFactory.CreateCommand(ClosePriceEditor, () => IsPriceEditorOpen && !IsSavingPrice);

    public ICommand SavePriceCommand => _savePriceCommand ??=
        _commandFactory.CreateCommand(SavePriceAsync, "Установка цены", ShowPriceError,
            () => IsPriceEditorOpen && !IsLoading && !IsSavingPrice);

    public ICommand ReserveContainerCommand => _reserveContainerCommand ??=
        _commandFactory.CreateCommand(() => RunDocumentOperationAsync(ContainerDocumentOperation.Reserve),
            "Резервирование", ShowError, () => CanStartContainerAction && CanReserveSelectedContainer);

    public ICommand IssueContainerCommand => _issueContainerCommand ??=
        _commandFactory.CreateCommand(() => RunDocumentOperationAsync(ContainerDocumentOperation.Issue),
            "Выдача", ShowError, () => CanStartContainerAction && IsSelectedContainerActive);

    public ICommand CancelReservationCommand => _cancelReservationCommand ??=
        _commandFactory.CreateCommand(() => RunDocumentOperationAsync(ContainerDocumentOperation.CancelReservation),
            "Отмена резервирования", ShowError, () => CanStartContainerAction && CanCancelSelectedReservation);

    public ICommand EditContainerCommand => _editContainerCommand ??=
        _commandFactory.CreateCommand(() => RunContainerActionAsync(_containerDialogs.ShowEdit),
            "Редактирование контейнера", ShowError, () => CanStartContainerAction && CanEditSelectedContainer);

    public ICommand OpenAddContainerCommand => _openAddContainerCommand ??=
        _commandFactory.CreateCommand(OpenAddContainerAsync, "Открытие формы контейнера", ShowError,
            CanOpenWorkspacePage<AddContainerViewModel>);

    public ICommand OpenAddElementCommand => _openAddElementCommand ??=
        _commandFactory.CreateCommand(OpenAddElementAsync, "Открытие формы элемента", ShowError,
            CanOpenWorkspacePage<AddElementViewModel>);

    public ICommand OpenConstructorCommand => _openConstructorCommand ??=
        _commandFactory.CreateCommand(OpenConstructorAsync, "Открытие конструктора", ShowError,
            CanOpenWorkspacePage<ConstructorViewModel>);

    public ICommand OpenAdminPanelCommand => _openAdminPanelCommand ??=
        _commandFactory.CreateCommand(OpenAdminPanelAsync, "Открытие администрирования", ShowError, CanOpenAdminPanel);

    public ICommand ShowContainersCommand => _showContainersCommand ??=
        _commandFactory.CreateCommand(CloseWorkspacePageAsync, "Возврат к контейнерам", ShowError,
            () => !IsRegistryVisible && !IsWorkspaceSaving && !IsWorkspaceConfirmationOpen);

    public ViewModelBase? WorkspacePage
    {
        get => _workspacePage;
        private set => Set(ref _workspacePage, value);
    }

    public AddContainerViewModel? AddContainerPage => WorkspacePage as AddContainerViewModel;
    public bool IsRegistryVisible => WorkspacePage is null;
    public bool IsAddingContainer => WorkspacePage is AddContainerViewModel;
    public bool IsAddingElement => WorkspacePage is AddElementViewModel;
    public bool IsConstructorOpen => WorkspacePage is ConstructorViewModel;
    public bool IsAdminPanelOpen => WorkspacePage is AdminPanelViewModel;
    public bool CanAccessAdministration =>
        _authState.IsAuthenticated && string.Equals(Permission, "Admin", StringComparison.OrdinalIgnoreCase);
    public bool IsWorkspaceConfirmationOpen
    {
        get => _isWorkspaceConfirmationOpen;
        private set => Set(ref _isWorkspaceConfirmationOpen, value);
    }

    public bool IsWorkspaceSaving => WorkspacePage switch
    {
        AddContainerViewModel page => page.IsSaving,
        AddElementViewModel page => page.IsSaving,
        ConstructorViewModel page => page.IsSaving,
        AdminPanelViewModel page => page.IsSaving,
        _ => false
    };

    private bool CanOpenWorkspacePage<T>() where T : ViewModelBase =>
        WorkspacePage is not T && !IsWorkspaceSaving && !IsWorkspaceConfirmationOpen && !IsSavingPrice && !_isRunningContainerAction
        && (!IsRegistryVisible || !IsLoading);

    private bool CanOpenAdminPanel() => CanAccessAdministration && CanOpenWorkspacePage<AdminPanelViewModel>();

    private async Task<bool> ConfirmWorkspaceNavigationAsync()
    {
        if (IsWorkspaceSaving || IsWorkspaceConfirmationOpen) return false;
        bool hasDraft = WorkspacePage switch
        {
            AddContainerViewModel page => page.HasUnsavedChanges,
            AddElementViewModel page => page.HasUnsavedChanges,
            ConstructorViewModel page => page.HasUnsavedChanges,
            AdminPanelViewModel page => page.HasUnsavedChanges,
            _ => false
        };
        if (!hasDraft) return true;

        IsWorkspaceConfirmationOpen = true;
        try
        {
            return await _containerDialogs.ConfirmDiscardChangesAsync();
        }
        finally
        {
            IsWorkspaceConfirmationOpen = false;
        }
    }

    public bool IsSelectedContainerActive => SelectedContainer is { IsActive: 1 };
    public bool CanReserveSelectedContainer => SelectedContainer is { IsActive: 1, IsReserved: 0 };
    public bool CanCancelSelectedReservation => SelectedContainer is { IsActive: 1, IsReserved: 1 };
    public bool CanEditSelectedContainer => SelectedContainer is { IsActive: 1, ParentId: null } container
        && !Containers.Any(row => row.ParentId == container.Id);

    private bool CanStartContainerAction =>
        !IsLoading && !IsSavingPrice && !IsPriceEditorOpen && !_isRunningContainerAction;

    public string Username => _authState.Username ?? "Пользователь";
    public string Permission => _authState.Permission;
    public bool IsDarkTheme => _themeService.IsDarkTheme;

    public ContainerWithDetailDto? SelectedContainer
    {
        get => _selectedContainer;
        set => Set(ref _selectedContainer, value);
    }

    public bool IsPriceEditorOpen => _priceTarget is not null;
    public bool CanEditPriceInputs => !IsSavingPrice;
    public bool HasPriceError => !string.IsNullOrEmpty(PriceError);

    public string PriceInput
    {
        get => _priceInput;
        set => Set(ref _priceInput, value);
    }

    public int PriceModeIndex
    {
        get => _priceModeIndex;
        set => Set(ref _priceModeIndex, value);
    }

    public bool IsSavingPrice
    {
        get => _isSavingPrice;
        private set => Set(ref _isSavingPrice, value);
    }

    public string PriceError
    {
        get => _priceError;
        private set => Set(ref _priceError, value);
    }

    public ContainerHistoryGraphViewModel HistoryGraph
    {
        get => _historyGraph;
        private set => Set(ref _historyGraph, value);
    }

    public bool IsHistoryLoading
    {
        get => _isHistoryLoading;
        private set => Set(ref _isHistoryLoading, value);
    }

    public string HistoryError
    {
        get => _historyError;
        private set => Set(ref _historyError, value);
    }

    public bool HasHistory => HistoryGraph.SourceItems.Count > 0;

    public string HistoryStatus => !string.IsNullOrEmpty(HistoryError) ? HistoryError
        : SelectedContainer is null ? "Выберите контейнер"
        : HasHistory ? string.Empty : "Нет записей в истории";

    public ElementPropertiesDto? ElementProperties
    {
        get => _elementProperties;
        private set => Set(ref _elementProperties, value);
    }

    public bool IsElementPropertiesLoading
    {
        get => _isElementPropertiesLoading;
        private set => Set(ref _isElementPropertiesLoading, value);
    }

    public string ElementPropertiesError
    {
        get => _elementPropertiesError;
        private set => Set(ref _elementPropertiesError, value);
    }

    public string ElementSubtypeDisplay => !string.IsNullOrWhiteSpace(ElementProperties?.ElementSubtypeName)
        ? ElementProperties.ElementSubtypeName
        : SelectedContainer?.ElementSubtype ?? "—";

    public string ElementPropertiesText
    {
        get
        {
            if (IsElementPropertiesLoading)
                return "Загрузка характеристик…";
            if (!string.IsNullOrEmpty(ElementPropertiesError))
                return ElementPropertiesError;
            if (SelectedContainer is null)
                return "Выберите контейнер";

            string? properties = ElementProperties?.FormattedText?.Trim();
            string? description = ElementProperties?.ElementDescription?.Trim();
            if (string.IsNullOrEmpty(description))
                return string.IsNullOrEmpty(properties) ? "Характеристики не указаны" : properties;

            return string.IsNullOrEmpty(properties)
                ? $"Описание элемента: {description}"
                : $"{properties}\n\nОписание элемента: {description}";
        }
    }

    public string ContainerNumberFilter
    {
        get => _containerNumberFilter;
        set => Set(ref _containerNumberFilter, value);
    }

    public string ArticleFilter
    {
        get => _articleFilter;
        set => Set(ref _articleFilter, value);
    }

    public string ElementFilter
    {
        get => _elementFilter;
        set => Set(ref _elementFilter, value);
    }

    public string CellFilter
    {
        get => _cellFilter;
        set => Set(ref _cellFilter, value);
    }

    public string DescriptionFilter
    {
        get => _descriptionFilter;
        set => Set(ref _descriptionFilter, value);
    }

    public string DocumentNameFilter
    {
        get => _documentNameFilter;
        set => Set(ref _documentNameFilter, value);
    }

    public DocumentTypeDto? SelectedDocumentType
    {
        get => _selectedDocumentType;
        set => Set(ref _selectedDocumentType, value);
    }

    public DocumentDto? SelectedDocument
    {
        get => _selectedDocument;
        set => Set(ref _selectedDocument, value);
    }

    public bool HasSelectedDocumentType => SelectedDocumentType is not null;

    public bool ShowReservedOnly
    {
        get => _showReservedOnly;
        set => Set(ref _showReservedOnly, value);
    }

    public bool ShowDefectedOnly
    {
        get => _showDefectedOnly;
        set => Set(ref _showDefectedOnly, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set => Set(ref _isLoading, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => Set(ref _errorMessage, value);
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public int TotalCount { get; private set; }
    public int AvailableCount { get; private set; }
    public int ReservedCount { get; private set; }
    public int DefectedCount { get; private set; }

    public Task LoadInitialAsync() => LoadAsync();

    public Task LoadAsync() => ReloadContainersAsync();

    private Task ReloadContainersAsync(ContainerWithDetailDto? changedContainer = null, int? createdContainerId = null)
    {
        _refreshCountersPending = true;
        return ScheduleContainerLoad(0, changedContainer, createdContainerId);
    }

    private Task ScheduleContainerLoad(int delayMs, ContainerWithDetailDto? changedContainer = null, int? createdContainerId = null) =>
        _taskExecutionService.ExecuteWithDebounceAsync(
            ContainerLoadKey, token => LoadContainersAsync(token, changedContainer, createdContainerId),
            delayMs, ContainerLoadOperation, ShowError);

    private async Task LoadContainersAsync(CancellationToken cancellationToken, ContainerWithDetailDto? changedContainer, int? createdContainerId)
    {
        try
        {
            IsLoading = true;
            ErrorMessage = string.Empty;

            int? documentId = SelectedDocument?.Id;
            SortRequestDto request = BuildContainerRequest(documentId);
            IReadOnlyList<ContainerWithDetailDto> loaded =
                await _apiService.GetContainersAsync(request, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            if (DocumentTypes.Count == 0)
            {
                IReadOnlyList<DocumentTypeDto> documentTypes =
                    await _apiService.GetDocumentTypesAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                foreach (DocumentTypeDto documentType in documentTypes)
                {
                    DocumentTypes.Add(documentType);
                }
            }

            int? selectedId = SelectedContainer?.Id;
            Containers.Clear();
            foreach (ContainerWithDetailDto container in loaded)
            {
                Containers.Add(container);
            }

            var visibleContainers = ContainersView.Cast<ContainerWithDetailDto>();
            ContainerWithDetailDto? resultRow = createdContainerId is int newId
                ? visibleContainers.FirstOrDefault(container => container.Id == newId) : null;
            if (changedContainer is { Name: int name })
            {
                resultRow = loaded.Where(row => row.Name == name && row.IsActive == 1)
                    .OrderBy(row => row.IsReserved != changedContainer.IsReserved)
                    .ThenByDescending(row => row.Id)
                    .FirstOrDefault();
            }
            SelectedContainer = resultRow ?? (selectedId.HasValue
                ? visibleContainers.FirstOrDefault(container => container.Id == selectedId.Value)
                : null) ?? visibleContainers.FirstOrDefault();

            if (_refreshCountersPending || _countersDocumentId != documentId)
            {
                // Summary cards describe the full stock/document scope, not the current text or status filters.
                SortRequestDto summaryRequest = BuildContainerRequest(documentId, forCounters: true);
                var totals = summaryRequest.Filters == request.Filters
                    ? loaded
                    : await _apiService.GetContainersAsync(summaryRequest, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                _countersDocumentId = documentId;
                _refreshCountersPending = false;
                RefreshCounters(totals);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private SortRequestDto BuildContainerRequest(int? documentId, bool forCounters = false)
    {
        List<string> filters = [];
        int? article = !forCounters && int.TryParse(ArticleFilter, out int parsedArticle) ? parsedArticle : null;
        bool searchByArticle = documentId is null && article.HasValue;
        if (documentId is null)
        {
            filters.Add(searchByArticle ? "ActiveOrLastByName==true" : "IsActive==1");
        }

        if (!forCounters)
        {
            if (!ShowReservedOnly)
            {
                // Full issues are inactive but can still carry the reservation flag.
                filters.Add(searchByArticle ? "(IsReserved|IsActive)==0" : "IsReserved==0");
            }
            if (!ShowDefectedOnly)
            {
                filters.Add("IsDefected==0");
            }

            AddTextFilter("Element.Name@=*", ElementFilter);
            AddTextFilter("NameContains@=*", ContainerNumberFilter);
            if (article is int number)
            {
                filters.Add($"ArticleContains@=*{number.ToString(CultureInfo.InvariantCulture)}");
            }
            AddTextFilter("Cell.Name@=*", CellFilter);
            AddTextFilter("Description@=", DescriptionFilter);
        }

        if (documentId is int id)
        {
            filters.Add($"Operation.DocumentId=={id.ToString(CultureInfo.InvariantCulture)}");
            // The server compares pairs among the rows that survived the preceding filters.
            filters.Add("HidePairedRemainders==true");
        }

        return new SortRequestDto { Sorts = "-Name", Filters = string.Join(",", filters) };

        void AddTextFilter(string expression, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                filters.Add(expression + value.Trim().Replace(",", @"\,").Replace("|", @"\|"));
            }
        }
    }

    private bool HasFilters() =>
        !string.IsNullOrWhiteSpace(ContainerNumberFilter)
        || !string.IsNullOrWhiteSpace(ArticleFilter)
        || !string.IsNullOrWhiteSpace(ElementFilter)
        || !string.IsNullOrWhiteSpace(CellFilter)
        || !string.IsNullOrWhiteSpace(DescriptionFilter)
        || !string.IsNullOrWhiteSpace(DocumentNameFilter)
        || SelectedDocumentType is not null
        || SelectedDocument is not null
        || ShowReservedOnly
        || ShowDefectedOnly;

    private void ClearFilters()
    {
        _taskExecutionService.CancelDebounce(DocumentSearchKey);
        _clearingFilters = true;
        try
        {
            ContainerNumberFilter = string.Empty;
            ArticleFilter = string.Empty;
            ElementFilter = string.Empty;
            CellFilter = string.Empty;
            DescriptionFilter = string.Empty;
            DocumentNameFilter = string.Empty;
            SelectedDocument = null;
            SelectedDocumentType = null;
            ShowReservedOnly = false;
            ShowDefectedOnly = false;
            Documents.Clear();
        }
        finally
        {
            _clearingFilters = false;
        }

        OnPropertyChanged(nameof(HasSelectedDocumentType));
        _clearFiltersCommand?.RaiseCanExecuteChanged();
        _ = LoadAsync();
    }

    private void RefreshCounters(IReadOnlyList<ContainerWithDetailDto> scope)
    {
        TotalCount = scope.Count;
        AvailableCount = scope.Count(item => item.IsActive == 1 && item.IsReserved != 1 && item.IsDefected != 1);
        ReservedCount = scope.Count(item => item.IsActive == 1 && item.IsReserved == 1);
        DefectedCount = scope.Count(item => item.IsActive == 1 && item.IsDefected == 1);
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(AvailableCount));
        OnPropertyChanged(nameof(ReservedCount));
        OnPropertyChanged(nameof(DefectedCount));
    }

    private void ToggleTheme()
    {
        _themeService.ToggleTheme();
        OnPropertyChanged(nameof(IsDarkTheme));
    }

    private void ShowError(string message) => ErrorMessage = message;

    private Task ScheduleDocumentLoad(int delayMs)
    {
        if (SelectedDocumentType is not { } documentType)
        {
            _taskExecutionService.CancelDebounce(DocumentSearchKey);
            return Task.CompletedTask;
        }

        string nameFilter = DocumentNameFilter;
        return _taskExecutionService.ExecuteWithDebounceAsync(
            DocumentSearchKey,
            token => LoadDocumentsAsync(documentType.Id, nameFilter, token),
            delayMs, "Загрузка документов", ShowError);
    }

    private async Task LoadDocumentsAsync(
        int documentTypeId, string nameFilter, CancellationToken cancellationToken)
    {
        IReadOnlyList<DocumentDto> documents = await _apiService.GetDocumentsAsync(
            documentTypeId, nameFilter, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        Documents.Clear();
        foreach (DocumentDto document in documents)
        {
            Documents.Add(document);
        }
    }

    private void OnSelectedDocumentTypeChanged()
    {
        OnPropertyChanged(nameof(HasSelectedDocumentType));
        SelectedDocument = null;
        Documents.Clear();
        _ = ScheduleDocumentLoad(0);
    }

    private void LoadSelectedContainerHistory()
    {
        _taskExecutionService.CancelDebounce(HistoryLoadKey);
        IsHistoryLoading = SelectedContainer is not null;
        HistoryGraph = ContainerHistoryGraphViewModel.Empty;
        HistoryError = string.Empty;
        if (SelectedContainer is { Id: var containerId })
        {
            _ = _taskExecutionService.ExecuteWithDebounceAsync(
                HistoryLoadKey, token => LoadHistoryAsync(containerId, token),
                200, "Загрузка истории", message => HistoryError = message);
        }
    }

    private async Task LoadHistoryAsync(int containerId, CancellationToken cancellationToken)
    {
        try
        {
            var items = await _apiService.GetHistoryAsync(containerId, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            HistoryGraph = _historyLayout.Build(items.Select(item => new ContainerHistoryViewModel(item)).ToList());
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                IsHistoryLoading = false;
            }
        }
    }

    private void LoadSelectedElementProperties()
    {
        int elementId = SelectedContainer?.ElementId ?? 0;
        _taskExecutionService.CancelDebounce(ElementPropertiesLoadKey);
        IsElementPropertiesLoading = elementId > 0;
        ElementProperties = null;
        ElementPropertiesError = string.Empty;

        if (elementId > 0)
        {
            _ = _taskExecutionService.ExecuteWithDebounceAsync(
                ElementPropertiesLoadKey, token => LoadElementPropertiesAsync(elementId, token),
                200, "Загрузка характеристик", message => ElementPropertiesError = message);
        }
    }

    private async Task LoadElementPropertiesAsync(int elementId, CancellationToken cancellationToken)
    {
        try
        {
            var properties = await _apiService.GetElementPropertiesAsync(elementId, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ElementProperties = properties;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                IsElementPropertiesLoading = false;
            }
        }
    }

    private Task OpenHistoryDocumentAsync(ContainerHistoryViewModel item) =>
        item.DocumentId is int documentId && documentId > 0 ? OpenDocumentAsync(documentId) : Task.CompletedTask;

    private async Task OpenDocumentAsync(int documentId)
    {
        string path = await _apiService.DownloadDocumentAsync(documentId);
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private Task ExportExcelAsync() =>
        _excelExportService.ExportContainersToExcelAsync(ContainersView.Cast<ContainerWithDetailDto>().ToArray());

    private async Task OpenAddContainerAsync()
    {
        if (!CanOpenWorkspacePage<AddContainerViewModel>() || !await ConfirmWorkspaceNavigationAsync()) return;
        var page = new AddContainerViewModel(_apiService, _taskExecutionService, _commandFactory, OnContainerAddedAsync);
        OpenWorkspacePage(page, page.LoadCommand);
    }

    private async Task OpenAddElementAsync()
    {
        if (!CanOpenWorkspacePage<AddElementViewModel>() || !await ConfirmWorkspaceNavigationAsync()) return;
        var page = new AddElementViewModel(_apiService, _taskExecutionService, _commandFactory, OnElementAdded);
        OpenWorkspacePage(page, page.LoadCommand);
    }

    private async Task OpenConstructorAsync()
    {
        if (!CanOpenWorkspacePage<ConstructorViewModel>() || !await ConfirmWorkspaceNavigationAsync()) return;
        var page = new ConstructorViewModel(_apiService, _taskExecutionService, _commandFactory);
        OpenWorkspacePage(page, page.LoadCommand);
    }

    private async Task OpenAdminPanelAsync()
    {
        if (!CanOpenAdminPanel() || !await ConfirmWorkspaceNavigationAsync() || !CanOpenAdminPanel()) return;
        var page = new AdminPanelViewModel(_apiService, _taskExecutionService, _commandFactory, LoadAsync,
            _containerDialogs.ConfirmActionAsync);
        OpenWorkspacePage(page, page.LoadCommand);
    }

    private void OpenWorkspacePage(ViewModelBase page, ICommand loadCommand)
    {
        SetWorkspacePage(page);
        loadCommand.Execute(null);
    }

    private async Task CloseWorkspacePageAsync()
    {
        if (WorkspacePage is not null && await ConfirmWorkspaceNavigationAsync()) SetWorkspacePage(null);
    }

    private void SetWorkspacePage(ViewModelBase? page)
    {
        var previous = WorkspacePage;
        if (previous is not null) previous.PropertyChanged -= OnWorkspacePagePropertyChanged;
        if (page is not null) page.PropertyChanged += OnWorkspacePagePropertyChanged;
        WorkspacePage = page;
        (previous as IDisposable)?.Dispose();
    }

    private void OnElementAdded() => SetWorkspacePage(null);

    private Task OnContainerAddedAsync(int? id)
    {
        SetWorkspacePage(null);
        return ReloadContainersAsync(createdContainerId: id);
    }

    private void OnWorkspacePagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AddContainerViewModel.IsSaving))
        {
            OnPropertyChanged(nameof(IsWorkspaceSaving));
            RefreshWorkspaceCommands();
        }
    }

    private bool CanCopyElementName() =>
        CanStartContainerAction && SelectedContainer is { IsActive: 1 } container
        && !string.IsNullOrWhiteSpace(container.ElementName);

    private void CopyElementName()
    {
        if (!CanCopyElementName() || SelectedContainer?.ElementName is not { } name)
        {
            return;
        }

        try
        {
            Clipboard.SetText(name);
        }
        catch (ExternalException)
        {
            ShowError("Не удалось скопировать название элемента. Попробуйте ещё раз.");
        }
    }

    private void OpenPriceEditor()
    {
        if (SelectedContainer is not { } target || !CanStartContainerAction)
        {
            return;
        }

        PriceInput = string.Empty;
        PriceModeIndex = 0;
        PriceError = string.Empty;
        _priceTarget = target;
        OnPropertyChanged(nameof(IsPriceEditorOpen));
    }

    private Task RunDocumentOperationAsync(ContainerDocumentOperation operation) =>
        RunContainerActionAsync(container => _containerDialogs.ShowDocument(container, operation));

    private async Task RunContainerActionAsync(Func<ContainerWithDetailDto, bool> showDialog)
    {
        if (!CanStartContainerAction || SelectedContainer is not { IsActive: 1 } target) return;

        _isRunningContainerAction = true;
        try
        {
            RefreshContainerActionCommands();
            if (showDialog(target))
            {
                await ReloadContainersAsync(target);
            }
        }
        finally
        {
            _isRunningContainerAction = false;
            RefreshContainerActionCommands();
        }
    }

    private void ClosePriceEditor()
    {
        if (_priceTarget is null)
        {
            return;
        }

        _priceTarget = null;
        PriceError = string.Empty;
        OnPropertyChanged(nameof(IsPriceEditorOpen));
    }

    private async Task SavePriceAsync()
    {
        if (_priceTarget is not { } target || target.Id != SelectedContainer?.Id)
        {
            return;
        }

        PriceError = string.Empty;
        string normalized = PriceInput.Trim().Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal price)
            || price < 0)
        {
            PriceError = "Введите неотрицательную цену, например 12,50.";
            return;
        }

        if (PriceModeIndex == 1)
        {
            if (target.Count <= 0)
            {
                PriceError = "Для расчёта цены за штуку количество должно быть больше нуля.";
                return;
            }

            price /= target.Count;
        }

        try
        {
            IsSavingPrice = true;
            await _apiService.EditContainerPriceAsync(new EditContainerPriceDto(target.Id, price));
            ClosePriceEditor();
            await LoadAsync();
        }
        finally
        {
            IsSavingPrice = false;
        }
    }

    private void ShowPriceError(string message)
    {
        if (IsPriceEditorOpen)
        {
            PriceError = message;
        }
        else
        {
            ShowError(message);
        }
    }

    private void RefreshContainerActionCommands()
    {
        RefreshWorkspaceCommands();
        _openPriceEditorCommand?.RaiseCanExecuteChanged();
        _copyElementNameCommand?.RaiseCanExecuteChanged();
        _cancelPriceEditCommand?.RaiseCanExecuteChanged();
        _savePriceCommand?.RaiseCanExecuteChanged();
        _reserveContainerCommand?.RaiseCanExecuteChanged();
        _issueContainerCommand?.RaiseCanExecuteChanged();
        _cancelReservationCommand?.RaiseCanExecuteChanged();
        _editContainerCommand?.RaiseCanExecuteChanged();
    }

    private void RefreshWorkspaceCommands()
    {
        _openAddContainerCommand?.RaiseCanExecuteChanged();
        _openAddElementCommand?.RaiseCanExecuteChanged();
        _openConstructorCommand?.RaiseCanExecuteChanged();
        _openAdminPanelCommand?.RaiseCanExecuteChanged();
        _showContainersCommand?.RaiseCanExecuteChanged();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(SelectedContainer))
        {
            if (_priceTarget is not null && _priceTarget.Id != SelectedContainer?.Id)
            {
                ClosePriceEditor();
            }
            OnPropertyChanged(nameof(IsSelectedContainerActive));
            OnPropertyChanged(nameof(CanReserveSelectedContainer));
            OnPropertyChanged(nameof(CanCancelSelectedReservation));
            OnPropertyChanged(nameof(CanEditSelectedContainer));
            RefreshContainerActionCommands();
            LoadSelectedContainerHistory();
            LoadSelectedElementProperties();
            OnPropertyChanged(nameof(HistoryStatus));
            OnPropertyChanged(nameof(ElementPropertiesText));
            OnPropertyChanged(nameof(ElementSubtypeDisplay));
            return;
        }

        if (_clearingFilters)
        {
            return;
        }

        switch (propertyName)
        {
            case nameof(IsWorkspaceConfirmationOpen):
                RefreshWorkspaceCommands();
                break;
            case nameof(WorkspacePage):
                OnPropertyChanged(nameof(AddContainerPage));
                OnPropertyChanged(nameof(IsRegistryVisible));
                OnPropertyChanged(nameof(IsAddingContainer));
                OnPropertyChanged(nameof(IsAddingElement));
                OnPropertyChanged(nameof(IsConstructorOpen));
                OnPropertyChanged(nameof(IsAdminPanelOpen));
                OnPropertyChanged(nameof(IsWorkspaceSaving));
                RefreshWorkspaceCommands();
                _exportExcelCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(PriceInput):
            case nameof(PriceModeIndex):
                PriceError = string.Empty;
                break;
            case nameof(PriceError):
                OnPropertyChanged(nameof(HasPriceError));
                break;
            case nameof(IsSavingPrice):
                OnPropertyChanged(nameof(CanEditPriceInputs));
                RefreshContainerActionCommands();
                break;
            case nameof(IsPriceEditorOpen):
                RefreshContainerActionCommands();
                break;
            case nameof(ContainerNumberFilter):
            case nameof(ArticleFilter):
            case nameof(ElementFilter):
            case nameof(CellFilter):
            case nameof(DescriptionFilter):
                _clearFiltersCommand?.RaiseCanExecuteChanged();
                _ = ScheduleContainerLoad(ContainerSearchDelayMs);
                break;
            case nameof(ShowReservedOnly):
            case nameof(ShowDefectedOnly):
                _clearFiltersCommand?.RaiseCanExecuteChanged();
                _ = ScheduleContainerLoad(0);
                break;
            case nameof(DocumentNameFilter):
                _ = ScheduleDocumentLoad(250);
                _clearFiltersCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(SelectedDocumentType):
                OnSelectedDocumentTypeChanged();
                _clearFiltersCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(SelectedDocument):
                _ = LoadAsync();
                _clearFiltersCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(IsLoading):
                _refreshCommand?.RaiseCanExecuteChanged();
                _exportExcelCommand?.RaiseCanExecuteChanged();
                RefreshContainerActionCommands();
                break;
            case nameof(ErrorMessage):
                OnPropertyChanged(nameof(HasError));
                break;
            case nameof(HistoryGraph):
                OnPropertyChanged(nameof(HasHistory));
                OnPropertyChanged(nameof(HistoryStatus));
                break;
            case nameof(HistoryError):
                OnPropertyChanged(nameof(HistoryStatus));
                break;
            case nameof(ElementProperties):
                OnPropertyChanged(nameof(ElementSubtypeDisplay));
                OnPropertyChanged(nameof(ElementPropertiesText));
                break;
            case nameof(IsElementPropertiesLoading):
            case nameof(ElementPropertiesError):
                OnPropertyChanged(nameof(ElementPropertiesText));
                break;
        }
    }
}
