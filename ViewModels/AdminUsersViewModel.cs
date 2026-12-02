using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.Services;
using System.Windows.Input;

namespace StorageClient.Redesign.ViewModels;

public sealed class AdminUsersViewModel(IApiService api, ITaskExecutionService tasks, ICommandFactory commands,
    Func<string, string, string, Task<bool>> confirmAction) : AdminTabViewModel(commands, "Загрузка пользователей")
{
    private IReadOnlyList<AdminUserOption> _users = [];
    private IReadOnlyList<AdminUserLookup> _organizations = [];
    private IReadOnlyList<AdminUserLookup> _positions = [];
    private AdminUserOption? _selectedUser;
    private bool _isCreating;
    private string _login = string.Empty;
    private string _password = string.Empty;
    private string _firstName = string.Empty;
    private string _lastName = string.Empty;
    private string _surname = string.Empty;
    private string _phoneWork = string.Empty;
    private string _email = string.Empty;
    private int? _organizationId;
    private int? _positionId;
    private RelayCommand? _createCommand;
    private RelayCommand? _resetCommand;
    private AsyncRelayCommand? _saveCommand;
    private AsyncRelayCommand? _deactivateCommand;

    public IReadOnlyList<AdminUserOption> Users { get => _users; private set => Set(ref _users, value); }
    public IReadOnlyList<AdminUserLookup> Organizations { get => _organizations; private set => Set(ref _organizations, value); }
    public IReadOnlyList<AdminUserLookup> Positions { get => _positions; private set => Set(ref _positions, value); }
    public AdminUserOption? SelectedUser { get => _selectedUser; set => Set(ref _selectedUser, value); }
    public bool IsCreating { get => _isCreating; private set => Set(ref _isCreating, value); }
    public string Login { get => _login; set => Set(ref _login, value); }
    public string Password { get => _password; set => Set(ref _password, value); }
    public string FirstName { get => _firstName; set => Set(ref _firstName, value); }
    public string LastName { get => _lastName; set => Set(ref _lastName, value); }
    public string Surname { get => _surname; set => Set(ref _surname, value); }
    public string PhoneWork { get => _phoneWork; set => Set(ref _phoneWork, value); }
    public string Email { get => _email; set => Set(ref _email, value); }
    public int? OrganizationId { get => _organizationId; set => Set(ref _organizationId, value); }
    public int? PositionId { get => _positionId; set => Set(ref _positionId, value); }
    public bool HasEditor => IsCreating || SelectedUser is not null;
    public bool NeedsSelection => !HasEditor;
    public bool CanEditUser => CanEdit && _lookupsLoaded;
    public string EditorTitle => IsCreating ? "Новый пользователь" : "Редактирование пользователя";
    public string PasswordLabel => IsCreating ? "Пароль" : "Новый пароль (необязательно)";
    public string SaveLabel => IsCreating ? "Создать пользователя" : "Сохранить";
    public override bool HasUnsavedChanges => HasEditor && _lookupsLoaded &&
        (Login != (SelectedUser?.Login ?? "") || Password.Length != 0
         || FirstName != (SelectedUser?.FirstName ?? "") || LastName != (SelectedUser?.LastName ?? "")
         || Surname != (SelectedUser?.Surname ?? "") || PhoneWork != (SelectedUser?.PhoneWork ?? "")
         || Email != (SelectedUser?.Email ?? "") || (OrganizationId ?? 0) != (SelectedUser?.OrganizationId ?? 0)
         || (PositionId ?? 0) != (SelectedUser?.PositionId ?? 0));

    public ICommand CreateCommand => _createCommand ??= Commands.CreateCommand(StartCreate, () => CanEditUser && !HasUnsavedChanges && !IsCreating);
    public ICommand ResetCommand => _resetCommand ??= Commands.CreateCommand(ResetEditor, () => CanEditUser && HasEditor);
    public ICommand SaveCommand => _saveCommand ??=
        Commands.CreateCommand(SaveUserAsync, "Сохранение пользователя", ShowError, () => CanEditUser && HasUnsavedChanges);
    public ICommand DeactivateCommand => _deactivateCommand ??= Commands.CreateCommand(DeactivateUserAsync,
        "Деактивация пользователя", ShowError, () => CanChooseRecord && SelectedUser is not null);
    private bool _lookupsLoaded;

    protected override async Task LoadAsync(CancellationToken token)
    {
        int? id = SelectedUser?.Id;
        var (userItems, userError) = await LoadListAsync(
            () => api.GetAdminUsersAsync(token), "Пользователи (GetFilteredAndSortedUsers)");
        token.ThrowIfCancellationRequested();
        var (organizationItems, organizationError) = await LoadListAsync(
            () => api.GetAdminOrganizationsAsync(token), "Организации (GetFilteredOrganisations)");
        token.ThrowIfCancellationRequested();
        var (positionItems, positionError) = await LoadListAsync(
            () => api.GetAdminPositionsAsync(token), "Должности (GetFilteredUserPositions)");
        token.ThrowIfCancellationRequested();

        _lookupsLoaded = organizationItems is not null && positionItems is not null;
        if (organizationItems is not null) Organizations = organizationItems;
        if (positionItems is not null) Positions = positionItems;
        if (userItems is not null) SetUsers(userItems, id);

        string error = string.Join(Environment.NewLine, new[] { userError, organizationError, positionError }.OfType<string>());
        if (error.Length > 0) ShowError(error);
    }

    private async Task<(IReadOnlyList<T>? Items, string? Error)> LoadListAsync<T>(
        Func<Task<IReadOnlyList<T>>> load, string operation)
    {
        IReadOnlyList<T>? items = null;
        string? error = null;
        await tasks.ExecuteAsync(async () =>
        {
            try { items = await load(); }
            catch (HttpRequestException ex) when (ex.StatusCode is { } status)
            {
                error = $"{operation}: HTTP {(int)status}.";
            }
        }, operation, message => error = message);
        return (items, error);
    }

    private void StartCreate()
    {
        SelectedUser = null;
        IsCreating = true;
        RestoreFields();
    }

    private void ResetEditor()
    {
        IsCreating = false;
        RestoreFields();
    }

    private Task SaveUserAsync()
    {
        if (string.IsNullOrWhiteSpace(Login)) throw new InvalidOperationException("Введите логин.");
        if (IsCreating && string.IsNullOrWhiteSpace(Password)) throw new InvalidOperationException("Введите пароль.");

        var request = new AdminUserRequest
        {
            Id = SelectedUser?.Id, Login = Login.Trim(), Password = string.IsNullOrWhiteSpace(Password) ? null : Password,
            FirstName = FirstName.Trim(), LastName = LastName.Trim(), Surname = Surname.Trim(),
            PhoneWork = PhoneWork.Trim(), Email = Email.Trim(),
            OrganizationId = OrganizationId ?? SelectedUser?.OrganizationId ?? 0,
            PositionId = PositionId ?? SelectedUser?.PositionId ?? 0
        };
        bool isNew = request.Id is null;
        return SaveAsync(() => api.SaveAdminUserAsync(request), () =>
        {
            IsCreating = false;
            Password = string.Empty;
            if (request.Id is int id)
            {
                var updated = new AdminUserOption(id, request.Login, request.FirstName, request.LastName, request.Surname,
                    request.PhoneWork, request.Email, request.OrganizationId, request.PositionId);
                SetUsers(Users.Select(row => row.Id == id ? updated : row), id);
            }
            else RestoreFields();
        }, isNew ? $"Пользователь «{request.Login}» создан." : $"Пользователь «{request.Login}» сохранён.",
            afterSave: isNew ? RefreshAfterCreateAsync : null);
    }

    private Task RefreshAfterCreateAsync()
    {
        Invalidate();
        return tasks.ExecuteAsync(async () => SetUsers(await api.GetAdminUsersAsync(LifetimeToken), null),
            "Пользователь создан, но не удалось обновить список", ShowError);
    }

    private Task DeactivateUserAsync()
    {
        if (SelectedUser is not { } user) return Task.CompletedTask;
        return SaveAsync(() => api.DeactivateAdminUserAsync(user.Id),
            () => SetUsers(Users.Where(row => row.Id != user.Id), null),
            $"Пользователь «{user.Login}» деактивирован.",
            confirm: () => confirmAction("Деактивация пользователя",
                $"Деактивировать учётную запись «{user.Login}» (№ {user.Id})? Пользователь потеряет доступ к складу.", "Деактивировать"));
    }

    private void SetUsers(IEnumerable<AdminUserOption> users, int? id)
    {
        Users = users.Where(user => user.Id > 0).OrderBy(user => user.Login, StringComparer.CurrentCultureIgnoreCase).ToArray();
        SelectedUser = Users.FirstOrDefault(user => user.Id == id);
    }

    private void RestoreFields()
    {
        Login = SelectedUser?.Login ?? "";
        FirstName = SelectedUser?.FirstName ?? "";
        LastName = SelectedUser?.LastName ?? "";
        Surname = SelectedUser?.Surname ?? "";
        PhoneWork = SelectedUser?.PhoneWork ?? "";
        Email = SelectedUser?.Email ?? "";
        OrganizationId = SelectedUser?.OrganizationId is > 0 ? SelectedUser.OrganizationId : null;
        PositionId = SelectedUser?.PositionId is > 0 ? SelectedUser.PositionId : null;
        Password = string.Empty;
        if (_lookupsLoaded) ClearStatus();
    }

    protected override void RefreshEditCommands()
    {
        _createCommand?.RaiseCanExecuteChanged();
        _resetCommand?.RaiseCanExecuteChanged();
        _saveCommand?.RaiseCanExecuteChanged();
        _deactivateCommand?.RaiseCanExecuteChanged();
    }

    protected override void OnPropertyChanged(string? propertyName)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(CanEdit)) OnPropertyChanged(nameof(CanEditUser));
        if (propertyName == nameof(SelectedUser) && SelectedUser is not null)
        {
            IsCreating = false;
            RestoreFields();
        }
        if (propertyName is nameof(SelectedUser) or nameof(IsCreating))
        {
            OnPropertyChanged(nameof(HasEditor));
            OnPropertyChanged(nameof(NeedsSelection));
            OnPropertyChanged(nameof(EditorTitle));
            OnPropertyChanged(nameof(PasswordLabel));
            OnPropertyChanged(nameof(SaveLabel));
        }
        if (propertyName is nameof(SelectedUser) or nameof(IsCreating) or nameof(Login) or nameof(Password) or nameof(FirstName)
            or nameof(LastName) or nameof(Surname) or nameof(PhoneWork) or nameof(Email) or nameof(OrganizationId) or nameof(PositionId))
            DraftChanged();
    }

    public override void Dispose()
    {
        Password = string.Empty;
        base.Dispose();
    }
}
