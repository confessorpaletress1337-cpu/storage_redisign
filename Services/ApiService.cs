using Duende.IdentityModel.OidcClient;
using Duende.IdentityModel.OidcClient.Results;
using StorageClient.Redesign.DTOs;
using System.Globalization;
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
        int? documentTypeId,
        string nameFilter,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ContainerHistoryDto>> GetHistoryAsync(
        int containerId, CancellationToken cancellationToken = default);
    Task<ElementPropertiesDto> GetElementPropertiesAsync(
        int elementId, CancellationToken cancellationToken = default);
    Task<string> DownloadDocumentAsync(int documentId, CancellationToken cancellationToken = default);
    Task EditContainerPriceAsync(EditContainerPriceDto price, CancellationToken cancellationToken = default);
    Task ApplyContainerOperationAsync(ContainerDocumentOperation operation, int containerId, int? count,
        ContainerOperationDocument document, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CellOption>> GetCellsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PackageTypeDto>> GetPackageTypesAsync(CancellationToken cancellationToken = default);
    Task EditContainerAsync(int containerId, UpdateContainerEditableFieldsRequest request,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ElementOption>> GetElementsAsync(string name, string? subtype,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ElementSubtypeOption>> GetElementSubtypesAsync(CancellationToken cancellationToken = default);
    Task<int?> AddContainerAsync(AddContainerRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SubtypePropertyOption>> GetSubtypePropertiesAsync(int subtypeId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PropertyFiniteValue>> GetPropertyFiniteValuesAsync(int subtypeId, int propertyId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> GetUnitPrefixesAsync(CancellationToken cancellationToken = default);
    Task AddElementAsync(AddElementRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ElementTypeOption>> GetElementTypesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CellAddressOption>> GetCellAddressesAsync(CancellationToken cancellationToken = default);
    Task CreateElementTypeAsync(string name);
    Task CreateElementSubtypeAsync(string name, string parentType);
    Task CreateSubtypePropertyAsync(CreateSubtypePropertyRequest request);
    Task CreateCellAddressAsync(string name);
    Task CreateCellAsync(string name, string address);
    Task<IReadOnlyList<CellDto>> GetAdminCellsAsync(CancellationToken cancellationToken = default);
    Task UpdateCellAsync(int id, int? newAddressId, UpdateCellRequest request);
    Task UpdateCellAddressAsync(int id, string name);
    Task DeleteCellAsync(int id);
    Task DeleteCellAddressAsync(int id);
    Task<IReadOnlyList<AdminCatalogItem>> GetAdminCatalogAsync(AdminCatalogKind kind, string search = "",
        int? subtypeId = null, CancellationToken cancellationToken = default);
    Task UpdateAdminCatalogItemAsync(AdminCatalogKind kind, AdminCatalogItem item);
    Task DeleteAdminCatalogItemAsync(AdminCatalogKind kind, int id);
    Task<AdminElementProperties> GetAdminElementPropertiesAsync(int elementId, CancellationToken cancellationToken = default);
    Task UpdateAdminElementPropertiesAsync(int elementId, IReadOnlyList<AdminPropertyValue> properties);
    Task<IReadOnlyList<AdminUserOption>> GetAdminUsersAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AdminUserLookup>> GetAdminOrganizationsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AdminUserLookup>> GetAdminPositionsAsync(CancellationToken cancellationToken = default);
    Task SaveAdminUserAsync(AdminUserRequest request);
    Task DeactivateAdminUserAsync(int id);
    Task<IReadOnlyList<SubtypePropertyLink>> GetSubtypePropertyLinksAsync(string subtype, string name, bool linkedOnly,
        CancellationToken cancellationToken = default);
    Task SetSubtypePropertyLinkAsync(string subtype, string property, bool linked);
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
        int? documentTypeId,
        string nameFilter,
        CancellationToken cancellationToken = default)
    {
        List<string> filters = [];
        if (documentTypeId is int typeId)
        {
            filters.Add($"TypeId=={typeId.ToString(CultureInfo.InvariantCulture)}");
        }
        if (!string.IsNullOrWhiteSpace(nameFilter))
        {
            filters.Add($"Name@=*{nameFilter.Trim().Replace(",", @"\,").Replace("|", @"\|")}");
        }

        return await PostAsync<List<DocumentDto>>(
            "api/Document/GetFilteredAndSortedDocuments",
            new SortRequestDto
            {
                Sorts = "Name",
                Filters = string.Join(",", filters)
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

    public async Task<string> DownloadDocumentAsync(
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

        string folder = Directory.CreateTempSubdirectory("storage-document-").FullName;
        string path = Path.Combine(folder, $"Документ-{documentId}{extension}");
        await using FileStream file = File.Create(path);
        await response.Content.CopyToAsync(file, cancellationToken);
        return path;
    }

    public async Task EditContainerPriceAsync(EditContainerPriceDto price, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await PostRequestAsync("api/Container/EditContainerPrice", price, cancellationToken);
    }

    public async Task ApplyContainerOperationAsync(
        ContainerDocumentOperation operation, int containerId, int? count, ContainerOperationDocument document,
        CancellationToken cancellationToken = default)
    {
        string endpoint = operation switch
        {
            ContainerDocumentOperation.Reserve => "ReserveContainer",
            ContainerDocumentOperation.Issue => "IssueContainer",
            ContainerDocumentOperation.CancelReservation => "ReserveContainer_Cancel",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        if (_authState.UserId is not int userId || userId <= 0)
        {
            throw new InvalidOperationException("Не удалось определить пользователя для операции.");
        }

        using HttpResponseMessage response = await SendAsync(() => new(HttpMethod.Post, $"api/Container/{endpoint}")
        {
            // SendAsync recreates the request on 401, including a fresh stream for an attached file.
            Content = CreateContainerOperationContent(operation, containerId, count, userId, document)
        }, cancellationToken);
    }

    private static MultipartFormDataContent CreateContainerOperationContent(
        ContainerDocumentOperation operation, int containerId, int? count, int userId, ContainerOperationDocument document)
    {
        MultipartFormDataContent form = new();
        try
        {
            AddNumber(form, "ContainerId", containerId);
            AddNumber(form, "UserId", userId);
            if (operation != ContainerDocumentOperation.CancelReservation)
            {
                if (count is not int quantity || quantity <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(count), "Укажите количество больше нуля.");
                }
                AddNumber(form, "Count", quantity);
            }
            AddDocumentFields(form, document);
            return form;
        }
        catch
        {
            form.Dispose();
            throw;
        }
    }

    private static void AddText(MultipartFormDataContent form, string key, string? value) =>
        form.Add(new StringContent(value ?? string.Empty), key);

    private static void AddNumber(MultipartFormDataContent form, string key, int value) =>
        AddText(form, key, value.ToString(CultureInfo.InvariantCulture));

    private static void AddDocumentFields(MultipartFormDataContent form, ContainerOperationDocument document)
    {
        if (document.ExistingDocument is { Id: > 0 } existing)
        {
            AddNumber(form, "Document.Id", existing.Id);
            AddText(form, "Document.Name", existing.Name);
            AddText(form, "Document.Description", existing.Description);
            AddText(form, "Document.Filename", existing.Filename);
            return;
        }

        if (document.FilePath is not { Length: > 0 } path || document.TypeId is not int typeId || typeId <= 0)
        {
            throw new InvalidOperationException("Выберите документ или прикрепите файл с указанием типа.");
        }

        string filename = Path.GetFileName(path);
        AddNumber(form, "Document.TypeId", typeId);
        AddText(form, "Document.Name", Path.GetFileNameWithoutExtension(filename));
        AddText(form, "Document.Description", document.Description);
        AddText(form, "Document.Filename", filename);
        var file = new StreamContent(File.OpenRead(path));
        try
        {
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "Document.File", filename);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public async Task<IReadOnlyList<CellOption>> GetCellsAsync(CancellationToken cancellationToken = default)
    {
        var addresses = await PostAsync<List<CellAddressWithCellsDto>>(
            "api/CellAddress/GetFilteredCellAddressesWithDetails", new SortRequestDto { Sorts = "Name" },
            cancellationToken);
        return addresses.OrderBy(address => address.Name)
            .SelectMany(address => address.Cells.OrderBy(cell => cell.Name)
                .Select(cell => new CellOption(cell.Id, cell.Name, address.Name, cell.CurrentProgress, cell.ProgressMax)))
            .ToArray();
    }

    public async Task<IReadOnlyList<PackageTypeDto>> GetPackageTypesAsync(CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await SendAsync(() => new(HttpMethod.Get, "api/PackageType"), cancellationToken);
        return await ReadJsonAsync<List<PackageTypeDto>>(response, cancellationToken);
    }

    public async Task EditContainerAsync(
        int containerId, UpdateContainerEditableFieldsRequest request, CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await SendAsync(
            () => new(HttpMethod.Patch, $"api/Container/{containerId}/editable-fields")
            {
                Content = JsonContent.Create(request)
            }, cancellationToken);
    }

    public async Task<IReadOnlyList<ElementOption>> GetElementsAsync(
        string name, string? subtype, CancellationToken cancellationToken = default)
    {
        List<string> filters = [];
        if (!string.IsNullOrWhiteSpace(subtype)) filters.Add("ElementSubtypeName==" + EscapeFilter(subtype));
        if (!string.IsNullOrWhiteSpace(name)) filters.Add("Name@=*" + EscapeFilter(name.Trim()));
        return await PostAsync<List<ElementOption>>("api/Element/GetAllFilteredElements",
            new SortRequestDto { Sorts = "Name", Filters = string.Join(",", filters) }, cancellationToken);

        static string EscapeFilter(string value) => value.Replace(",", @"\,").Replace("|", @"\|");
    }

    public async Task<IReadOnlyList<ElementSubtypeOption>> GetElementSubtypesAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<ElementSubtypeOption>>("api/ElementSubtype/GetFilteredElementSubtypes",
            new SortRequestDto { Sorts = "Name" }, cancellationToken);

    public async Task<IReadOnlyList<SubtypePropertyOption>> GetSubtypePropertiesAsync(int subtypeId, CancellationToken cancellationToken = default) =>
        await GetJsonAsync<List<SubtypePropertyOption>>($"api/ElementSubtype/FindPropertiesById?id={subtypeId}", cancellationToken);

    public async Task<IReadOnlyList<PropertyFiniteValue>> GetPropertyFiniteValuesAsync(int subtypeId, int propertyId, CancellationToken cancellationToken = default) =>
        await GetJsonAsync<List<PropertyFiniteValue>>(
            $"api/ElementPropertyFiniteValue/GetFiniteValueBySubtypeIdAndPropertyId?subtypeId={subtypeId}&propertyId={propertyId}", cancellationToken);

    public async Task<IReadOnlyList<string>> GetUnitPrefixesAsync(CancellationToken cancellationToken = default) =>
        await GetJsonAsync<List<string>>("api/UnitPrefix/GetAllPrefixNames", cancellationToken);

    public Task AddElementAsync(AddElementRequest request, CancellationToken cancellationToken = default) =>
        SendJsonCommandAsync("api/Element/AddElement", request, cancellationToken);

    public async Task<IReadOnlyList<ElementTypeOption>> GetElementTypesAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<ElementTypeOption>>("api/ElementType/GetFilteredAndSortedElementTypes",
            new SortRequestDto { Sorts = "Name" }, cancellationToken);

    public async Task<IReadOnlyList<CellAddressOption>> GetCellAddressesAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<CellAddressOption>>("api/CellAddress/GetFilteredCellAddresses",
            new SortRequestDto { Sorts = "Name" }, cancellationToken);

    public Task CreateElementTypeAsync(string name) =>
        SendJsonCommandAsync("api/ElementType/CreateElementType", new { Name = name });

    public Task CreateElementSubtypeAsync(string name, string parentType) =>
        SendJsonCommandAsync($"api/ElementSubtype/CreateElementSubtype?name={Uri.EscapeDataString(name)}&elementtypename={Uri.EscapeDataString(parentType)}", new { });

    public Task CreateSubtypePropertyAsync(CreateSubtypePropertyRequest request) =>
        SendJsonCommandAsync("api/ElementSubtypeProperty/CreateElementSubtypeProperty", request);

    public Task CreateCellAddressAsync(string name) =>
        SendJsonCommandAsync("api/CellAddress/CreateCellAddress", new { Name = name });

    public Task CreateCellAsync(string name, string address) =>
        SendJsonCommandAsync($"api/Cell/CreateCell?name={Uri.EscapeDataString(name)}&cell_address_name={Uri.EscapeDataString(address)}", new { });

    public async Task<IReadOnlyList<CellDto>> GetAdminCellsAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<CellDto>>("api/Cell/GetFilteredCells",
            new SortRequestDto { Sorts = "Name" }, cancellationToken);

    public Task UpdateCellAsync(int id, int? newAddressId, UpdateCellRequest request)
    {
        string endpoint = $"api/Cell/UpdateCell?cellid={id}";
        if (newAddressId is int addressId) endpoint += $"&celladdressid={addressId}";
        return SendJsonCommandAsync(endpoint, request, method: HttpMethod.Put);
    }

    public Task UpdateCellAddressAsync(int id, string name) =>
        SendJsonCommandAsync($"api/CellAddress/UpdateCellAddress?id={id}", new { Id = id, Name = name }, method: HttpMethod.Put);

    public Task DeleteCellAsync(int id) => DeleteAsync($"api/Cell/DeleteCell?id={id}");

    public Task DeleteCellAddressAsync(int id) => DeleteAsync($"api/CellAddress/DeleteCellAddress?id={id}");

    public async Task<IReadOnlyList<AdminCatalogItem>> GetAdminCatalogAsync(AdminCatalogKind kind, string search = "",
        int? subtypeId = null, CancellationToken cancellationToken = default)
    {
        string endpoint = kind switch
        {
            AdminCatalogKind.Element => "api/Element/GetAllFilteredElements",
            AdminCatalogKind.Type => "api/ElementType/GetFilteredAndSortedElementTypes",
            AdminCatalogKind.Subtype => "api/ElementSubtype/GetFilteredElementSubtypes",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        List<string> filters = [];
        if (subtypeId is int id && kind == AdminCatalogKind.Element) filters.Add($"ElementSubtypeId=={id}");
        if (!string.IsNullOrWhiteSpace(search)) filters.Add("Name@=*" + search.Trim().Replace(",", @"\,").Replace("|", @"\|"));
        return await PostAsync<List<AdminCatalogItem>>(endpoint,
            new SortRequestDto { Sorts = "Name", Filters = string.Join(",", filters) }, cancellationToken);
    }

    public Task UpdateAdminCatalogItemAsync(AdminCatalogKind kind, AdminCatalogItem item)
    {
        string area = AdminCatalogArea(kind);
        object request = kind switch
        {
            AdminCatalogKind.Element => new { item.Id, item.Name, item.ElementSubtypeId, item.Description },
            AdminCatalogKind.Subtype => new { item.Id, item.Name, item.ElementTypeId },
            _ => new { item.Id, item.Name }
        };
        return SendJsonCommandAsync($"api/{area}/Update{area}?id={item.Id}", request, method: HttpMethod.Put);
    }

    public Task DeleteAdminCatalogItemAsync(AdminCatalogKind kind, int id)
    {
        string area = AdminCatalogArea(kind);
        return DeleteAsync($"api/{area}/Delete{area}?id={id}");
    }

    private static string AdminCatalogArea(AdminCatalogKind kind) => kind switch
    {
        AdminCatalogKind.Element => "Element",
        AdminCatalogKind.Type => "ElementType",
        AdminCatalogKind.Subtype => "ElementSubtype",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public Task<AdminElementProperties> GetAdminElementPropertiesAsync(int elementId, CancellationToken cancellationToken = default) =>
        GetJsonAsync<AdminElementProperties>($"api/ElementSubtypePropertyHasElement/{elementId}/properties", cancellationToken);

    public Task UpdateAdminElementPropertiesAsync(int elementId, IReadOnlyList<AdminPropertyValue> properties) =>
        SendJsonCommandAsync($"api/ElementSubtypePropertyHasElement/UpdateAllElementProperties?elementId={elementId}",
            properties, method: HttpMethod.Put);

    public async Task<IReadOnlyList<AdminUserOption>> GetAdminUsersAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<AdminUserOption>>("api/User/GetFilteredAndSortedUsers",
            new AdminUserListRequest(Filters: "IsActive == 1"), cancellationToken);

    public async Task<IReadOnlyList<AdminUserLookup>> GetAdminOrganizationsAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<AdminUserLookup>>("api/Organisation/GetFilteredOrganisations",
            new AdminUserListRequest(), cancellationToken);

    public async Task<IReadOnlyList<AdminUserLookup>> GetAdminPositionsAsync(CancellationToken cancellationToken = default) =>
        await PostAsync<List<AdminUserLookup>>("api/UserPosition/GetFilteredUserPositions",
            new AdminUserListRequest(), cancellationToken);

    // Keep the donor's nullable fields for these three requests without changing the general registry filters.
    private sealed record AdminUserListRequest(
        string? Filters = null, string? Sorts = null, int? Page = null, int? PageSize = null);

    public async Task SaveAdminUserAsync(AdminUserRequest request)
    {
        try
        {
            if (request.Id is int id)
                await SendJsonCommandAsync($"api/User/UpdateUser?userid={id}", request, method: HttpMethod.Put);
            else
                await SendJsonCommandAsync("api/User/CreateUser", request);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is { } status)
        {
            // A validation response can echo fields from the user request. Do not display it.
            throw new HttpRequestException($"API не принял данные пользователя (код {(int)status}).", null, status);
        }
    }

    public Task DeactivateAdminUserAsync(int id) => DeleteAsync($"api/User/DeActivateUser?id={id}");

    private async Task DeleteAsync(string endpoint)
    {
        using HttpResponseMessage response = await SendAsync(() => new(HttpMethod.Delete, endpoint), CancellationToken.None);
    }

    public async Task<IReadOnlyList<SubtypePropertyLink>> GetSubtypePropertyLinksAsync(string subtype, string name, bool linkedOnly,
        CancellationToken cancellationToken = default)
    {
        List<string> filters = [];
        if (!string.IsNullOrWhiteSpace(name)) filters.Add("Name@=*" + name.Trim().Replace(",", @"\,").Replace("|", @"\|"));
        if (linkedOnly) filters.Add("IsAssociated==true");
        return await PostAsync<List<SubtypePropertyLink>>("api/ElementSubtypeProperty/GetAllPropsWithActiveElementSubtypeProps",
            new { SubtypeName = subtype, Sorts = "Name", Filters = string.Join(",", filters) }, cancellationToken);
    }

    public async Task SetSubtypePropertyLinkAsync(string subtype, string property, bool linked)
    {
        string action = linked ? "AddPropertyToSubtype" : "DeletePropertyFromSubtype";
        string url = $"api/ElementSubtypeProperty/{action}?subtypeName={Uri.EscapeDataString(subtype)}&propertyName={Uri.EscapeDataString(property)}";
        using HttpResponseMessage response = await SendAsync(() => new(linked ? HttpMethod.Post : HttpMethod.Delete, url),
            CancellationToken.None);
    }

    private async Task<T> GetJsonAsync<T>(string endpoint, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync(() => new(HttpMethod.Get, endpoint), cancellationToken);
        return await ReadJsonAsync<T>(response, cancellationToken);
    }

    private async Task SendJsonCommandAsync(string endpoint, object request, CancellationToken cancellationToken = default,
        HttpMethod? method = null)
    {
        using HttpResponseMessage response = await SendAsync(
            () => new(method ?? HttpMethod.Post, endpoint) { Content = JsonContent.Create(request) }, cancellationToken);
    }

    public async Task<int?> AddContainerAsync(AddContainerRequest request, CancellationToken cancellationToken = default)
    {
        if (_authState.UserId is not int userId || userId <= 0)
        {
            throw new InvalidOperationException("Не удалось определить пользователя для операции.");
        }

        using HttpResponseMessage response = await SendAsync(() => new(HttpMethod.Post, "api/Container/Add")
        {
            Content = CreateAddContainerContent(request, userId)
        }, cancellationToken);

        // The donor server returns only Success and Message, so there may be no ID to select after saving.
        var result = await response.Content.ReadFromJsonAsync<AddContainerResult>(cancellationToken: cancellationToken);
        if (result is not { Success: true })
        {
            throw new InvalidOperationException(result?.Message ?? "API не подтвердил добавление контейнера.");
        }
        return result.ContainerId is > 0 ? result.ContainerId : null;
    }

    private sealed record AddContainerResult(bool Success, string? Message, int? ContainerId);

    private static MultipartFormDataContent CreateAddContainerContent(AddContainerRequest request, int userId)
    {
        MultipartFormDataContent form = new();
        try
        {
            AddNumber(form, "ElementId", request.ElementId);
            AddNumber(form, "CellId", request.CellId);
            AddNumber(form, "Count", request.Count);
            AddNumber(form, "UserId", userId);
            AddNumber(form, "PackageTypeId", request.PackageTypeId);
            AddNumber(form, "IsDefected", request.IsDefected ? 1 : 0);
            AddText(form, "Description", request.Description);
            if (request.PackageStep is decimal step) AddText(form, "PackageStep", step.ToString(CultureInfo.InvariantCulture));
            if (request.Price is decimal price) AddText(form, "Price", price.ToString(CultureInfo.InvariantCulture));
            if (request.Article is int article) AddNumber(form, "Article", article);
            if (request.DateExpired is DateTime expires) AddText(form, "DateExpired", expires.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (request.Document is { } document) AddDocumentFields(form, document);
            return form;
        }
        catch
        {
            form.Dispose();
            throw;
        }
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
