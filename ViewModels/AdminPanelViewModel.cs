using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AdminPanelViewModel : ViewModelBase, IDisposable
{
    private readonly IApiService api;
    private readonly ITaskExecutionService tasks;
    private readonly ICommandFactory commands;
    private readonly Func<Task> onStorageChanged;
    private readonly Func<string, string, string, Task<bool>> confirmAction;
    private readonly AdminTabViewModel[] _otherTabs;
    private readonly CancellationTokenSource _lifetime = new();
    private AsyncRelayCommand? _loadCommand;
    private AsyncRelayCommand? _saveCellCommand;
    private AsyncRelayCommand? _saveAddressCommand;
    private AsyncRelayCommand? _deleteCellCommand;
    private AsyncRelayCommand? _deleteAddressCommand;
    private RelayCommand? _resetCellCommand;
    private RelayCommand? _resetAddressCommand;
    private IReadOnlyList<CellDto> _cells = [];
    private IReadOnlyList<CellAddressOption> _addresses = [];
    private CellDto? _selectedCell;
    private CellAddressOption? _selectedAddress;
    private int? _cellAddressId;
    private string _cellName = string.Empty;
    private string _addressName = string.Empty;
    private string _currentProgress = string.Empty;
    private string _progressMax = string.Empty;
    private string _notice = string.Empty;
    private string _error = string.Empty;
    private bool _isLoading;
    private bool _isSaving;
    private int _selectedTabIndex;

    public AdminPanelViewModel(IApiService api, ITaskExecutionService tasks, ICommandFactory commands,
        Func<Task> onStorageChanged, Func<string, string, string, Task<bool>> confirmAction)
    {
        this.api = api;
        this.tasks = tasks;
        this.commands = commands;
        this.onStorageChanged = onStorageChanged;
        this.confirmAction = confirmAction;

        Elements = new(api, commands, AdminCatalogKind.Element, "Элементы", confirmAction, OnCatalogChangedAsync);
        ElementProperties = new(api, tasks, commands, onStorageChanged);
        ElementTypes = new(api, commands, AdminCatalogKind.Type, "Типы", confirmAction, OnCatalogChangedAsync);
        ElementSubtypes = new(api, commands, AdminCatalogKind.Subtype, "Подтипы", confirmAction, OnCatalogChangedAsync);
        ElementSearch = new(api, tasks, commands);
        Users = new(api, tasks, commands, confirmAction);
        _otherTabs = [Elements, ElementProperties, ElementTypes, ElementSubtypes, ElementSearch, Users];
        foreach (var tab in _otherTabs) tab.PropertyChanged += OnTabChanged;
    }

    public AdminCatalogViewModel Elements { get; }
    public AdminElementPropertiesViewModel ElementProperties { get; }
    public AdminCatalogViewModel ElementTypes { get; }
    public AdminCatalogViewModel ElementSubtypes { get; }
    public AdminElementSearchViewModel ElementSearch { get; }
    public AdminUsersViewModel Users { get; }
    public int SelectedTabIndex { get => _selectedTabIndex; set => Set(ref _selectedTabIndex, value); }
    private AdminTabViewModel? ActiveTab => SelectedTabIndex >= 2 && SelectedTabIndex - 2 < _otherTabs.Length
        ? _otherTabs[SelectedTabIndex - 2] : null;
    public ICommand ActiveRefreshCommand => ActiveTab?.RefreshCommand ?? LoadCommand;

    public IReadOnlyList<CellDto> Cells { get => _cells; private set => Set(ref _cells, value); }
    public IReadOnlyList<CellAddressOption> Addresses { get => _addresses; private set => Set(ref _addresses, value); }
    public CellDto? SelectedCell { get => _selectedCell; set => Set(ref _selectedCell, value); }
    public CellAddressOption? SelectedAddress { get => _selectedAddress; set => Set(ref _selectedAddress, value); }
    public int? CellAddressId { get => _cellAddressId; set => Set(ref _cellAddressId, value); }
    public string CellName { get => _cellName; set => Set(ref _cellName, value); }
    public string AddressName { get => _addressName; set => Set(ref _addressName, value); }
    public string CurrentProgress { get => _currentProgress; set => Set(ref _currentProgress, value); }
    public string ProgressMax { get => _progressMax; set => Set(ref _progressMax, value); }
    public string Notice { get => _notice; private set => Set(ref _notice, value); }
    public string Error { get => _error; private set => Set(ref _error, value); }
    public bool IsLoading { get => _isLoading; private set => Set(ref _isLoading, value); }
    public bool IsSaving => _isSaving || _otherTabs.Any(tab => tab.IsSaving);
    private bool IsSavingLocations { get => _isSaving; set => Set(ref _isSaving, value); }
    public bool HasNotice => Notice.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool HasCellSelection => SelectedCell is not null;
    public bool HasAddressSelection => SelectedAddress is not null;
    public bool NeedsCellSelection => !HasCellSelection;
    public bool NeedsAddressSelection => !HasAddressSelection;
    public string ActiveNotice => ActiveTab?.Notice ?? Notice;
    public string ActiveError => ActiveTab?.Error ?? Error;
    public bool HasActiveNotice => ActiveNotice.Length > 0;
    public bool HasActiveError => ActiveError.Length > 0;
    public bool IsBusy => !CanEdit || ActiveTab?.IsLoading == true;
    public bool CanEdit => !IsLoading && !IsSaving;
    public bool CanChooseRecord => CanEdit && !HasCellChanges && !HasAddressChanges;
    public bool CanOpenCellsTab => !HasAddressChanges;
    public bool CanOpenAddressesTab => !HasCellChanges;
    public bool HasProgressChanges => SelectedCell is { } cell
        && (CurrentProgress != FormatProgress(cell.CurrentProgress) || ProgressMax != FormatProgress(cell.ProgressMax));
    public bool HasCellChanges => SelectedCell is { } cell
        && (CellName != cell.Name || CellAddressId != cell.CellAddressId || HasProgressChanges);
    public bool HasAddressChanges => SelectedAddress is { } address && AddressName != address.Name;
    public bool HasUnsavedChanges => HasCellChanges || HasAddressChanges || _otherTabs.Any(tab => tab.HasUnsavedChanges);

    public ICommand LoadCommand => _loadCommand ??=
        commands.CreateCommand(LoadAsync, "Загрузка ячеек и адресов", ShowError, () => CanChooseRecord);
    public ICommand SaveCellCommand => _saveCellCommand ??=
        commands.CreateCommand(SaveCellAsync, "Сохранение ячейки", ShowError, () => CanEdit && HasCellChanges);
    public ICommand SaveAddressCommand => _saveAddressCommand ??=
        commands.CreateCommand(SaveAddressAsync, "Сохранение адреса", ShowError, () => CanEdit && HasAddressChanges);
    public ICommand DeleteCellCommand => _deleteCellCommand ??=
        commands.CreateCommand(DeleteCellAsync, "Удаление ячейки", ShowError, () => CanChooseRecord && HasCellSelection);
    public ICommand DeleteAddressCommand => _deleteAddressCommand ??=
        commands.CreateCommand(DeleteAddressAsync, "Удаление адреса", ShowError, () => CanChooseRecord && HasAddressSelection);
    public ICommand ResetCellCommand => _resetCellCommand ??=
        commands.CreateCommand(RestoreCell, () => CanEdit && HasCellChanges);
    public ICommand ResetAddressCommand => _resetAddressCommand ??=
        commands.CreateCommand(RestoreAddress, () => CanEdit && HasAddressChanges);

    private async Task LoadAsync()
    {
        IsLoading = true;
        Error = Notice = string.Empty;
        CancellationToken token = _lifetime.Token;
        try
        {
            int? cellId = SelectedCell?.Id;
            int? addressId = SelectedAddress?.Id;
            var cells = api.GetAdminCellsAsync(token);
            var addresses = api.GetCellAddressesAsync(token);
            await Task.WhenAll(cells, addresses);
            token.ThrowIfCancellationRequested();
            Addresses = (await addresses).Where(address => address.Id > 0).ToArray();
            ReplaceCells((await cells).Where(cell => cell.Id > 0), cellId);
            SelectedAddress = Addresses.FirstOrDefault(address => address.Id == addressId);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { IsLoading = false; }
    }

    private Task SaveCellAsync()
    {
        if (SelectedCell is not { } cell) return Task.CompletedTask;

        string name = RequiredName(CellName, "Введите имя ячейки.");
        int? newAddressId = CellAddressId != cell.CellAddressId
            ? CellAddressId ?? throw new InvalidOperationException("Выберите адрес хранения.")
            : null;
        if (newAddressId is int target && !Addresses.Any(address => address.Id == target))
            throw new InvalidOperationException("Выберите адрес из списка.");
        int? max = cell.ProgressMax;
        int? current = cell.CurrentProgress;
        if (HasProgressChanges)
        {
            max = ParseProgress(ProgressMax, "Введите целое неотрицательное максимальное количество мест.");
            current = ParseProgress(CurrentProgress, "Введите целое неотрицательное количество занятых мест.");
            if (current > max) throw new InvalidOperationException("Занятых мест не может быть больше, чем всего мест.");
        }

        var request = new UpdateCellRequest(name, newAddressId is null ? cell.CellAddressId : null, max, current);
        return SaveAsync(() => api.UpdateCellAsync(cell.Id, newAddressId, request), () =>
        {
            var updated = new CellDto
            {
                Id = cell.Id, Name = name, CellAddressId = newAddressId ?? cell.CellAddressId,
                CellAddressName = cell.CellAddressName,
                ProgressMax = max, CurrentProgress = current
            };
            ReplaceCells(Cells.Select(item => item.Id == updated.Id ? updated : item), updated.Id);
        }, $"Ячейка «{name}» сохранена.");
    }

    private Task SaveAddressAsync()
    {
        if (SelectedAddress?.Id is not int id) return Task.CompletedTask;

        string name = RequiredName(AddressName, "Введите название адреса.");
        return SaveAsync(() => api.UpdateCellAddressAsync(id, name), () =>
        {
            var updated = new CellAddressOption(id, name);
            Addresses = Addresses.Select(address => address.Id == id ? updated : address)
                .OrderBy(address => address.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            SelectedAddress = updated;
            ReplaceCells(Cells, SelectedCell?.Id);
        }, $"Адрес «{name}» сохранён.");
    }

    private Task DeleteCellAsync()
    {
        if (SelectedCell is not { } cell) return Task.CompletedTask;
        return SaveAsync(() => api.DeleteCellAsync(cell.Id),
            () => ReplaceCells(Cells.Where(item => item.Id != cell.Id), null), $"Ячейка «{cell.Label}» удалена.",
            () => confirmAction("Удаление ячейки", $"Удалить ячейку «{cell.Label}» (№ {cell.Id})? Это действие нельзя отменить.", "Удалить"));
    }

    private Task DeleteAddressAsync()
    {
        if (SelectedAddress is not { Id: int id } address) return Task.CompletedTask;
        return SaveAsync(() => api.DeleteCellAddressAsync(id), () =>
        {
            SelectedAddress = null;
            Addresses = Addresses.Where(item => item.Id != id).ToArray();
        }, $"Адрес «{address.Name}» удалён.",
            () => confirmAction("Удаление адреса",
                $"Удалить «{address.Name}» (№ {id})? Это действие затрагивает адрес хранения связанных ячеек и не может быть отменено.", "Удалить"),
            refreshLocations: true);
    }

    private async Task SaveAsync(Func<Task> send, Action update, string notice, Func<Task<bool>>? confirm = null,
        bool refreshLocations = false)
    {
        IsSavingLocations = true;
        try
        {
            if (confirm is not null && !await confirm()) return;

            Error = Notice = string.Empty;
            await send();
            update();
            if (refreshLocations)
                await tasks.ExecuteAsync(LoadAsync, "Адрес удалён, но не удалось обновить справочники", message => Error = message);
            Notice = notice;
            await onStorageChanged();
        }
        finally { IsSavingLocations = false; }
    }

    private Task OnCatalogChangedAsync()
    {
        foreach (var tab in _otherTabs)
        {
            if (tab is not AdminUsersViewModel) tab.Invalidate();
        }
        return onStorageChanged();
    }

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AdminTabViewModel.IsSaving)) OnPropertyChanged(nameof(IsSaving));
        if (e.PropertyName == nameof(AdminTabViewModel.HasUnsavedChanges)) OnPropertyChanged(nameof(HasUnsavedChanges));
        if (!ReferenceEquals(sender, ActiveTab)) return;
        if (e.PropertyName == nameof(AdminTabViewModel.IsLoading)) OnPropertyChanged(nameof(IsBusy));
        if (e.PropertyName is nameof(AdminTabViewModel.Notice) or nameof(AdminTabViewModel.Error)) RefreshActiveStatus();
    }

    private void RefreshActiveStatus()
    {
        OnPropertyChanged(nameof(ActiveNotice));
        OnPropertyChanged(nameof(ActiveError));
        OnPropertyChanged(nameof(HasActiveNotice));
        OnPropertyChanged(nameof(HasActiveError));
    }

    private void ReplaceCells(IEnumerable<CellDto> items, int? selectedId)
    {
        var addressNames = Addresses.ToDictionary(address => address.Id!.Value, address => address.Name);
        Cells = items.Select(cell => new CellDto
            {
                Id = cell.Id, Name = cell.Name, CurrentProgress = cell.CurrentProgress, ProgressMax = cell.ProgressMax,
                CellAddressId = cell.CellAddressId,
                CellAddressName = cell.CellAddressId is int id && addressNames.TryGetValue(id, out string? name)
                    ? name : cell.CellAddressName
            })
            .OrderBy(cell => cell.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(cell => cell.CellAddressName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        SelectedCell = Cells.FirstOrDefault(cell => cell.Id == selectedId);
    }

    private void RestoreCell()
    {
        CellName = SelectedCell?.Name ?? string.Empty;
        CellAddressId = SelectedCell?.CellAddressId;
        ProgressMax = FormatProgress(SelectedCell?.ProgressMax);
        CurrentProgress = FormatProgress(SelectedCell?.CurrentProgress);
        Error = string.Empty;
    }

    private void RestoreAddress()
    {
        AddressName = SelectedAddress?.Name ?? string.Empty;
        Error = string.Empty;
    }

    private static string RequiredName(string value, string error) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidOperationException(error) : value.Trim();

    private static int ParseProgress(string value, string error) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.CurrentCulture, out int result) && result >= 0
            ? result : throw new InvalidOperationException(error);

    private static string FormatProgress(int? value) => value?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;

    private void ShowError(string message)
    {
        Notice = string.Empty;
        Error = message;
    }

    public void Dispose()
    {
        foreach (var tab in _otherTabs)
        {
            tab.PropertyChanged -= OnTabChanged;
            tab.Dispose();
        }
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(SelectedTabIndex):
                ActiveTab?.EnsureLoaded();
                OnPropertyChanged(nameof(ActiveRefreshCommand));
                OnPropertyChanged(nameof(IsBusy));
                RefreshActiveStatus();
                break;
            case nameof(IsSavingLocations):
                OnPropertyChanged(nameof(IsSaving));
                break;
            case nameof(SelectedCell):
                RestoreCell();
                OnPropertyChanged(nameof(HasCellSelection));
                OnPropertyChanged(nameof(NeedsCellSelection));
                break;
            case nameof(SelectedAddress):
                RestoreAddress();
                OnPropertyChanged(nameof(HasAddressSelection));
                OnPropertyChanged(nameof(NeedsAddressSelection));
                break;
            case nameof(IsLoading):
            case nameof(IsSaving):
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(CanEdit));
                break;
            case nameof(Notice):
                OnPropertyChanged(nameof(HasNotice));
                if (ActiveTab is null) RefreshActiveStatus();
                break;
            case nameof(Error):
                OnPropertyChanged(nameof(HasError));
                if (ActiveTab is null) RefreshActiveStatus();
                break;
        }

        if (propertyName is nameof(SelectedCell) or nameof(SelectedAddress) or nameof(CellName) or nameof(AddressName)
            or nameof(CellAddressId) or nameof(CurrentProgress) or nameof(ProgressMax) or nameof(IsLoading) or nameof(IsSaving))
        {
            OnPropertyChanged(nameof(HasCellChanges));
            OnPropertyChanged(nameof(HasAddressChanges));
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(CanChooseRecord));
            OnPropertyChanged(nameof(CanOpenCellsTab));
            OnPropertyChanged(nameof(CanOpenAddressesTab));
            _loadCommand?.RaiseCanExecuteChanged();
            _saveCellCommand?.RaiseCanExecuteChanged();
            _saveAddressCommand?.RaiseCanExecuteChanged();
            _deleteCellCommand?.RaiseCanExecuteChanged();
            _deleteAddressCommand?.RaiseCanExecuteChanged();
            _resetCellCommand?.RaiseCanExecuteChanged();
            _resetAddressCommand?.RaiseCanExecuteChanged();
        }
    }
}
