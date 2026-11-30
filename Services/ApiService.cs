using Duende.IdentityModel.OidcClient;
using Duende.IdentityModel.OidcClient.Results;
using StorageClient.Redesign.DTOs;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace StorageClient.Redesign.Services;

public interface IApiService
{
    Task SignInAsync(bool forceAccountSelection = false);
    Task<IReadOnlyList<ContainerWithDetailDto>> GetContainersAsync(
        SortRequestDto request,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DocumentTypeDto>> GetDocumentTypesAsync(
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DocumentDto>> GetDocumentsAsync(
        int documentTypeId,
        string nameFilter,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContainerHistoryDto>> GetHistoryAsync(
        int containerId, CancellationToken cancellationToken = default);
    Task<ElementPropertiesDto> GetElementPropertiesAsync(
        int elementId, CancellationToken cancellationToken = default);
    Task<string> DownloadHistoryDocumentAsync(int documentId, CancellationToken cancellationToken = default);
    Task EditContainerPriceAsync(EditContainerPriceDto price, CancellationToken cancellationToken = default);
}

public sealed class ApiService : IApiService, IDisposable
{
    private readonly IAppSettings _settings;
    private readonly IAuthStateService _authState;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(45) };

    public ApiService(IAppSettings settings, IAuthStateService authState)
    {
        _settings = settings;
        _authState = authState;
    }

    public async Task<IReadOnlyList<ContainerWithDetailDto>> GetContainersAsync(
        SortRequestDto request,
        CancellationToken cancellationToken = default) =>
        await PostAsync<List<ContainerWithDetailDto>>(
            "api/Container/GetFilteredAndSortedContainerssWithDetails",
            request,
            cancellationToken);

    public async Task<IReadOnlyList<DocumentTypeDto>> GetDocumentTypesAsync(
        CancellationToken cancellationToken = default) =>
        await PostAsync<List<DocumentTypeDto>>(
            "api/DocumentType/GetFilteredAndSortedDocumentTypes",
            new SortRequestDto { Sorts = "Name" },
            cancellationToken);

    public async Task<IReadOnlyList<DocumentDto>> GetDocumentsAsync(
        int documentTypeId,
        string nameFilter,
        CancellationToken cancellationToken = default)
    {
        string filters = $"TypeId=={documentTypeId}";
        if (!string.IsNullOrWhiteSpace(nameFilter))
        {
            filters += $",Name@=*{nameFilter.Trim()}";
        }

        return await PostAsync<List<DocumentDto>>(
            "api/Document/GetFilteredAndSortedDocuments",
            new SortRequestDto
            {
                Sorts = "Name",
                Filters = filters
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<ContainerHistoryDto>> GetHistoryAsync(
        int containerId, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await SendAsync(
            () => new(HttpMethod.Get, $"api/Container/History?containerId={containerId}"), cancellationToken);
        return await ReadJsonAsync<List<ContainerHistoryDto>>(response, cancellationToken);
    }

    public async Task<ElementPropertiesDto> GetElementPropertiesAsync(
        int elementId, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await SendAsync(
            () => new(HttpMethod.Get, $"api/ElementSubtypePropertyHasElement/{elementId}/properties"),
            cancellationToken);
        return await ReadJsonAsync<ElementPropertiesDto>(response, cancellationToken);
    }

    public async Task<string> DownloadHistoryDocumentAsync(
        int documentId, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await SendAsync(
            () => new(HttpMethod.Get, $"api/Document/Download/{documentId}"), cancellationToken);

        // Choose the extension from known content types; never use a path supplied by the API.
        string? mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        string? extension = mediaType switch
        {
            "application/pdf" => ".pdf",
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "application/msword" => ".doc",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document" => ".docx",
            "application/vnd.ms-excel" => ".xls",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" => ".xlsx",
            _ => null
        };
        if (extension is null && (mediaType is null or "application/octet-stream"))
        {
            var disposition = response.Content.Headers.ContentDisposition;
            string? declaredExtension = Path.GetExtension((disposition?.FileNameStar ?? disposition?.FileName)?.Trim('"'))
                ?.ToLowerInvariant();
            if (declaredExtension is ".pdf" or ".jpg" or ".jpeg" or ".png" or ".doc" or ".docx" or ".xls" or ".xlsx")
            {
                extension = declaredExtension;
            }
        }

        if (extension is null)
        {
            throw new InvalidDataException("Формат документа не поддерживается.");
        }

        string folder = Directory.CreateTempSubdirectory("storage-history-").FullName;
        string path = Path.Combine(folder, $"Документ-{documentId}{extension}");
        await using FileStream file = File.Create(path);
        await response.Content.CopyToAsync(file, cancellationToken);
        return path;
    }

    public async Task EditContainerPriceAsync(EditContainerPriceDto price, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await PostRequestAsync("api/Container/EditContainerPrice", price, cancellationToken);
    }

    private async Task<T> PostAsync<T>(
        string endpoint,
        object request,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await PostRequestAsync(endpoint, request, cancellationToken);
        return await ReadJsonAsync<T>(response, cancellationToken);
    }

    private Task<HttpResponseMessage> PostRequestAsync(string endpoint, object data, CancellationToken cancellationToken) =>
        SendAsync(() => new(HttpMethod.Post, endpoint) { Content = JsonContent.Create(data) }, cancellationToken);

    private async Task<HttpResponseMessage> SendAsync(
        Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
    {
        string? token = _authState.AccessToken;
        if (!_authState.IsAuthenticated || string.IsNullOrWhiteSpace(token))
        {
            throw new UnauthorizedAccessException("Нет активной сессии. Перезапустите приложение и войдите снова.");
        }

        HttpResponseMessage response = await SendAttemptAsync(createRequest, token, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            response.Dispose();
            string refreshedToken = await RefreshAccessTokenAsync(token, cancellationToken);
            response = await SendAttemptAsync(createRequest, refreshedToken, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                throw new UnauthorizedAccessException(
                    "API отклонил обновлённый токен. Попробуйте войти снова; если ошибка повторится, проверьте доступ к операции.");
            }
        }

        try
        {
            await EnsureSuccessAsync(response, cancellationToken);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(
            string.IsNullOrWhiteSpace(body) ? $"API вернул ошибку {(int)response.StatusCode}." : body,
            null,
            response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAttemptAsync(
        Func<HttpRequestMessage> createRequest, string accessToken, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using HttpRequestMessage request = createRequest();
        // Resolve the configured address on request so invalid settings don't prevent opening the login window.
        request.RequestUri = new Uri(new Uri(_settings.BaseAddress, UriKind.Absolute), request.RequestUri!);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await _client.SendAsync(request, cancellationToken);
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) =>
        await response.Content.ReadFromJsonAsync<T>(
                   cancellationToken: cancellationToken)
               ?? throw new InvalidDataException("API вернул пустой ответ.");

    public async Task SignInAsync(bool forceAccountSelection = false)
    {
        OidcClient oidcClient = CreateOidcClient();

        LoginResult loginResult = forceAccountSelection
            ? await oidcClient.LoginAsync(new LoginRequest
            {
                FrontChannelExtraParameters =
                {
                    { "prompt", "login" }
                }
            })
            : await oidcClient.LoginAsync();

        if (loginResult.IsError || string.IsNullOrWhiteSpace(loginResult.AccessToken))
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(loginResult.Error)
                    ? "Сервер авторизации не вернул токен доступа."
                    : loginResult.Error);
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using HttpResponseMessage response = await SendAttemptAsync(
            () => new(HttpMethod.Get, "api/Auth/me"), loginResult.AccessToken, timeout.Token);
        await EnsureSuccessAsync(response, timeout.Token);
        CurrentUserDto currentUser = await ReadJsonAsync<CurrentUserDto>(response, timeout.Token);

        _authState.SignIn(
            loginResult.AccessToken,
            loginResult.RefreshToken,
            loginResult.AccessTokenExpiration.UtcDateTime,
            currentUser.Username,
            currentUser.Permission,
            currentUser.UserId);
    }

    private async Task<string> RefreshAccessTokenAsync(string rejectedAccessToken, CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            string? currentAccessToken = _authState.AccessToken;
            if (string.IsNullOrWhiteSpace(currentAccessToken))
            {
                throw SessionExpired();
            }

            if (!string.Equals(currentAccessToken, rejectedAccessToken, StringComparison.Ordinal))
            {
                // Another request already refreshed the rejected token.
                return currentAccessToken;
            }

            string? refreshToken = _authState.RefreshToken;
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                _authState.SignOut();
                throw SessionExpired();
            }

            // Do not abort this exchange when a search is superseded: Keycloak may rotate the refresh token.
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            RefreshTokenResult result;
            try
            {
                result = await CreateOidcClient().RefreshTokenAsync(refreshToken, cancellationToken: timeout.Token);
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
            {
                throw new InvalidOperationException("Не удалось обновить сессию. Проверьте подключение и повторите запрос.", exception);
            }

            if (!string.Equals(_authState.AccessToken, currentAccessToken, StringComparison.Ordinal))
            {
                // A sign-out or a new sign-in must not be overwritten by this exchange.
                throw SessionExpired();
            }

            if (result.IsError || string.IsNullOrWhiteSpace(result.AccessToken))
            {
                if (string.Equals(result.Error, "invalid_grant", StringComparison.Ordinal))
                {
                    _authState.SignOut();
                    throw SessionExpired();
                }

                throw new InvalidOperationException(
                    "Не удалось обновить сессию. Повторите запрос или перезапустите приложение и войдите снова.");
            }

            _authState.UpdateTokens(
                result.AccessToken,
                string.IsNullOrWhiteSpace(result.RefreshToken) ? refreshToken : result.RefreshToken,
                result.AccessTokenExpiration.UtcDateTime);
            return result.AccessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static UnauthorizedAccessException SessionExpired() =>
        new("Сессия истекла. Перезапустите приложение и войдите снова.");

    private OidcClient CreateOidcClient() =>
        new(new OidcClientOptions
        {
            Authority = _settings.OidcAuthority,
            ClientId = _settings.OidcClientId,
            RedirectUri = _settings.OidcRedirectUri,
            Scope = _settings.OidcScope,
            Browser = new SystemBrowser(_settings.OidcRedirectUri)
        });

    public void Dispose() => _client.Dispose();
}
