using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Globalization;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class EditContainerViewModel(
    ContainerWithDetailDto container, IApiService apiService, ICommandFactory commands) : ViewModelBase
{
    private const int RollPackageTypeId = 2;
    private readonly CancellationTokenSource _windowLifetime = new();
    private AsyncRelayCommand? _loadCommand;
    private AsyncRelayCommand? _saveCommand;
    private IReadOnlyList<CellOption> _cells = [];
    private IReadOnlyList<PackageTypeDto> _packageTypes = [];
    private CellOption? _selectedCell;
    private PackageTypeDto? _selectedPackageType;
    private string _count = container.Count.ToString(CultureInfo.CurrentCulture);
    private string _article = container.Article?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
    private string _description = container.Description ?? string.Empty;
    private string _packageStep = container.PackageStep?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
    private string _errorMessage = string.Empty;
    private bool _isLoading;
    private bool _isSaving;
    private bool? _dialogResult;

    public string ContainerTitle => $"Контейнер №{container.DisplayName} · {container.ElementName}";
    public IReadOnlyList<CellOption> Cells { get => _cells; private set => Set(ref _cells, value); }
    public IReadOnlyList<PackageTypeDto> PackageTypes { get => _packageTypes; private set => Set(ref _packageTypes, value); }
    public CellOption? SelectedCell { get => _selectedCell; set => Set(ref _selectedCell, value); }
    public PackageTypeDto? SelectedPackageType { get => _selectedPackageType; set => Set(ref _selectedPackageType, value); }
    public string Count { get => _count; set => Set(ref _count, value); }
    public string Article { get => _article; set => Set(ref _article, value); }
    public string Description { get => _description; set => Set(ref _description, value); }
    public string PackageStep { get => _packageStep; set => Set(ref _packageStep, value); }
    public string ErrorMessage { get => _errorMessage; private set => Set(ref _errorMessage, value); }
    public bool IsLoading { get => _isLoading; private set => Set(ref _isLoading, value); }
    public bool IsSaving { get => _isSaving; private set => Set(ref _isSaving, value); }
    public bool? DialogResult { get => _dialogResult; private set => Set(ref _dialogResult, value); }

    public bool NeedsPackageStep => SelectedPackageType?.Id == RollPackageTypeId;
    public bool CanEdit => !IsLoading && !IsSaving;
    public ICommand LoadCommand => _loadCommand ??= commands.CreateCommand(
        LoadAsync, "Загрузка ячеек и упаковок", message => ErrorMessage = message, () => CanEdit);
    public ICommand SaveCommand => _saveCommand ??= commands.CreateCommand(
        SaveAsync, "Редактирование контейнера", message => ErrorMessage = message,
        () => CanEdit && SelectedCell is not null && SelectedPackageType is not null);

    public void Close()
    {
        _windowLifetime.Cancel();
        _windowLifetime.Dispose();
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        ErrorMessage = string.Empty;
        CancellationToken token = _windowLifetime.Token;
        try
        {
            var cells = apiService.GetCellsAsync(token);
            var packages = apiService.GetPackageTypesAsync(token);
            await Task.WhenAll(cells, packages);
            if (token.IsCancellationRequested) return;
            Cells = await cells;
            PackageTypes = await packages;
            SelectedCell = Cells.FirstOrDefault(cell => cell.Id == container.CellId);
            SelectedPackageType = PackageTypes.FirstOrDefault(type => type.Id == container.PackageTypeId);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The window was closed before the selectors were loaded.
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task SaveAsync()
    {
        if (SelectedCell is not { } cell || SelectedPackageType is not { } package) return;

        ErrorMessage = string.Empty;
        if (!int.TryParse(Count, out int count) || count <= 0)
        {
            ErrorMessage = "Укажите целое количество больше нуля.";
            return;
        }

        int? changedArticle = null;
        if (!string.IsNullOrWhiteSpace(Article))
        {
            if (!int.TryParse(Article, out int article))
            {
                ErrorMessage = "Артикул должен быть целым числом.";
                return;
            }
            if (article != container.Article) changedArticle = article;
        }

        decimal? step = null;
        if (NeedsPackageStep)
        {
            if (!decimal.TryParse(PackageStep.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal value) || value <= 0)
            {
                ErrorMessage = "Для ленты или катушки укажите шаг больше нуля.";
                return;
            }
            step = value;
        }

        try
        {
            IsSaving = true;
            await apiService.EditContainerAsync(container.Id, new(cell.Id, count,
                string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(), package.Id, step, changedArticle));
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
            case nameof(IsLoading):
            case nameof(IsSaving):
                OnPropertyChanged(nameof(CanEdit));
                _loadCommand?.RaiseCanExecuteChanged();
                _saveCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(SelectedCell):
                _saveCommand?.RaiseCanExecuteChanged();
                break;
            case nameof(SelectedPackageType):
                OnPropertyChanged(nameof(NeedsPackageStep));
                _saveCommand?.RaiseCanExecuteChanged();
                break;
        }
    }
}
