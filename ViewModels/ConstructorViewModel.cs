using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class ConstructorViewModel(IApiService api, ITaskExecutionService tasks, ICommandFactory commands)
    : ViewModelBase, IDisposable
{
    private const string LinksKey = "constructor-property-links";
    private readonly CancellationTokenSource _lifetime = new();
    private IReadOnlyList<ElementTypeOption> _types = [];
    private IReadOnlyList<ElementSubtypeOption> _allSubtypes = [];
    private IReadOnlyList<ElementSubtypeOption> _bindingSubtypes = [];
    private IReadOnlyList<CellAddressOption> _addresses = [];
    private IReadOnlyList<SubtypePropertyLink> _links = [];
    private ElementTypeOption? _parentType;
    private ElementTypeOption? _bindingType;
    private ElementSubtypeOption? _bindingSubtype;
    private CellAddressOption? _selectedAddress;
    private string _typeName = string.Empty;
    private string _subtypeName = string.Empty;
    private string _propertyName = string.Empty;
    private string _propertyUnit = string.Empty;
    private string _addressName = string.Empty;
    private string _cellName = string.Empty;
    private string _propertyFilter = string.Empty;
    private string _notice = string.Empty;
    private string _error = string.Empty;
    private string _linksStatus = "Выберите тип и подтип элемента.";
    private int _propertyKindIndex;
    private bool _linkedOnly;
    private bool _isLoading;
    private bool _isSaving;
    private AsyncRelayCommand? _loadCommand;
    private AsyncRelayCommand? _createTypeCommand;
    private AsyncRelayCommand? _createSubtypeCommand;
    private AsyncRelayCommand? _createPropertyCommand;
    private AsyncRelayCommand? _createAddressCommand;
    private AsyncRelayCommand? _createCellCommand;
    private AsyncRelayCommand? _toggleLinkCommand;

    public IReadOnlyList<ElementTypeOption> Types { get => _types; private set => Set(ref _types, value); }
    public IReadOnlyList<ElementSubtypeOption> BindingSubtypes { get => _bindingSubtypes; private set => Set(ref _bindingSubtypes, value); }
    public IReadOnlyList<CellAddressOption> Addresses { get => _addresses; private set => Set(ref _addresses, value); }
    public IReadOnlyList<SubtypePropertyLink> Links { get => _links; private set => Set(ref _links, value); }
    public ElementTypeOption? ParentType { get => _parentType; set => Set(ref _parentType, value); }
    public ElementTypeOption? BindingType { get => _bindingType; set => Set(ref _bindingType, value); }
    public ElementSubtypeOption? BindingSubtype { get => _bindingSubtype; set => Set(ref _bindingSubtype, value); }
    public CellAddressOption? SelectedAddress { get => _selectedAddress; set => Set(ref _selectedAddress, value); }
    public string TypeName { get => _typeName; set => Set(ref _typeName, value); }
    public string SubtypeName { get => _subtypeName; set => Set(ref _subtypeName, value); }
    public string PropertyName { get => _propertyName; set => Set(ref _propertyName, value); }
    public string PropertyUnit { get => _propertyUnit; set => Set(ref _propertyUnit, value); }
    public string AddressName { get => _addressName; set => Set(ref _addressName, value); }
    public string CellName { get => _cellName; set => Set(ref _cellName, value); }
    public string PropertyFilter { get => _propertyFilter; set => Set(ref _propertyFilter, value); }
    public bool LinkedOnly { get => _linkedOnly; set => Set(ref _linkedOnly, value); }
    public int PropertyKindIndex { get => _propertyKindIndex; set => Set(ref _propertyKindIndex, value); }
    public string Notice { get => _notice; private set => Set(ref _notice, value); }
    public string Error { get => _error; private set => Set(ref _error, value); }
    public string LinksStatus { get => _linksStatus; private set => Set(ref _linksStatus, value); }
    public bool HasNotice => Notice.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool HasUnsavedChanges =>
        !string.IsNullOrWhiteSpace(TypeName) || !string.IsNullOrWhiteSpace(SubtypeName)
        || !string.IsNullOrWhiteSpace(PropertyName) || !string.IsNullOrWhiteSpace(PropertyUnit)
        || !string.IsNullOrWhiteSpace(AddressName) || !string.IsNullOrWhiteSpace(CellName);
    public bool IsNumericProperty => PropertyKindIndex == 0;
    public bool IsLoading { get => _isLoading; private set => Set(ref _isLoading, value); }
    public bool IsSaving { get => _isSaving; private set => Set(ref _isSaving, value); }
    public bool CanEdit => !IsLoading && !IsSaving;

    public ICommand LoadCommand => _loadCommand ??= commands.CreateCommand(LoadAsync, "Загрузка конструктора", ShowError, () => CanEdit);
    public ICommand CreateTypeCommand => _createTypeCommand ??= commands.CreateCommand(CreateTypeAsync, "Создание типа", ShowError, () => CanEdit);
    public ICommand CreateSubtypeCommand => _createSubtypeCommand ??= commands.CreateCommand(CreateSubtypeAsync, "Создание подтипа", ShowError, () => CanEdit);
    public ICommand CreatePropertyCommand => _createPropertyCommand ??= commands.CreateCommand(CreatePropertyAsync, "Создание свойства", ShowError, () => CanEdit);
    public ICommand CreateAddressCommand => _createAddressCommand ??= commands.CreateCommand(CreateAddressAsync, "Создание адреса", ShowError, () => CanEdit);
    public ICommand CreateCellCommand => _createCellCommand ??= commands.CreateCommand(CreateCellAsync, "Создание ячейки", ShowError, () => CanEdit);
    public ICommand ToggleLinkCommand => _toggleLinkCommand ??= commands.CreateCommand<SubtypePropertyLink>(
        ToggleLinkAsync, "Изменение привязки", ShowError, _ => CanEdit && BindingSubtype is not null);

    private async Task LoadAsync()
    {
        IsLoading = true;
        Error = string.Empty;
        CancellationToken token = _lifetime.Token;
        try
        {
            await Task.WhenAll(LoadTypesAsync(token), LoadSubtypesAsync(token), LoadAddressesAsync(token));
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally { IsLoading = false; }
    }

    private async Task LoadTypesAsync(CancellationToken token)
    {
        var result = await api.GetElementTypesAsync(token);
        if (token.IsCancellationRequested) return;
        var parentId = ParentType?.Id;
        var bindingId = BindingType?.Id;
        var subtypeId = BindingSubtype?.Id;
        Types = result.Where(item => item.Id > 0).ToArray();
        ParentType = parentId is int parent ? Types.FirstOrDefault(item => item.Id == parent) : null;
        BindingType = bindingId is int type ? Types.FirstOrDefault(item => item.Id == type) : null;
        RefreshBindingSubtypes(subtypeId);
    }

    private async Task LoadSubtypesAsync(CancellationToken token)
    {
        var result = await api.GetElementSubtypesAsync(token);
        if (token.IsCancellationRequested) return;
        _allSubtypes = result.Where(item => item.Id > 0).ToArray();
        RefreshBindingSubtypes(BindingSubtype?.Id);
    }

    private async Task LoadAddressesAsync(CancellationToken token)
    {
        var result = await api.GetCellAddressesAsync(token);
        if (token.IsCancellationRequested) return;
        var addressId = SelectedAddress?.Id;
        Addresses = result.Where(item => item.Id > 0).ToArray();
        SelectedAddress = addressId is int id ? Addresses.FirstOrDefault(item => item.Id == id) : null;
    }

    private void RefreshBindingSubtypes(int? selectedId)
    {
        BindingSubtypes = BindingType?.Id is int typeId
            ? _allSubtypes.Where(item => item.ElementTypeId == typeId).ToArray() : [];
        BindingSubtype = selectedId is int id ? BindingSubtypes.FirstOrDefault(item => item.Id == id) : null;
    }

    private void RequestLinks(int delay)
    {
        tasks.CancelDebounce(LinksKey);
        Links = [];
        if (BindingSubtype is not { } subtype)
        {
            LinksStatus = "Выберите тип и подтип элемента.";
            return;
        }
        LinksStatus = "Загрузка свойств…";
        string filter = PropertyFilter;
        bool linkedOnly = LinkedOnly;
        _ = tasks.ExecuteWithDebounceAsync(LinksKey, async token =>
        {
            var result = await api.GetSubtypePropertyLinksAsync(subtype.Name, filter, linkedOnly, token);
            token.ThrowIfCancellationRequested();
            Links = result;
            LinksStatus = result.Count == 0 ? "Свойства не найдены." : string.Empty;
        }, delay, "Загрузка привязок", message => LinksStatus = message);
    }

    private Task CreateTypeAsync()
    {
        string name = Required(TypeName, "Введите название типа.");
        return WriteAsync(() => api.CreateElementTypeAsync(name), $"Тип «{name}» создан.", () => TypeName = string.Empty, LoadTypesAsync);
    }

    private Task CreateSubtypeAsync()
    {
        string name = Required(SubtypeName, "Введите название подтипа.");
        string parent = ParentType?.Name ?? throw new InvalidOperationException("Выберите родительский тип.");
        return WriteAsync(() => api.CreateElementSubtypeAsync(name, parent), $"Подтип «{name}» создан.",
            () => SubtypeName = string.Empty, LoadSubtypesAsync);
    }

    private Task CreatePropertyAsync()
    {
        string name = Required(PropertyName, "Введите название свойства.");
        string? unit = IsNumericProperty && !string.IsNullOrWhiteSpace(PropertyUnit) ? PropertyUnit.Trim() : null;
        var request = new CreateSubtypePropertyRequest(name, PropertyKindIndex == 2 ? true : null,
            PropertyKindIndex == 1 ? true : null, IsNumericProperty ? true : null, unit);
        return WriteAsync(() => api.CreateSubtypePropertyAsync(request), $"Свойство «{name}» создано.", () =>
        {
            PropertyName = string.Empty;
            PropertyUnit = string.Empty;
            if (BindingSubtype is not null) RequestLinks(0);
        });
    }

    private Task CreateAddressAsync()
    {
        string name = Required(AddressName, "Введите название адреса.");
        return WriteAsync(() => api.CreateCellAddressAsync(name), $"Адрес «{name}» создан.",
            () => AddressName = string.Empty, LoadAddressesAsync);
    }

    private Task CreateCellAsync()
    {
        string name = Required(CellName, "Введите имя ячейки.");
        string address = SelectedAddress?.Name ?? throw new InvalidOperationException("Выберите адрес.");
        return WriteAsync(() => api.CreateCellAsync(name, address), $"Ячейка «{name}» создана.", () => CellName = string.Empty);
    }

    private Task ToggleLinkAsync(SubtypePropertyLink link)
    {
        if (BindingSubtype is not { } subtype || !Links.Contains(link)) return Task.CompletedTask;
        bool enabled = !link.IsAssociated;
        return WriteAsync(() => api.SetSubtypePropertyLinkAsync(subtype.Name, link.Name, enabled),
            enabled ? $"«{link.Name}» привязано." : $"«{link.Name}» отвязано.", () => RequestLinks(0));
    }

    private async Task WriteAsync(Func<Task> write, string success, Action afterSave, Func<CancellationToken, Task>? refresh = null)
    {
        IsSaving = true;
        Error = string.Empty;
        Notice = string.Empty;
        try
        {
            await write();
            Notice = success;
            afterSave();
            if (refresh is not null)
            {
                await tasks.ExecuteAsync(() => refresh(_lifetime.Token), "Не удалось обновить справочник",
                    message => Error = message);
            }
        }
        finally { IsSaving = false; }
    }

    private static string Required(string value, string error) =>
        !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new InvalidOperationException(error);
    private void ShowError(string message)
    {
        Notice = string.Empty;
        Error = message;
    }

    public void Dispose()
    {
        tasks.CancelDebounce(LinksKey);
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(BindingType):
                RefreshBindingSubtypes(null);
                break;
            case nameof(BindingSubtype):
            case nameof(PropertyFilter):
            case nameof(LinkedOnly):
                RequestLinks(propertyName == nameof(PropertyFilter) ? 250 : 0);
                _toggleLinkCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(PropertyKindIndex):
                OnPropertyChanged(nameof(IsNumericProperty));
                break;
            case nameof(IsLoading):
            case nameof(IsSaving):
                OnPropertyChanged(nameof(CanEdit));
                _loadCommand?.RaiseCanExecuteChanged();
                _createTypeCommand?.RaiseCanExecuteChanged();
                _createSubtypeCommand?.RaiseCanExecuteChanged();
                _createPropertyCommand?.RaiseCanExecuteChanged();
                _createAddressCommand?.RaiseCanExecuteChanged();
                _createCellCommand?.RaiseCanExecuteChanged();
                _toggleLinkCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(Notice):
                OnPropertyChanged(nameof(HasNotice));
                break;
            case nameof(Error):
                OnPropertyChanged(nameof(HasError));
                break;
        }
    }
}
