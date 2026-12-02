using StorageClient.Redesign.Services;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public abstract class AdminTabViewModel(ICommandFactory commands, string loadOperation) : ViewModelBase, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private AsyncRelayCommand? _refreshCommand;
    private bool _isLoaded;
    private bool _isLoading;
    private bool _isSaving;
    private string _notice = string.Empty;
    private string _error = string.Empty;

    protected ICommandFactory Commands => commands;
    protected CancellationToken LifetimeToken => _lifetime.Token;
    public bool IsLoading { get => _isLoading; private set => Set(ref _isLoading, value); }
    public bool IsSaving { get => _isSaving; private set => Set(ref _isSaving, value); }
    public string Notice { get => _notice; private set => Set(ref _notice, value); }
    public string Error { get => _error; private set => Set(ref _error, value); }
    public bool HasNotice => Notice.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool CanEdit => !IsLoading && !IsSaving;
    public bool CanChooseRecord => CanEdit && !HasUnsavedChanges;
    public abstract bool HasUnsavedChanges { get; }
    public ICommand RefreshCommand => _refreshCommand ??= commands.CreateCommand(RefreshAsync, loadOperation, ShowError, () => CanChooseRecord);

    internal void EnsureLoaded()
    {
        if (!_isLoaded) RefreshCommand.Execute(null);
    }

    internal void Invalidate() => _isLoaded = false;

    private async Task RefreshAsync()
    {
        IsLoading = true;
        ClearStatus();
        CancellationToken token = _lifetime.Token;
        try
        {
            await LoadAsync(token);
            token.ThrowIfCancellationRequested();
            _isLoaded = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { IsLoading = false; }
    }

    protected abstract Task LoadAsync(CancellationToken token);

    protected async Task SaveAsync(Func<Task> send, Action apply, string notice, Func<Task>? afterSave = null,
        Func<Task<bool>>? confirm = null)
    {
        IsSaving = true;
        try
        {
            if (confirm is not null && !await confirm()) return;

            ClearStatus();
            await send();
            apply();
            Notice = notice;
            await (afterSave?.Invoke() ?? Task.CompletedTask);
        }
        finally { IsSaving = false; }
    }

    protected void ClearStatus() => Error = Notice = string.Empty;

    protected void ShowError(string message)
    {
        Notice = string.Empty;
        Error = message;
    }

    protected void DraftChanged()
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(CanChooseRecord));
        _refreshCommand?.RaiseCanExecuteChanged();
        RefreshEditCommands();
    }

    protected virtual void RefreshEditCommands() { }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        switch (propertyName)
        {
            case nameof(IsLoading):
            case nameof(IsSaving):
                OnPropertyChanged(nameof(CanEdit));
                DraftChanged();
                break;
            case nameof(Notice):
                OnPropertyChanged(nameof(HasNotice));
                break;
            case nameof(Error):
                OnPropertyChanged(nameof(HasError));
                break;
        }
    }

    public virtual void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
