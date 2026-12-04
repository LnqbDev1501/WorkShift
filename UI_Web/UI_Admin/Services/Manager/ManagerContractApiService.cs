using UI_Admin.Services;
using System.Net.Http.Json;
using UI_Admin.Models.Manager;

namespace UI_Admin.Services;

public class ManagerContractListResponse
{
    public List<ManagerContractListItemViewModel> Items { get; set; } = [];
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalItems { get; set; }
    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling(TotalItems / (double)PageSize) : 0;
}

public class ManagerContractApiService(HttpClient client, IConfiguration configuration)
{
    private readonly string baseUrl = configuration.GetWorkShiftApiBaseUrl();

    public Task<IReadOnlyList<ContractStaffOption>> GetStaffOptionsAsync(CancellationToken ct) =>
        GetStaffOptionsAsync(null, ct);

    public async Task<IReadOnlyList<ContractStaffOption>> GetStaffOptionsAsync(string? mode, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(mode)
            ? $"{baseUrl}/api/manager/contracts/staff-options"
            : $"{baseUrl}/api/manager/contracts/staff-options?mode={Uri.EscapeDataString(mode.Trim())}";
        using var response = await client.GetAsync(url, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<ContractStaffOption>>(cancellationToken: ct) ?? [];
    }

    public async Task<decimal> GetBranchMinimumWageAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await client.GetAsync($"{baseUrl}/api/manager/contracts/branch-minimum-wage", ct);
            if (!response.IsSuccessStatusCode) return 0m;
            return await response.Content.ReadFromJsonAsync<decimal>(cancellationToken: ct);
        }
        catch
        {
            return 0m;
        }
    }

    public async Task<UI_Admin.Models.WorkingTimeRuleListItemViewModel?> GetApplicableWorkingTimeRuleAsync(
        DateOnly? startDate = null, CancellationToken ct = default)
    {
        try
        {
            var url = startDate.HasValue
                ? $"{baseUrl}/api/manager/contracts/applicable-working-time-rule?startDate={startDate.Value:yyyy-MM-dd}"
                : $"{baseUrl}/api/manager/contracts/applicable-working-time-rule";
            using var response = await client.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<UI_Admin.Models.WorkingTimeRuleListItemViewModel>(cancellationToken: ct);
        }
        catch
        {
            return null;
        }
    }

    public async Task<ContractCreatedResponse> CreateAsync(CreateContractViewModel model, CancellationToken ct)
    {
        // Explicit allowlist: never serialize the view model or dropdown data as the API request.
        object payload;
        if (string.Equals(model.ContractType, "RENEWAL", StringComparison.OrdinalIgnoreCase) ||
            (model.ReplacesContractId.HasValue && model.ReplacesContractId.Value > 0))
        {
            payload = new
            {
                staffUserId = model.StaffUserId,
                startDate = model.StartDate,
                endDate = model.EndDate,
                employeePosition = model.EmployeePosition.Trim(),
                contractTerms = string.IsNullOrWhiteSpace(model.ContractTerms) ? null : model.ContractTerms.Trim(),
                contractType = "RENEWAL",
                replacesContractId = model.ReplacesContractId,
                hourlyRate = model.HourlyRate,
                maxDailyWorkingHours = model.MaxDailyWorkingHours,
                maxWeeklyWorkingHours = model.MaxWeeklyWorkingHours
            };
        }
        else
        {
            payload = new
            {
                staffUserId = model.StaffUserId,
                startDate = model.StartDate,
                endDate = model.EndDate,
                employeePosition = model.EmployeePosition.Trim(),
                contractTerms = string.IsNullOrWhiteSpace(model.ContractTerms) ? null : model.ContractTerms.Trim(),
                hourlyRate = model.HourlyRate,
                maxDailyWorkingHours = model.MaxDailyWorkingHours,
                maxWeeklyWorkingHours = model.MaxWeeklyWorkingHours
            };
        }

        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contracts", payload, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ContractCreatedResponse>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read contract creation result. Please check before trying again.");
    }

    public async Task<ManagerContractListResponse> GetPagedAsync(
        string? search,
        string? status,
        Guid? staffUserId,
        int pageNumber,
        int pageSize,
        CancellationToken ct)
    {
        var queryParams = new List<string>
        {
            $"pageNumber={pageNumber}",
            $"pageSize={pageSize}"
        };

        if (!string.IsNullOrWhiteSpace(search))
            queryParams.Add($"search={Uri.EscapeDataString(search.Trim())}");

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            queryParams.Add($"status={Uri.EscapeDataString(status.Trim())}");

        if (staffUserId.HasValue && staffUserId.Value != Guid.Empty)
            queryParams.Add($"staffUserId={staffUserId.Value}");

        var url = $"{baseUrl}/api/manager/contracts?{string.Join("&", queryParams)}";
        using var response = await client.GetAsync(url, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractListResponse>(cancellationToken: ct)
            ?? new ManagerContractListResponse();
    }

    public async Task<ManagerContractDetailViewModel> GetByIdAsync(int id, CancellationToken ct)
    {
        using var response = await client.GetAsync($"{baseUrl}/api/manager/contracts/{id}", ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read contract details. Please try again.");
    }

    public async Task<ManagerContractDetailViewModel> UpdateAsync(int id, EditContractViewModel model, CancellationToken ct)
    {
        // Explicit allowlist: never serialize read-only metadata fields to the update endpoint.
        using var response = await client.PutAsJsonAsync($"{baseUrl}/api/manager/contracts/{id}", new
        {
            startDate = model.StartDate,
            endDate = model.EndDate,
            employeePosition = model.EmployeePosition.Trim(),
            contractTerms = string.IsNullOrWhiteSpace(model.ContractTerms) ? null : model.ContractTerms.Trim(),
            maxDailyWorkingHours = model.MaxDailyWorkingHours,
            maxWeeklyWorkingHours = model.MaxWeeklyWorkingHours
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read contract update result. Please try again.");
    }

    public async Task<ManagerContractDetailViewModel> CancelAsync(int id, string reason, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contracts/{id}/cancel", new
        {
            reason = reason.Trim()
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read contract cancellation result. Please try again.");
    }

    public async Task<ManagerContractDetailViewModel> TerminateAsync(
        int id,
        string reason,
        DateOnly? effectiveDate,
        bool legalComplianceConfirmed = true,
        CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contracts/{id}/terminate", new
        {
            reason = reason.Trim(),
            terminationEffectiveDate = effectiveDate,
            legalComplianceConfirmed = legalComplianceConfirmed
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read contract termination result. Please try again.");
    }

    public async Task<SendTerminationWarningResponseModel> SendTerminationWarningAsync(
        int contractId, string title, string content, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contracts/{contractId}/termination-warnings", new
        {
            title = title.Trim(),
            content = content.Trim()
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<SendTerminationWarningResponseModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read send warning response.");
    }

    public async Task<List<ContractTerminationWarningViewModel>> GetTerminationWarningsAsync(
        int contractId, CancellationToken ct = default)
    {
        using var response = await client.GetAsync($"{baseUrl}/api/manager/contracts/{contractId}/termination-warnings", ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<ContractTerminationWarningViewModel>>(cancellationToken: ct) ?? [];
    }

    public async Task<(byte[] Bytes, string ContentType)> GetPdfPreviewAsync(int id, CancellationToken ct)
    {
        using var response = await client.GetAsync($"{baseUrl}/api/manager/contracts/{id}/pdf/preview", ct);
        await EnsureSuccessAsync(response, ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return (bytes, "application/pdf");
    }

    public async Task<ManagerContractDetailViewModel> SendContractAsync(int id, CancellationToken ct)
    {
        using var response = await client.PostAsync($"{baseUrl}/api/manager/contracts/{id}/send", null, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read sent contract response.");
    }

    public async Task<ManagerContractDetailViewModel> ApproveContractAsync(int id, CancellationToken ct)
    {
        using var response = await client.PostAsync($"{baseUrl}/api/manager/contracts/{id}/approve", null, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read approved contract response.");
    }

    public async Task<ManagerContractDetailViewModel> ReturnToDraftAsync(int id, string? reason, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contracts/{id}/return-to-draft", new { Reason = reason }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractDetailViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read contract response.");
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> GetPdfFileAsync(int id, bool isDownload, CancellationToken ct)
    {
        var endpoint = isDownload ? $"{baseUrl}/api/manager/contracts/{id}/pdf/download" : $"{baseUrl}/api/manager/contracts/{id}/pdf";
        using var response = await client.GetAsync(endpoint, ct);
        await EnsureSuccessAsync(response, ct);

        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/pdf";
        var fileName = response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? $"contract_{id}.pdf";
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return (bytes, contentType, fileName);
    }

    public async Task<ManagerContractHistoryViewModel?> GetHistoryAsync(
        int id,
        int pageNumber = 1,
        int pageSize = 10,
        string? sort = "desc",
        CancellationToken ct = default)
    {
        var url = $"{baseUrl}/api/manager/contracts/{id}/history?pageNumber={pageNumber}&pageSize={pageSize}&sort={sort}";
        using var response = await client.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<ManagerContractHistoryViewModel>(cancellationToken: ct);
    }

    public async Task<UI_Admin.Models.Manager.Contract.ManagerContractChangeRequestListViewModel> GetChangeRequestsPagedAsync(
        string? status,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var queryParams = new List<string>
        {
            $"pageNumber={pageNumber}",
            $"pageSize={pageSize}"
        };

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            queryParams.Add($"status={Uri.EscapeDataString(status.Trim())}");

        var url = $"{baseUrl}/api/manager/contracts/change-requests?{string.Join("&", queryParams)}";
        using var response = await client.GetAsync(url, ct);
        await EnsureSuccessAsync(response, ct);

        var paged = await response.Content.ReadFromJsonAsync<PagedApiResponse<UI_Admin.Models.Manager.Contract.ManagerContractChangeRequestListItemViewModel>>(cancellationToken: ct);
        return new UI_Admin.Models.Manager.Contract.ManagerContractChangeRequestListViewModel
        {
            Items = paged?.Items ?? [],
            PageNumber = paged?.PageNumber ?? pageNumber,
            PageSize = paged?.PageSize ?? pageSize,
            TotalItems = paged?.TotalItems ?? 0,
            StatusFilter = status
        };
    }

    public async Task<UI_Admin.Models.Manager.Contract.ManagerContractChangeRequestDetailViewModel> GetChangeRequestByIdAsync(
        int changeRequestId,
        CancellationToken ct = default)
    {
        var url = $"{baseUrl}/api/manager/contracts/change-requests/{changeRequestId}";
        using var response = await client.GetAsync(url, ct);
        await EnsureSuccessAsync(response, ct);

        var result = await response.Content.ReadFromJsonAsync<UI_Admin.Models.Manager.Contract.ManagerContractChangeRequestDetailViewModel>(cancellationToken: ct);
        if (result != null)
        {
            // Initialize FinalValue from ProposedValue so Manager can review and edit
            foreach (var item in result.Items)
            {
                if (string.IsNullOrEmpty(item.FinalValue))
                {
                    item.FinalValue = item.ProposedValue;
                }
            }
        }
        return result ?? throw new InvalidOperationException("Unable to read contract change request details.");
    }

    public async Task ApproveChangeRequestAsync(
        int changeRequestId,
        UI_Admin.Models.Manager.Contract.ApproveContractChangeRequestViewModel model,
        CancellationToken ct = default)
    {
        var url = $"{baseUrl}/api/manager/contracts/change-requests/{changeRequestId}/approve";
        var payload = new
        {
            reviewComment = string.IsNullOrWhiteSpace(model.ReviewComment) ? null : model.ReviewComment.Trim(),
            items = model.Items.Select(i => new
            {
                fieldName = i.FieldName.Trim(),
                finalValue = i.FinalValue.Trim()
            }).ToList()
        };

        using var response = await client.PostAsJsonAsync(url, payload, ct);
        await EnsureSuccessAsync(response, ct);
    }

    public async Task RejectChangeRequestAsync(
        int changeRequestId,
        string reason,
        CancellationToken ct = default)
    {
        var url = $"{baseUrl}/api/manager/contracts/change-requests/{changeRequestId}/reject";
        var payload = new
        {
            reason = reason.Trim()
        };

        using var response = await client.PostAsJsonAsync(url, payload, ct);
        await EnsureSuccessAsync(response, ct);
    }

    public async Task<List<string>> GetActivePositionOptionsAsync(CancellationToken ct = default)
    {
        var url = $"{baseUrl}/api/manager/employee-types/active";
        using var response = await client.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode) return [];
        var types = await response.Content.ReadFromJsonAsync<List<ActiveEmployeeTypeDto>>(cancellationToken: ct) ?? [];
        return types
            .Select(t => t.TypeName.Trim())
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n)
            .ToList();
    }

    // Contract Addendums
    public async Task<List<ManagerContractAddendumViewModel>> GetAddendumsByContractAsync(int contractId, CancellationToken ct = default)
    {
        using var response = await client.GetAsync($"{baseUrl}/api/manager/contracts/{contractId}/addendums", ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<ManagerContractAddendumViewModel>>(cancellationToken: ct) ?? [];
    }

    public async Task<List<RegionalWageOptionViewModel>> GetRegionalWageOptionsAsync(CancellationToken ct = default)
    {
        using var response = await client.GetAsync($"{baseUrl}/api/manager/contract-addendums/regional-wages", ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<List<RegionalWageOptionViewModel>>(cancellationToken: ct) ?? [];
    }

    public async Task<MinimumWageAddendumPreviewViewModel> PreviewMinWageAddendumAsync(
        int contractId, int regionalMinimumWageId, DateOnly? effectiveFrom, CancellationToken ct = default)
    {
        var url = $"{baseUrl}/api/manager/contracts/{contractId}/addendums/min-wage-preview?regionalMinimumWageId={regionalMinimumWageId}";
        if (effectiveFrom.HasValue)
            url += $"&effectiveFrom={effectiveFrom.Value:yyyy-MM-dd}";
        using var response = await client.GetAsync(url, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<MinimumWageAddendumPreviewViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read minimum wage preview.");
    }

    public async Task<ManagerContractAddendumViewModel> CreateAddendumDraftAsync(int contractId, CreateContractAddendumInputModel model, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contracts/{contractId}/addendums", model, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractAddendumViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read created addendum.");
    }

    public async Task<ManagerContractAddendumViewModel> UpdateAddendumDraftAsync(int addendumId, UpdateContractAddendumInputModel model, CancellationToken ct = default)
    {
        using var response = await client.PutAsJsonAsync($"{baseUrl}/api/manager/contract-addendums/{addendumId}", model, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractAddendumViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read updated addendum.");
    }

    public async Task<ManagerContractAddendumViewModel> SendAddendumAsync(int addendumId, CancellationToken ct = default)
    {
        using var response = await client.PostAsync($"{baseUrl}/api/manager/contract-addendums/{addendumId}/send", null, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractAddendumViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read sent addendum.");
    }

    public async Task<ManagerContractAddendumViewModel> ApproveAddendumAsync(int addendumId, CancellationToken ct = default)
    {
        using var response = await client.PostAsync($"{baseUrl}/api/manager/contract-addendums/{addendumId}/approve", null, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractAddendumViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read approved addendum.");
    }

    public async Task<ManagerContractAddendumViewModel> ReturnAddendumToDraftAsync(int addendumId, string? reason, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contract-addendums/{addendumId}/return-to-draft", new { Reason = reason }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractAddendumViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read addendum.");
    }

    public async Task<ManagerContractAddendumViewModel> CancelAddendumAsync(int addendumId, string reason, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contract-addendums/{addendumId}/cancel", new { Reason = reason }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<ManagerContractAddendumViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read cancelled addendum.");
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> GetAddendumPdfAsync(int addendumId, bool isDownload, CancellationToken ct = default)
    {
        var endpoint = isDownload
            ? $"{baseUrl}/api/manager/contract-addendums/{addendumId}/pdf/download"
            : $"{baseUrl}/api/manager/contract-addendums/{addendumId}/pdf";
        using var response = await client.GetAsync(endpoint, ct);
        await EnsureSuccessAsync(response, ct);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/pdf";
        var fileName = response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? $"addendum_{addendumId}.pdf";
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return (bytes, contentType, fileName);
    }

    public async Task<RegionalMinimumWageImpactListViewModel> GetWageImpactAsync(int wageId, CancellationToken ct = default)
    {
        using var response = await client.GetAsync($"{baseUrl}/api/manager/regional-minimum-wages/{wageId}/impact", ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<RegionalMinimumWageImpactListViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read regional minimum wage impact list.");
    }

    public async Task<BulkAddendumOperationResponseViewModel> BulkCreateAddendumsAsync(
        int wageId, IReadOnlyCollection<int> contractIds, DateOnly? effectiveFrom, string reason, string? terms, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contract-addendums/bulk-create", new
        {
            regionalMinimumWageId = wageId,
            contractIds,
            effectiveFrom,
            reason,
            terms
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<BulkAddendumOperationResponseViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read bulk create result.");
    }

    public async Task<BulkAddendumOperationResponseViewModel> BulkSendAddendumsAsync(
        IReadOnlyCollection<int> addendumIds, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contract-addendums/bulk-send", new
        {
            addendumIds
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<BulkAddendumOperationResponseViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read bulk send result.");
    }

    public async Task<BulkAddendumOperationResponseViewModel> BulkApproveAddendumsAsync(
        IReadOnlyCollection<int> addendumIds, CancellationToken ct = default)
    {
        using var response = await client.PostAsJsonAsync($"{baseUrl}/api/manager/contract-addendums/bulk-approve", new
        {
            addendumIds
        }, ct);
        await EnsureSuccessAsync(response, ct);
        return await response.Content.ReadFromJsonAsync<BulkAddendumOperationResponseViewModel>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Failed to read bulk approve result.");
    }

    private class PagedApiResponse<T>
    {
        public List<T> Items { get; set; } = [];
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalItems { get; set; }
        public int TotalPages { get; set; }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(await ApiErrorReader.ReadErrorMessageAsync(response, ct), null, response.StatusCode);
    }
}


public class SendTerminationWarningResponseModel
{
    public int NotificationId { get; set; }
    public int ContractId { get; set; }
    public short TerminationNoticeNo { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public int SentWarningCount { get; set; }
    public bool CanRequestTermination { get; set; }
}
