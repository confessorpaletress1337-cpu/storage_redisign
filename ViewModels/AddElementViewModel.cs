using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Globalization;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AddElementViewModel(
    IApiService api, ITaskExecutionService tasks, ICommandFactory commands, Action onSaved) : ViewModelBase, IDisposable
{
    private const string PropertiesKey = "add-element-properties";
    private readonly CancellationTokenSource _lifetime = new();
    private IReadOnlyList<ElementSubtypeOption> _allSubtypes = [];
    private IReadOnlyList<ElementSubtypeOption> _subtypes = [];
    private IReadOnlyList<ElementPropertyInputViewModel> _properties = [];
    private ElementSubtypeOption? _selectedSubtype;
    private AsyncRelayCommand? _loadCommand;
    private AsyncRelayCommand? _saveCommand;
    private RelayCommand? _clearSubtypeCommand;
    private string _subtypeFilter = string.Empty;
    private string _elementName = string.Empty;
    private string _description = string.Empty;
    private string _error = string.Empty;
    private string _propertyStatus = "Выберите подтип элемента.";
    private bool _updatingSubtypes;
    private bool _isLoading;
    private bool _isLoadingProperties;
    private bool _propertiesLoaded;
    private bool _isSaving;

    public IReadOnlyList<ElementSubtypeOption> Subtypes { get => _subtypes; private set => Set(ref _subtypes, value); }
    public IReadOnlyList<ElementPropertyInputViewModel> Properties { get => _properties; private set => Set(ref _properties, value); }
    public ElementSubtypeOption? SelectedSubtype { get => _selectedSubtype; set => Set(ref _selectedSubtype, value); }
    public string SubtypeFilter { get => _subtypeFilter; set => Set(ref _subtypeFilter, value); }
    public string ElementName { get => _elementName; set => Set(ref _elementName, value); }
    public string Description { get => _description; set => Set(ref _description, value); }
    public string Error { get => _error; private set => Set(ref _error, value); }
    public string PropertyStatus { get => _propertyStatus; private set => Set(ref _propertyStatus, value); }
    public bool IsLoading { get => _isLoading; private set => Set(ref _isLoading, value); }
    public bool IsLoadingProperties { get => _isLoadingProperties; private set => Set(ref _isLoadingProperties, value); }
    private bool PropertiesLoaded { get => _propertiesLoaded; set => Set(ref _propertiesLoaded, value); }
    public bool IsSaving { get => _isSaving; private set => Set(ref _isSaving, value); }
    public bool CanEdit => !IsSaving;
    public bool HasError => Error.Length > 0;
    public bool HasPropertyStatus => PropertyStatus.Length > 0;
    public bool HasUnsavedChanges =>
        SelectedSubtype is not null || !string.IsNullOrWhiteSpace(ElementName) || !string.IsNullOrWhiteSpace(Description);

    public ICommand LoadCommand => _loadCommand ??= commands.CreateCommand(
        LoadAsync, "Загрузка подтипов", message => Error = message, () => !IsLoading && !IsSaving);
    public ICommand SaveCommand => _saveCommand ??= commands.CreateCommand(
        SaveAsync, "Добавление элемента", message => Error = message,
        () => !IsLoading && !IsLoadingProperties && !IsSaving && (SelectedSubtype is null || PropertiesLoaded));
    public ICommand ClearSubtypeCommand => _clearSubtypeCommand ??= commands.CreateCommand(
        () => SelectedSubtype = null, () => SelectedSubtype is not null && !IsSaving);

    private async Task LoadAsync()
    {
        IsLoading = true;
        CancellationToken token = _lifetime.Token;
        try
        {
            var subtypes = await api.GetElementSubtypesAsync(token);
            if (token.IsCancellationRequested) return;
            _allSubtypes = subtypes.Where(item => item.Id > 0).ToArray();
            ApplySubtypeFilter();
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally { IsLoading = false; }
    }

    private void ApplySubtypeFilter()
    {
        var previousId = SelectedSubtype?.Id;
        _updatingSubtypes = true;
        try
        {
            string filter = SubtypeFilter.Trim();
            Subtypes = filter.Length == 0 ? _allSubtypes : _allSubtypes
                .Where(subtype => subtype.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            SelectedSubtype = previousId is int id ? Subtypes.FirstOrDefault(subtype => subtype.Id == id) : null;
        }
        finally { _updatingSubtypes = false; }
        if (previousId != SelectedSubtype?.Id) RequestProperties();
    }

    private void RequestProperties()
    {
        tasks.CancelDebounce(PropertiesKey);
        PropertiesLoaded = false;
        Properties = [];
        if (SelectedSubtype?.Id is not int subtypeId)
        {
            IsLoadingProperties = false;
            PropertyStatus = "Выберите подтип элемента.";
            return;
        }

        IsLoadingProperties = true;
        PropertyStatus = "Загрузка свойств…";
        _ = tasks.ExecuteWithDebounceAsync(PropertiesKey, async token =>
        {
            var definitions = await api.GetSubtypePropertiesAsync(subtypeId, token);
            var numericPrefixes = definitions.Any(def => def.IsFinite != true && def.IsNumeric == true && !string.IsNullOrEmpty(def.Unit))
                ? api.GetUnitPrefixesAsync(token)
                : Task.FromResult<IReadOnlyList<string>>([]);
            var rows = await Task.WhenAll(definitions
                .Where(def => def.IsFinite == true || def.IsNumeric == true || def.IsBool == true)
                .Select(async def =>
                {
                    if (def.IsFinite == true)
                    {
                        var values = await api.GetPropertyFiniteValuesAsync(subtypeId, def.Id, token);
                        return new ElementPropertyInputViewModel(def, values.Select(value => value.Value).Distinct().ToArray(), []);
                    }
                    return new ElementPropertyInputViewModel(def, [],
                        def.IsNumeric == true && !string.IsNullOrEmpty(def.Unit) ? await numericPrefixes : []);
                }));
            token.ThrowIfCancellationRequested();
            Properties = rows;
            PropertyStatus = rows.Length == 0 ? "У этого подтипа нет свойств." : string.Empty;
            PropertiesLoaded = true;
            IsLoadingProperties = false;
        }, 100, "Загрузка свойств подтипа", message =>
        {
            IsLoadingProperties = false;
            PropertyStatus = message;
        });
    }

    private async Task SaveAsync()
    {
        Error = string.Empty;
        string name = ElementName.Trim();
        if (name.Length == 0 || SelectedSubtype?.Id is not int subtypeId || !PropertiesLoaded)
        {
            Error = "Введите название и выберите подтип элемента.";
            return;
        }

        List<ElementPropertyValue> values = [];
        foreach (var row in Properties)
        {
            if (!row.TryGetValue(out ElementPropertyValue? value))
            {
                Error = $"«{row.Name}»: введите число.";
                return;
            }
            if (value is not null) values.Add(value);
        }

        string description = Description.Trim();
        IsSaving = true;
        try
        {
            await api.AddElementAsync(new(name, subtypeId, description.Length == 0 ? null : description, values));
        }
        finally { IsSaving = false; }
        onSaved();
    }

    public void Dispose()
    {
        tasks.CancelDebounce(PropertiesKey);
        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(SubtypeFilter):
                ApplySubtypeFilter();
                break;
            case nameof(SelectedSubtype):
                _clearSubtypeCommand?.RaiseCanExecuteChanged();
                if (!_updatingSubtypes) RequestProperties();
                break;
            case nameof(IsSaving):
                OnPropertyChanged(nameof(CanEdit));
                _clearSubtypeCommand?.RaiseCanExecuteChanged();
                goto case nameof(IsLoading);
            case nameof(IsLoading):
            case nameof(IsLoadingProperties):
            case nameof(PropertiesLoaded):
                _loadCommand?.RaiseCanExecuteChanged();
                _saveCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(Error):
                OnPropertyChanged(nameof(HasError));
                break;
            case nameof(PropertyStatus):
                OnPropertyChanged(nameof(HasPropertyStatus));
                break;
        }
    }
}

public sealed class ElementPropertyInputViewModel(
    SubtypePropertyOption definition, IReadOnlyList<string> finiteValues, IReadOnlyList<string> prefixes) : ViewModelBase
{
    private string _value = string.Empty;
    private string _unitPrefix = string.Empty;
    private int _booleanIndex;

    public string Name => definition.Name;
    public bool IsFinite => definition.IsFinite == true;
    public bool IsNumeric => !IsFinite && definition.IsNumeric == true;
    public bool IsBoolean => !IsFinite && !IsNumeric && definition.IsBool == true;
    public IReadOnlyList<string> FiniteValues => finiteValues;
    public IReadOnlyList<ElementPropertyUnit> Units { get; } = string.IsNullOrWhiteSpace(definition.Unit)
        ? [] : new[] { string.Empty }.Concat(prefixes.Where(prefix => !string.IsNullOrEmpty(prefix))).Distinct()
            .Select(prefix => new ElementPropertyUnit(prefix, prefix + definition.Unit)).ToArray();
    public bool HasUnits => Units.Count != 0;
    public string Value { get => _value; set => Set(ref _value, value); }
    public string UnitPrefix { get => _unitPrefix; set => Set(ref _unitPrefix, value); }
    public int BooleanIndex { get => _booleanIndex; set => Set(ref _booleanIndex, value); }

    public bool TryGetValue(out ElementPropertyValue? result)
    {
        result = null;
        if (IsBoolean)
        {
            if (BooleanIndex is 1 or 2) result = new(definition.Id, BoolValue: BooleanIndex == 1);
            return true;
        }
        if (string.IsNullOrWhiteSpace(Value)) return true;
        if (IsFinite)
        {
            result = new(definition.Id, StringValue: Value.Trim());
            return true;
        }
        if (!double.TryParse(Value.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double numeric)
            || !double.IsFinite(numeric))
            return false;
        result = new(definition.Id, NumericValue: numeric, Unit: definition.Unit,
            UnitPrefix: string.IsNullOrWhiteSpace(UnitPrefix) ? null : UnitPrefix);
        return true;
    }
}

public sealed record ElementPropertyUnit(string Prefix, string Label);
