using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;

namespace StorageClient.Redesign.ViewModels;

public sealed class AdminElementSearchViewModel(IApiService api, ITaskExecutionService tasks, ICommandFactory commands)
    : AdminTabViewModel(commands, "Загрузка подтипов")
{
    private const string SearchKey = "admin-elements-by-subtype";
    private IReadOnlyList<AdminCatalogItem> _subtypes = [];
    private IReadOnlyList<AdminCatalogItem> _elements = [];
    private AdminCatalogItem? _selectedSubtype;
    private string _search = string.Empty;
    private string _resultsStatus = "Выберите подтип.";

    public override bool HasUnsavedChanges => false;
    public string Search { get => _search; set => Set(ref _search, value); }
    public IReadOnlyList<AdminCatalogItem> Subtypes { get => _subtypes; private set => Set(ref _subtypes, value); }
    public IReadOnlyList<AdminCatalogItem> Elements { get => _elements; private set => Set(ref _elements, value); }
    public AdminCatalogItem? SelectedSubtype { get => _selectedSubtype; set => Set(ref _selectedSubtype, value); }
    public string ResultsStatus { get => _resultsStatus; private set => Set(ref _resultsStatus, value); }

    protected override async Task LoadAsync(CancellationToken token)
    {
        int? id = SelectedSubtype?.Id;
        var result = await api.GetAdminCatalogAsync(AdminCatalogKind.Subtype, Search, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        SelectedSubtype = null;
        Subtypes = result.Where(item => item.Id > 0).ToArray();
        SelectedSubtype = Subtypes.FirstOrDefault(item => item.Id == id);
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName != nameof(SelectedSubtype)) return;

        tasks.CancelDebounce(SearchKey);
        ClearStatus();
        Elements = [];
        if (SelectedSubtype is not { } subtype)
        {
            ResultsStatus = "Выберите подтип.";
            return;
        }

        ResultsStatus = "Загрузка элементов…";
        _ = tasks.ExecuteWithDebounceAsync(SearchKey, async token =>
        {
            var result = await api.GetAdminCatalogAsync(AdminCatalogKind.Element, subtypeId: subtype.Id, cancellationToken: token);
            token.ThrowIfCancellationRequested();
            Elements = result;
            ResultsStatus = result.Count == 0 ? "Элементы не найдены." : $"Найдено: {result.Count}";
        }, 200, "Загрузка элементов по подтипу", message =>
        {
            ResultsStatus = string.Empty;
            ShowError(message);
        });
    }

    public override void Dispose()
    {
        tasks.CancelDebounce(SearchKey);
        base.Dispose();
    }
}
