using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AdminCatalogViewModel(IApiService api, ICommandFactory commands, AdminCatalogKind kind, string title,
    Func<string, string, string, Task<bool>> confirmAction, Func<Task> onCatalogChanged)
    : AdminTabViewModel(commands, $"Загрузка: {title}")
{
    private IReadOnlyList<AdminCatalogItem> _items = [];
    private AdminCatalogItem? _selectedItem;
    private string _search = string.Empty;
    private string _name = string.Empty;
    private AsyncRelayCommand? _saveCommand;
    private AsyncRelayCommand? _deleteCommand;
    private RelayCommand? _resetCommand;

    public string Title => title;
    public IReadOnlyList<AdminCatalogItem> Items { get => _items; private set => Set(ref _items, value); }
    public AdminCatalogItem? SelectedItem { get => _selectedItem; set => Set(ref _selectedItem, value); }
    public string Search { get => _search; set => Set(ref _search, value); }
    public string Name { get => _name; set => Set(ref _name, value); }
    public bool HasSelection => SelectedItem is not null;
    public bool NeedsSelection => !HasSelection;
    public override bool HasUnsavedChanges => SelectedItem is { } item && Name != item.Name;

    public ICommand SaveCommand => _saveCommand ??=
        Commands.CreateCommand(SaveItemAsync, "Сохранение записи", ShowError, () => CanEdit && HasUnsavedChanges);
    public ICommand DeleteCommand => _deleteCommand ??=
        Commands.CreateCommand(DeleteItemAsync, "Удаление записи", ShowError, () => CanChooseRecord && HasSelection);
    public ICommand ResetCommand => _resetCommand ??=
        Commands.CreateCommand(RestoreName, () => CanEdit && HasUnsavedChanges);

    protected override async Task LoadAsync(CancellationToken token)
    {
        int? selectedId = SelectedItem?.Id;
        var items = await api.GetAdminCatalogAsync(kind, Search, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        Items = items.Where(item => item.Id > 0).ToArray();
        SelectedItem = Items.FirstOrDefault(item => item.Id == selectedId);
    }

    private Task SaveItemAsync()
    {
        if (SelectedItem is not { } item) return Task.CompletedTask;
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidOperationException("Введите название.");

        var updated = item with { Name = Name.Trim() };
        return SaveAsync(() => api.UpdateAdminCatalogItemAsync(kind, updated), () =>
        {
            Items = Items.Select(row => row.Id == updated.Id ? updated : row)
                .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            SelectedItem = updated;
            Invalidate();
        }, $"«{updated.Name}» сохранено.", onCatalogChanged);
    }

    private Task DeleteItemAsync()
    {
        if (SelectedItem is not { } item) return Task.CompletedTask;

        return SaveAsync(() => api.DeleteAdminCatalogItemAsync(kind, item.Id), () =>
        {
            SelectedItem = null;
            Items = Items.Where(row => row.Id != item.Id).ToArray();
        }, $"«{item.Name}» удалено.", onCatalogChanged,
        () => confirmAction("Удаление записи", $"Удалить «{item.Name}» (№ {item.Id}) из раздела «{title}»? Это действие нельзя отменить.", "Удалить"));
    }

    private void RestoreName()
    {
        Name = SelectedItem?.Name ?? string.Empty;
        ClearStatus();
    }

    protected override void RefreshEditCommands()
    {
        _saveCommand?.RaiseCanExecuteChanged();
        _deleteCommand?.RaiseCanExecuteChanged();
        _resetCommand?.RaiseCanExecuteChanged();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(SelectedItem))
        {
            RestoreName();
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(NeedsSelection));
        }
        if (propertyName is nameof(SelectedItem) or nameof(Name)) DraftChanged();
    }
}
