using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.ComponentModel;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AdminElementPropertiesViewModel(IApiService api, ITaskExecutionService tasks, ICommandFactory commands,
    Func<Task> onStorageChanged)
    : AdminTabViewModel(commands, "Загрузка элементов")
{
    private const string LoadKey = "admin-element-property-rows";
    private IReadOnlyList<AdminCatalogItem> _elements = [];
    private IReadOnlyList<AdminPropertyRowViewModel> _properties = [];
    private AdminCatalogItem? _selectedElement;
    private AsyncRelayCommand? _saveCommand;
    private RelayCommand? _resetCommand;
    private string _search = string.Empty;
    private string _detailsStatus = "Выберите элемент.";

    public IReadOnlyList<AdminCatalogItem> Elements { get => _elements; private set => Set(ref _elements, value); }
    public IReadOnlyList<AdminPropertyRowViewModel> Properties { get => _properties; private set => Set(ref _properties, value); }
    public AdminCatalogItem? SelectedElement { get => _selectedElement; set => Set(ref _selectedElement, value); }
    public string Search { get => _search; set => Set(ref _search, value); }
    public string DetailsStatus { get => _detailsStatus; private set => Set(ref _detailsStatus, value); }
    public override bool HasUnsavedChanges => Properties.Any(property => property.HasUnsavedChanges);

    public ICommand SaveCommand => _saveCommand ??=
        Commands.CreateCommand(SavePropertiesAsync, "Сохранение свойств элемента", ShowError, () => CanEdit && HasUnsavedChanges);
    public ICommand ResetCommand => _resetCommand ??=
        Commands.CreateCommand(ResetProperties, () => CanEdit && HasUnsavedChanges);

    protected override async Task LoadAsync(CancellationToken token)
    {
        int? id = SelectedElement?.Id;
        var elements = await api.GetAdminCatalogAsync(AdminCatalogKind.Element, Search, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        SelectedElement = null;
        Elements = elements.Where(item => item.Id > 0).ToArray();
        SelectedElement = Elements.FirstOrDefault(item => item.Id == id);
    }

    private void LoadProperties()
    {
        tasks.CancelDebounce(LoadKey);
        ClearStatus();
        SetRows([]);
        if (SelectedElement is not { } element)
        {
            DetailsStatus = "Выберите элемент.";
            return;
        }

        DetailsStatus = "Загрузка свойств…";
        _ = tasks.ExecuteWithDebounceAsync(LoadKey, async token =>
        {
            var result = await api.GetAdminElementPropertiesAsync(element.Id, token);
            token.ThrowIfCancellationRequested();
            SetRows((result.Properties ?? []).Select(value =>
                new AdminPropertyRowViewModel(value, element.ElementSubtypeId, api, Commands, ShowError)).ToArray());
            DetailsStatus = Properties.Count == 0 ? "У элемента нет свойств." : string.Empty;
        }, 150, "Загрузка свойств элемента", message =>
        {
            DetailsStatus = string.Empty;
            ShowError(message);
        });
    }

    private Task SavePropertiesAsync()
    {
        if (SelectedElement is not { } element) return Task.CompletedTask;
        var properties = Properties.Select(row => row.ToRequest()).ToArray();
        return SaveAsync(() => api.UpdateAdminElementPropertiesAsync(element.Id, properties), () =>
        {
            for (int i = 0; i < properties.Length; i++) Properties[i].Accept(properties[i]);
            DraftChanged();
        }, $"Свойства элемента «{element.Name}» сохранены.", onStorageChanged);
    }

    private void ResetProperties()
    {
        foreach (var row in Properties) row.Reset();
        ClearStatus();
    }

    private void SetRows(IReadOnlyList<AdminPropertyRowViewModel> rows)
    {
        foreach (var row in Properties)
        {
            row.PropertyChanged -= OnRowChanged;
            row.Dispose();
        }
        Properties = rows;
        foreach (var row in Properties) row.PropertyChanged += OnRowChanged;
        DraftChanged();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AdminPropertyRowViewModel.HasUnsavedChanges)) DraftChanged();
    }

    protected override void RefreshEditCommands()
    {
        _saveCommand?.RaiseCanExecuteChanged();
        _resetCommand?.RaiseCanExecuteChanged();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(SelectedElement)) LoadProperties();
    }

    public override void Dispose()
    {
        tasks.CancelDebounce(LoadKey);
        SetRows([]);
        base.Dispose();
    }
}
