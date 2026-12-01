using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Globalization;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AddContainerViewModel(
    IApiService api, ITaskExecutionService tasks, ICommandFactory commands, Func<int?, Task> onSaved)
    : ViewModelBase, IDisposable
{
    private const string ElementSearchKey = "add-container-elements";
    private const string DocumentSearchKey = "add-container-documents";
    private const int RollPackageTypeId = 2;
    private readonly CancellationTokenSource _lifetime = new();
    private AsyncRelayCommand? _loadCommand;
    private AsyncRelayCommand? _saveCommand;
    private RelayCommand? _clearSubtypeCommand;
    private IReadOnlyList<ElementSubtypeOption> _allSubtypes = [];
    private IReadOnlyList<ElementSubtypeOption> _subtypes = [];
    private IReadOnlyList<ElementOption> _elements = [];
    private IReadOnlyList<CellOption> _allCells = [];
    private IReadOnlyList<CellOption> _cells = [];
    private IReadOnlyList<PackageTypeDto> _packageTypes = [];
    private IReadOnlyList<DocumentDto> _documents = [];
    private IReadOnlyList<DocumentTypeDto> _documentTypes = [];
    private ElementSubtypeOption? _selectedSubtype;
    private ElementOption? _selectedElement;
    private CellOption? _selectedCell;
    private PackageTypeDto? _selectedPackageType;
    private DocumentDto? _selectedDocument;
    private DocumentTypeDto? _selectedDocumentType;
    private string _subtypeSearch = string.Empty;
    private string _elementSearch = string.Empty;
    private string _cellSearch = string.Empty;
    private string _documentSearch = string.Empty;
    private string _count = string.Empty;
    private string _article = string.Empty;
    private string _price = string.Empty;
    private string _packageStep = string.Empty;
    private string _description = string.Empty;
    private string _documentDescription = string.Empty;
    private string _attachmentPath = string.Empty;
    private DateTime? _dateExpired;
    private bool _isDefected;
    private bool _useExpiryDate;
    private bool _isPriceForWholeContainer = true;
    private bool _updatingSubtypes;
    private int _documentModeIndex;
    private bool _isLoading;
    private bool _isSaving;
    private bool _loadingDocumentTypes;
    private string _elementStatus = string.Empty;
    private string _documentStatus = string.Empty;
    private string _error = string.Empty;

    public IReadOnlyList<ElementSubtypeOption> Subtypes { get => _subtypes; private set => Set(ref _subtypes, value); }
    public IReadOnlyList<ElementOption> Elements { get => _elements; private set => Set(ref _elements, value); }
    public IReadOnlyList<CellOption> Cells { get => _cells; private set => Set(ref _cells, value); }
    public IReadOnlyList<PackageTypeDto> PackageTypes { get => _packageTypes; private set => Set(ref _packageTypes, value); }
    public IReadOnlyList<DocumentDto> Documents { get => _documents; private set => Set(ref _documents, value); }
    public IReadOnlyList<DocumentTypeDto> DocumentTypes { get => _documentTypes; private set => Set(ref _documentTypes, value); }
    public ElementSubtypeOption? SelectedSubtype { get => _selectedSubtype; set => Set(ref _selectedSubtype, value); }
    public ElementOption? SelectedElement { get => _selectedElement; set => Set(ref _selectedElement, value); }
    public CellOption? SelectedCell { get => _selectedCell; set => Set(ref _selectedCell, value); }
    public PackageTypeDto? SelectedPackageType { get => _selectedPackageType; set => Set(ref _selectedPackageType, value); }
    public DocumentDto? SelectedDocument { get => _selectedDocument; set => Set(ref _selectedDocument, value); }
    public DocumentTypeDto? SelectedDocumentType { get => _selectedDocumentType; set => Set(ref _selectedDocumentType, value); }
    public string SubtypeSearch { get => _subtypeSearch; set => Set(ref _subtypeSearch, value); }
    public string ElementSearch { get => _elementSearch; set => Set(ref _elementSearch, value); }
    public string CellSearch { get => _cellSearch; set => Set(ref _cellSearch, value); }
    public string DocumentSearch { get => _documentSearch; set => Set(ref _documentSearch, value); }
    public string Count { get => _count; set => Set(ref _count, value); }
    public string Article { get => _article; set => Set(ref _article, value); }
    public string Price { get => _price; set => Set(ref _price, value); }
    public string PackageStep { get => _packageStep; set => Set(ref _packageStep, value); }
    public string Description { get => _description; set => Set(ref _description, value); }
    public string DocumentDescription { get => _documentDescription; set => Set(ref _documentDescription, value); }
    public string AttachmentPath { get => _attachmentPath; set => Set(ref _attachmentPath, value); }
    public DateTime? DateExpired { get => _dateExpired; set => Set(ref _dateExpired, value); }
    public bool UseExpiryDate { get => _useExpiryDate; set => Set(ref _useExpiryDate, value); }
    public bool IsDefected { get => _isDefected; set => Set(ref _isDefected, value); }
    public bool IsPriceForWholeContainer { get => _isPriceForWholeContainer; set => Set(ref _isPriceForWholeContainer, value); }
    public int DocumentModeIndex { get => _documentModeIndex; set => Set(ref _documentModeIndex, value); }
    public bool IsLoading { get => _isLoading; private set => Set(ref _isLoading, value); }
    public bool IsSaving { get => _isSaving; private set => Set(ref _isSaving, value); }
    public string ElementStatus { get => _elementStatus; private set => Set(ref _elementStatus, value); }
    public string DocumentStatus { get => _documentStatus; private set => Set(ref _documentStatus, value); }
    public string Error { get => _error; private set => Set(ref _error, value); }
    public bool HasError => Error.Length > 0;
    public bool HasUnsavedChanges =>
        SelectedElement is not null || SelectedCell is not null || SelectedPackageType is not null
        || IsDefected || UseExpiryDate || SelectedDocument is not null || SelectedDocumentType is not null
        || !string.IsNullOrWhiteSpace(Count) || !string.IsNullOrWhiteSpace(Article)
        || !string.IsNullOrWhiteSpace(Price) || !string.IsNullOrWhiteSpace(PackageStep)
        || !string.IsNullOrWhiteSpace(Description) || !string.IsNullOrWhiteSpace(AttachmentPath)
        || !string.IsNullOrWhiteSpace(DocumentDescription);
    public bool NeedsPackageStep => SelectedPackageType?.Id == RollPackageTypeId;
    public bool CanEditForm => !IsSaving;
    public string AttachmentName => AttachmentPath.Length > 0 ? Path.GetFileName(AttachmentPath) : "Файл не выбран";
    public string CellCapacity => SelectedCell is { CurrentProgress: int used, ProgressMax: > 0 } cell
        ? $"Занято мест: {used} из {cell.ProgressMax}" : string.Empty;
    public bool HasCellCapacity => SelectedCell is { CurrentProgress: not null, ProgressMax: > 0 };
    public double CellCapacityPercent => SelectedCell is { CurrentProgress: int used, ProgressMax: > 0 } cell
        ? Math.Clamp(100d * used / cell.ProgressMax.Value, 0, 100) : 0;
    public string CellCapacityPercentText => $"{CellCapacityPercent:0}%";
    public string CellCapacityHint => SelectedCell is null ? "Выберите ячейку." : "Нет данных о заполненности.";

    public ICommand LoadCommand => _loadCommand ??= commands.CreateCommand(
        LoadAsync, "Загрузка справочников", message => Error = message, () => !IsLoading && !IsSaving);

    public ICommand SaveCommand => _saveCommand ??= commands.CreateCommand(
        SaveAsync, "Добавление контейнера", message => Error = message, () => !IsLoading && !IsSaving);

    public ICommand ClearSubtypeCommand => _clearSubtypeCommand ??= commands.CreateCommand(
        () => SelectedSubtype = null, () => SelectedSubtype is not null && !IsSaving);

    private async Task LoadAsync()
    {
        Error = string.Empty;
        IsLoading = true;
        CancellationToken token = _lifetime.Token;
        try
        {
            var subtypes = api.GetElementSubtypesAsync(token);
            var cells = api.GetCellsAsync(token);
            var packages = api.GetPackageTypesAsync(token);
            await Task.WhenAll(subtypes, cells, packages);
            if (token.IsCancellationRequested) return;
            _allSubtypes = (await subtypes).Where(subtype => subtype.Id is > 0).ToArray();
            ApplySubtypeFilter(reloadElements: false);
            SearchElements(0);
            _allCells = await cells;
            ApplyCellFilter();
            PackageTypes = await packages;
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // Leaving the form cancels lookup work, not a confirmed save.
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplySubtypeFilter(bool reloadElements = true)
    {
        var previous = SelectedSubtype;
        string text = SubtypeSearch.Trim();
        _updatingSubtypes = true;
        try
        {
            Subtypes = text.Length == 0 ? _allSubtypes : _allSubtypes.Where(subtype =>
                subtype.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            SelectedSubtype = previous is null ? null : Subtypes.FirstOrDefault(subtype => subtype.Id == previous.Id);
        }
        finally
        {
            _updatingSubtypes = false;
        }
        if (reloadElements && previous?.Id != SelectedSubtype?.Id)
            SearchElements(0);
    }

    private void SearchElements(int delay)
    {
        SelectedElement = null;
        Elements = [];
        ElementStatus = "Загрузка элементов…";
        string search = ElementSearch;
        string? subtype = SelectedSubtype is { Id: > 0 } selected ? selected.Name : null;
        _ = tasks.ExecuteWithDebounceAsync(ElementSearchKey, async token =>
        {
            var found = await api.GetElementsAsync(search, subtype, token);
            token.ThrowIfCancellationRequested();
            Elements = found;
            ElementStatus = found.Count == 0 ? "Элементы не найдены" : string.Empty;
        }, delay, "Поиск элементов", message => ElementStatus = message);
    }

    private void ApplyCellFilter()
    {
        int? cellId = SelectedCell?.Id;
        string text = CellSearch.Trim();
        Cells = text.Length == 0 ? _allCells : _allCells.Where(cell =>
            cell.Label.Contains(text, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        SelectedCell = Cells.FirstOrDefault(cell => cell.Id == cellId);
    }

    private void SearchDocuments(int delay)
    {
        SelectedDocument = null;
        Documents = [];
        DocumentStatus = "Загрузка документов…";
        string search = DocumentSearch;
        _ = tasks.ExecuteWithDebounceAsync(DocumentSearchKey, async token =>
        {
            var found = await api.GetDocumentsAsync(null, search, token);
            token.ThrowIfCancellationRequested();
            Documents = found;
            DocumentStatus = found.Count == 0 ? "Документы не найдены" : string.Empty;
        }, delay, "Поиск документов", message => DocumentStatus = message);
    }

    private async Task LoadDocumentTypesAsync()
    {
        _loadingDocumentTypes = true;
        CancellationToken token = _lifetime.Token;
        try
        {
            await tasks.ExecuteAsync(async () =>
            {
                var types = await api.GetDocumentTypesAsync(token);
                if (!token.IsCancellationRequested) DocumentTypes = types;
            }, "Загрузка типов документов", message =>
            {
                if (!token.IsCancellationRequested) Error = message;
            });
        }
        finally
        {
            _loadingDocumentTypes = false;
        }
    }

    private async Task SaveAsync()
    {
        Error = string.Empty;
        if (SelectedElement is not { Id: > 0 } element || SelectedCell is not { Id: > 0 } cell
            || SelectedPackageType is not { Id: > 0 } package)
        {
            Error = "Выберите элемент, ячейку и тип упаковки.";
            return;
        }
        if (!int.TryParse(Count, out int count) || count <= 0)
        {
            Error = "Количество должно быть целым числом больше нуля.";
            return;
        }
        decimal? step = null;
        if (NeedsPackageStep)
        {
            if (!TryParseDecimal(PackageStep, out decimal value) || value <= 0)
            {
                Error = "Для ленты или катушки укажите шаг больше нуля.";
                return;
            }
            step = value;
        }
        int? article = null;
        if (!string.IsNullOrWhiteSpace(Article))
        {
            if (!int.TryParse(Article, out int value) || value <= 0)
            {
                Error = "Артикул должен быть целым числом больше нуля.";
                return;
            }
            article = value;
        }
        decimal? price = null;
        if (!string.IsNullOrWhiteSpace(Price))
        {
            if (!TryParseDecimal(Price, out decimal value) || value < 0)
            {
                Error = "Укажите неотрицательную цену.";
                return;
            }
            price = IsPriceForWholeContainer ? value / count : value;
        }
        if (UseExpiryDate && !DateExpired.HasValue)
        {
            Error = "Выберите дату окончания срока годности.";
            return;
        }
        ContainerOperationDocument? document = null;
        if (DocumentModeIndex == 1)
        {
            if (SelectedDocument is not { Id: > 0 } existing)
            {
                Error = "Выберите документ из списка.";
                return;
            }
            document = new(existing);
        }
        else if (DocumentModeIndex == 2)
        {
            if (AttachmentPath.Length == 0 || SelectedDocumentType is not { Id: > 0 } type)
            {
                Error = "Выберите файл и укажите тип документа.";
                return;
            }
            document = new(null, AttachmentPath, type.Id, DocumentDescription.Trim());
        }

        int? createdId;
        IsSaving = true;
        try
        {
            createdId = await api.AddContainerAsync(new(element.Id, cell.Id, count, package.Id, step,
                article, price, UseExpiryDate ? DateExpired : null, IsDefected, Description.Trim(), document));
        }
        finally
        {
            IsSaving = false;
        }
        await onSaved(createdId);
    }

    private static bool TryParseDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value);

    public void Dispose()
    {
        tasks.CancelDebounce(ElementSearchKey);
        tasks.CancelDebounce(DocumentSearchKey);
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(SubtypeSearch):
                ApplySubtypeFilter();
                break;
            case nameof(ElementSearch):
                SearchElements(250);
                break;
            case nameof(SelectedSubtype):
                _clearSubtypeCommand?.RaiseCanExecuteChanged();
                if (!_updatingSubtypes) SearchElements(0);
                break;
            case nameof(CellSearch):
                ApplyCellFilter();
                break;
            case nameof(SelectedCell):
                OnPropertyChanged(nameof(CellCapacity));
                OnPropertyChanged(nameof(HasCellCapacity));
                OnPropertyChanged(nameof(CellCapacityPercent));
                OnPropertyChanged(nameof(CellCapacityPercentText));
                OnPropertyChanged(nameof(CellCapacityHint));
                break;
            case nameof(SelectedPackageType):
                OnPropertyChanged(nameof(NeedsPackageStep));
                break;
            case nameof(DocumentModeIndex):
                if (DocumentModeIndex == 1 && Documents.Count == 0) SearchDocuments(0);
                if (DocumentModeIndex == 2 && DocumentTypes.Count == 0 && !_loadingDocumentTypes)
                    _ = LoadDocumentTypesAsync();
                break;
            case nameof(DocumentSearch):
                if (DocumentModeIndex == 1) SearchDocuments(250);
                break;
            case nameof(AttachmentPath):
                OnPropertyChanged(nameof(AttachmentName));
                break;
            case nameof(Error):
                OnPropertyChanged(nameof(HasError));
                break;
            case nameof(IsLoading):
            case nameof(IsSaving):
                OnPropertyChanged(nameof(CanEditForm));
                _loadCommand?.RaiseCanExecuteChanged();
                _saveCommand?.RaiseCanExecuteChanged();
                _clearSubtypeCommand?.RaiseCanExecuteChanged();
                break;
        }
    }
}
