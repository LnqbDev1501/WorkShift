using System.Net.Http.Json;
using System.Text.Json;
using UI_Admin.Models.Admin.RoleTransfer;

namespace UI_Admin.Services.Admin;

public sealed class RoleTransferApiService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiBaseUrl;

    public RoleTransferApiService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _apiBaseUrl = configuration.GetWorkShiftApiBaseUrl();
    }

    public async Task<RoleTransferIndexViewModel> GetIndexAsync(
        string? search,
        int? roleId,
        int pageNumber,
        CancellationToken cancellationToken = default)
    {
        var queryParams = new List<string> { $"pageNumber={Math.Max(1, pageNumber)}", "pageSize=20" };
        if (!string.IsNullOrWhiteSpace(search))
            queryParams.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (roleId.HasValue && roleId.Value > 0)
            queryParams.Add($"roleId={roleId.Value}");

        var candidatesTask = _httpClient.GetFromJsonAsync<CandidatePagedApiResponse>(
            $"{_apiBaseUrl}/api/admin/role-transfers/candidates?{string.Join("&", queryParams)}",
            cancellationToken);

        var metadataTask = _httpClient.GetFromJsonAsync<MetadataApiResponse>(
            $"{_apiBaseUrl}/api/admin/role-transfers/metadata",
            cancellationToken);

        await Task.WhenAll(candidatesTask, metadataTask);

        var candidates = await candidatesTask ?? new CandidatePagedApiResponse();
        var metadata = await metadataTask ?? new MetadataApiResponse();

        return new RoleTransferIndexViewModel
        {
            Search = search,
            RoleId = roleId,
            PageNumber = candidates.PageNumber,
            PageSize = candidates.PageSize,
            TotalItems = candidates.TotalItems,
            TotalPages = candidates.TotalPages,
            Items = candidates.Items,
            Roles = metadata.Roles,
            Branches = metadata.Branches,
            EmployeeTypes = metadata.EmployeeTypes
        };
    }

    public async Task<string> TransferRoleAsync(
        ExecuteRoleTransferFormModel model,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"{_apiBaseUrl}/api/admin/role-transfers/{model.UserId}",
            new
            {
                targetRoleId = model.TargetRoleId,
                targetBranchId = model.TargetBranchId,
                employeeTypeId = model.EmployeeTypeId
            },
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var errorMessage = TryExtractMessage(body) ?? $"Role transfer failed ({(int)response.StatusCode}).";
            throw new HttpRequestException(errorMessage, null, response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<TransferResultApiResponse>(cancellationToken);
        if (result is null)
            return "Role transferred successfully.";

        return $"Transferred {result.FullName} from {result.PreviousRoleName} to {result.NewRoleName} (Status: {result.NewStatus}).";
    }

    public async Task<string> TransferStaffBranchAsync(
        ExecuteBranchTransferFormModel model,
        CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"{_apiBaseUrl}/api/admin/role-transfers/{model.UserId}/transfer-branch",
            new
            {
                targetBranchId = model.TargetBranchId,
                employeeTypeId = model.EmployeeTypeId
            },
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var errorMessage = TryExtractMessage(body) ?? $"Staff branch transfer failed ({(int)response.StatusCode}).";
            throw new HttpRequestException(errorMessage, null, response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<TransferResultApiResponse>(cancellationToken);
        if (result is null)
            return "Staff transferred to new branch successfully.";

        return $"Transferred Staff {result.FullName} to new branch (Status: {result.NewStatus}).";
    }

    private static string? TryExtractMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var msgEl))
                return msgEl.GetString();
        }
        catch (JsonException)
        {
        }
        return body;
    }

    private sealed class CandidatePagedApiResponse
    {
        public List<RoleTransferCandidateItemViewModel> Items { get; set; } = new();
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public int TotalItems { get; set; }
        public int TotalPages { get; set; }
    }

    private sealed class MetadataApiResponse
    {
        public List<RoleTransferRoleOptionViewModel> Roles { get; set; } = new();
        public List<RoleTransferOptionViewModel> Branches { get; set; } = new();
        public List<RoleTransferOptionViewModel> EmployeeTypes { get; set; } = new();
    }

    private sealed class TransferResultApiResponse
    {
        public string FullName { get; set; } = string.Empty;
        public string PreviousRoleName { get; set; } = string.Empty;
        public string NewRoleName { get; set; } = string.Empty;
        public string NewStatus { get; set; } = string.Empty;
    }
}
