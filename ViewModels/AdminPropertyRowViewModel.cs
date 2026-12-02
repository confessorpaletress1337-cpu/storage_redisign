using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Globalization;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AdminPropertyRowViewModel(AdminPropertyValue original, int subtypeId, IApiService api,
    ICommandFactory commands, Action<string> showError) : ViewModelBase, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private AdminPropertyValue _original = original;
    private string _value = original.Value ?? string.Empty;
    private string _unitPrefix = original.UnitPrefix ?? string.Empty;
    private IReadOnlyList<string> _options = [];
    private AsyncRelayCommand? _loadOptionsCommand;
    private bool _optionsLoaded;

    public string Name => _original.Name;
    public string Unit => _original.Unit ?? string.Empty;
    public bool HasUnit => Unit.Length > 0;
    public string Value { get => _value; set => Set(ref _value, value); }
    public string UnitPrefix { get => _unitPrefix; set => Set(ref _unitPrefix, value); }
    public IReadOnlyList<string> Options { get => _options; private set => Set(ref _options, value); }
    public bool HasUnsavedChanges => Value != (_original.Value ?? string.Empty) || UnitPrefix != (_original.UnitPrefix ?? string.Empty);
    public ICommand LoadOptionsCommand => _loadOptionsCommand ??=
        commands.CreateCommand(LoadOptionsAsync, "Загрузка вариантов свойства", showError, () => !_optionsLoaded);

    private async Task LoadOptionsAsync()
    {
        CancellationToken token = _lifetime.Token;
        try
        {
            if (HasUnit)
            {
                var prefixes = await api.GetUnitPrefixesAsync(token);
                token.ThrowIfCancellationRequested();
                Options = new[] { string.Empty, UnitPrefix }.Concat(prefixes).Distinct().ToArray();
            }
            else if (subtypeId > 0)
            {
                var values = await api.GetPropertyFiniteValuesAsync(subtypeId, _original.PropertyId, token);
                token.ThrowIfCancellationRequested();
                Options = values.Select(item => item.Value).Distinct().ToArray();
            }
            _optionsLoaded = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    public AdminPropertyValue ToRequest()
    {
        if (!HasUnsavedChanges) return _original;
        string value = Value.Trim();
        if (HasUnit && Value != (_original.Value ?? string.Empty) && value.Length != 0
            && (!double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                || !double.IsFinite(number)))
            throw new InvalidOperationException($"Введите число для свойства «{Name}».");

        return _original with
        {
            Value = value,
            UnitPrefix = UnitPrefix == (_original.UnitPrefix ?? string.Empty) ? _original.UnitPrefix : UnitPrefix.Trim()
        };
    }

    public void Accept(AdminPropertyValue value)
    {
        _original = value;
        Reset();
    }

    public void Reset()
    {
        Value = _original.Value ?? string.Empty;
        UnitPrefix = _original.UnitPrefix ?? string.Empty;
        OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName is nameof(Value) or nameof(UnitPrefix)) OnPropertyChanged(nameof(HasUnsavedChanges));
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
