using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using UI_Admin.Models.Manager;
using UI_Admin.Models.Manager.Contract;
using UI_Admin.Services;

namespace UI_Admin.Controllers;

[Authorize(Roles = "MANAGER")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class ManagerContractsController(ManagerContractApiService api, IMemoryCache cache) : Controller
{
    private string Owner => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? string.Empty;
    private record Confirmation(string Owner, ContractCreatedResponse Contract);

    [HttpGet]
    public async Task<IActionResult> Index(
        string? search,
        string? status,
        Guid? staffUserId,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        var model = new ManagerContractListViewModel
        {
            PageNumber = page < 1 ? 1 : page,
            PageSize = 10,
            Search = search,
            StatusFilter = status,
            StaffUserIdFilter = staffUserId
        };

        try
        {
            var paged = await api.GetPagedAsync(search, status, staffUserId, model.PageNumber, model.PageSize, cancellationToken);
            model.Items = paged.Items;
            model.TotalItems = paged.TotalItems;
            model.PageNumber = paged.PageNumber;
            model.PageSize = paged.PageSize;
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Auth");
            ModelState.AddModelError(string.Empty, "Unable to load contract list: " + ex.Message);
        }

        try
        {
            model.StaffOptions = await api.GetStaffOptionsAsync(cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return await ExpiredAsync();
        }
        catch
        {
            // Dropdown error should not prevent displaying existing contracts
        }

        try
        {
            model.RegionalWageOptions = await api.GetRegionalWageOptionsAsync(cancellationToken);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return await ExpiredAsync();
        }
        catch
        {
            // Wage options failure should not block rendering contract list
        }

        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Details(
        int id,
        int historyPage = 1,
        int historyPageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (id <= 0)
            return RedirectToAction(nameof(Index));

        try
        {
            var contract = await api.GetByIdAsync(id, cancellationToken);
            historyPage = Math.Max(1, historyPage);
            historyPageSize = Math.Clamp(historyPageSize, 1, 50);

            try
            {
                contract.History = await api.GetHistoryAsync(
                    id,
                    pageNumber: historyPage,
                    pageSize: historyPageSize,
                    sort: "desc",
                    ct: cancellationToken);

                if (contract.History == null)
                {
                    contract.HistoryLoadFailed = true;
                    contract.HistoryErrorMessage = "Unable to load contract history data from the server.";
                }
            }
            catch (Exception ex)
            {
                contract.HistoryLoadFailed = true;
                contract.HistoryErrorMessage = "Connection error loading contract history: " + ex.Message;
            }

            try
            {
                contract.Addendums = await api.GetAddendumsByContractAsync(id, cancellationToken);
                if (string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                {
                    contract.RegionalWageOptions = await api.GetRegionalWageOptionsAsync(cancellationToken);
                }
            }
            catch
            {
                contract.Addendums = [];
            }

            return View(contract);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                TempData["ErrorMessage"] = "You do not have permission to access contracts belonging to another branch.";
                return RedirectToAction(nameof(Index));
            }
            if (ex.StatusCode == HttpStatusCode.NotFound)
            {
                TempData["ErrorMessage"] = "The requested contract was not found.";
                return RedirectToAction(nameof(Index));
            }

            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> StaffOptions([FromQuery] string? mode, CancellationToken cancellationToken)
    {
        try
        {
            var options = await api.GetStaffOptionsAsync(mode, cancellationToken);
            return Json(options);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return Unauthorized();
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> BranchMinimumWage(CancellationToken cancellationToken)
    {
        try
        {
            var wage = await api.GetBranchMinimumWageAsync(cancellationToken);
            return Json(new { minimumWage = wage });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ApplicableWorkingTimeRule([FromQuery] DateOnly? startDate, CancellationToken cancellationToken)
    {
        try
        {
            var rule = await api.GetApplicableWorkingTimeRuleAsync(startDate, cancellationToken);
            if (rule == null)
            {
                return NotFound(new { message = "No applicable working time rule was found for the selected start date." });
            }
            return Json(new
            {
                workingTimeRuleId = rule.WorkingTimeRuleId,
                ruleName = rule.RuleName,
                maxDailyHours = rule.MaxDailyHours,
                maxWeeklyHours = rule.MaxWeeklyHours,
                status = rule.Status,
                effectiveFrom = rule.EffectiveFrom?.ToString("yyyy-MM-dd"),
                effectiveTo = rule.EffectiveTo?.ToString("yyyy-MM-dd")
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Create(string? contractType, CancellationToken cancellationToken)
    {
        var model = new CreateContractViewModel
        {
            ContractType = string.Equals(contractType, "RENEWAL", StringComparison.OrdinalIgnoreCase) ? "RENEWAL" : "NEW"
        };
        return await ReloadAsync(model, cancellationToken);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateContractViewModel model, CancellationToken cancellationToken)
    {
        if (model.StaffUserId.HasValue && string.IsNullOrWhiteSpace(model.EmployeePosition))
        {
            try
            {
                var isRenewal = string.Equals(model.ContractType, "RENEWAL", StringComparison.OrdinalIgnoreCase);
                var mode = isRenewal ? "RENEWAL" : "NEW";
                var options = await api.GetStaffOptionsAsync(mode, cancellationToken);
                var selected = options.FirstOrDefault(s => s.StaffUserId == model.StaffUserId.Value);
                if (!string.IsNullOrWhiteSpace(selected?.CurrentPosition))
                {
                    model.EmployeePosition = selected.CurrentPosition;
                    ModelState.Remove(nameof(model.EmployeePosition));
                }
            }
            catch
            {
                // Fall through to regular model validation
            }
        }

        if (!ModelState.IsValid) return await ReloadAsync(model, cancellationToken);
        try
        {
            var result = await api.CreateAsync(model, cancellationToken);
            var key = Guid.NewGuid().ToString("N");
            cache.Set($"manager-contract:{key}", new Confirmation(Owner, result with { ContractTerms = null }), TimeSpan.FromMinutes(20));
            TempData["SuccessMessage"] = "Draft contract created successfully.";
            return RedirectToAction(nameof(Created), new { key });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            // A branch-scope 403 must keep the entered form and the backend explanation.
            if (ex.StatusCode == HttpStatusCode.Forbidden && ex.Message.StartsWith("Request failed with status code"))
                return RedirectToAction("AccessDenied", "Auth");
            ModelState.AddModelError(string.Empty, ex.StatusCode.HasValue ? ex.Message : "Unable to connect to the server. Please check your connection and try again.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { ModelState.AddModelError(string.Empty, "Request timed out. Please try again."); }
        catch (System.Text.Json.JsonException) { ModelState.AddModelError(string.Empty, "Unable to parse contract creation response. Please try again."); }
        catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); }
        return await ReloadAsync(model, cancellationToken);
    }

    [HttpGet]
    public IActionResult Created(string key)
    {
        if (string.IsNullOrEmpty(key) || !cache.TryGetValue<Confirmation>($"manager-contract:{key}", out var entry) || entry?.Owner != Owner)
            return RedirectToAction(nameof(Create));
        return View(entry.Contract);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
            return RedirectToAction(nameof(Index));

        try
        {
            var contract = await api.GetByIdAsync(id, cancellationToken);
            if (!string.Equals(contract.Status, "DRAFT", StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] = "Contracts can only be edited while in DRAFT status.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var model = new EditContractViewModel
            {
                ContractId = contract.ContractId,
                ContractNumber = contract.ContractNumber,
                EmployeeFullName = contract.EmployeeFullName,
                BranchName = contract.BranchName,
                RegionName = contract.RegionName,
                CurrentHourlyRate = contract.HourlyRate,
                Status = contract.Status,
                StartDate = contract.StartDate,
                EndDate = contract.EndDate,
                EmployeePosition = contract.EmployeePosition,
                MaxDailyWorkingHours = contract.MaxDailyWorkingHours,
                MaxWeeklyWorkingHours = contract.MaxWeeklyWorkingHours,
                ContractTerms = contract.ContractTerms,
                PositionOptions = await api.GetActivePositionOptionsAsync(cancellationToken)
            };

            var rule = await api.GetApplicableWorkingTimeRuleAsync(contract.StartDate, cancellationToken);
            if (rule != null)
            {
                model.ApplicableRuleName = rule.RuleName;
                model.ApplicableRuleStatus = rule.Status;
                model.ApplicableRuleEffectiveFrom = rule.EffectiveFrom;
                model.ApplicableRuleMaxDailyHours = rule.MaxDailyHours;
                model.ApplicableRuleMaxWeeklyHours = rule.MaxWeeklyHours;
            }

            return View(model);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                TempData["ErrorMessage"] = "You do not have permission to access contracts belonging to another branch.";
                return RedirectToAction(nameof(Index));
            }
            if (ex.StatusCode == HttpStatusCode.NotFound)
            {
                TempData["ErrorMessage"] = "The requested contract was not found.";
                return RedirectToAction(nameof(Index));
            }

            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, EditContractViewModel model, CancellationToken cancellationToken = default)
    {
        model.ContractId = id;
        if (!ModelState.IsValid)
        {
            await PopulateEditDisplayFieldsAsync(id, model, cancellationToken);
            return View(model);
        }

        try
        {
            await api.UpdateAsync(id, model, cancellationToken);
            TempData["SuccessMessage"] = "Draft contract updated successfully.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden && ex.Message.StartsWith("Request failed with status code"))
                return RedirectToAction("AccessDenied", "Auth");
            ModelState.AddModelError(string.Empty, ex.StatusCode.HasValue ? ex.Message : "Unable to connect to the server. Please check your connection and try again.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { ModelState.AddModelError(string.Empty, "Request timed out. Please try again."); }
        catch (System.Text.Json.JsonException) { ModelState.AddModelError(string.Empty, "Unable to parse contract update response. Please try again."); }
        catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); }

        await PopulateEditDisplayFieldsAsync(id, model, cancellationToken);
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, string? reason, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
            return RedirectToAction(nameof(Index));

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["ErrorMessage"] = "Please provide a reason for cancelling the contract.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }

        try
        {
            var contract = await api.GetByIdAsync(id, cancellationToken);
            if (contract.IsStaffCurrentlyInShift)
            {
                TempData["ErrorMessage"] = $"Cannot cancel contract {contract.ContractNumber}. The employee is currently working in shift {contract.StaffInShiftMessage}. The contract can only be cancelled after the employee finishes their shift.";
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl);
                return RedirectToAction(nameof(Details), new { id });
            }

            await api.CancelAsync(id, reason.Trim(), cancellationToken);
            TempData["SuccessMessage"] = "Contract has been cancelled successfully.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }
            TempData["ErrorMessage"] = ex.Message;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Terminate(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
            return RedirectToAction(nameof(Index));

        try
        {
            var contract = await api.GetByIdAsync(id, cancellationToken);
            if (!string.Equals(contract.Status, "ACTIVE", StringComparison.OrdinalIgnoreCase))
            {
                TempData["ErrorMessage"] = "Only ACTIVE contracts can be terminated early. For contracts that are not active yet, please use Cancel.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var warnings = await api.GetTerminationWarningsAsync(id, cancellationToken);
            var warningCount = warnings.Count;
            var nextWarningNo = Math.Min(3, warningCount + 1);

            var model = new ContractTerminationPageViewModel
            {
                ContractId = contract.ContractId,
                ContractNumber = contract.ContractNumber,
                Status = contract.Status,
                StaffUserId = contract.StaffUserId,
                EmployeeFullName = contract.EmployeeFullName,
                EmployeePosition = contract.EmployeePosition,
                BranchName = contract.BranchName,
                RegionName = contract.RegionName,
                StartDate = contract.StartDate,
                EndDate = contract.EndDate,
                HourlyRate = contract.HourlyRate,
                WarningCount = warningCount,
                Warnings = warnings,
                IsStaffCurrentlyInShift = contract.IsStaffCurrentlyInShift,
                StaffInShiftMessage = contract.StaffInShiftMessage,
                WarningTitle = $"Internal violation warning #{nextWarningNo}",
                WarningContent = $"Internal warning record #{nextWarningNo}/3 (attendance / shift safety monitoring only). This internal record does not automatically terminate the contract.",
                TerminationEffectiveDate = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7))
            };

            return View(model);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                TempData["ErrorMessage"] = "You do not have permission to access this contract.";
                return RedirectToAction(nameof(Index));
            }
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Terminate(int id, string? reason, DateOnly? terminationEffectiveDate, bool legalComplianceConfirmed = false, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        if (id <= 0)
            return RedirectToAction(nameof(Index));

        if (!legalComplianceConfirmed)
        {
            TempData["ErrorMessage"] = "Please manually confirm compliance with Articles 34, 36, 122, and 125 of the Labor Code outside the system before recording contract termination.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Terminate), new { id });
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["ErrorMessage"] = "Please provide a reason for terminating the contract.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Terminate), new { id });
        }

        try
        {
            var contract = await api.GetByIdAsync(id, cancellationToken);
            if (contract.IsStaffCurrentlyInShift)
            {
                TempData["ErrorMessage"] = $"Cannot terminate contract {contract.ContractNumber}. The employee is currently working in shift {contract.StaffInShiftMessage}. The contract can only be terminated after the employee finishes their shift.";
                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl);
                return RedirectToAction(nameof(Terminate), new { id });
            }

            await api.TerminateAsync(id, reason.Trim(), terminationEffectiveDate, legalComplianceConfirmed, cancellationToken);
            TempData["SuccessMessage"] = "Contract termination has been manually confirmed and recorded. Accrued wages up to the effective date are preserved.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }
            TempData["ErrorMessage"] = ex.Message;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendTerminationWarning(
        int contractId,
        string title,
        string content,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        if (contractId <= 0)
            return RedirectToAction(nameof(Index));

        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < 3 || title.Trim().Length > 150)
        {
            TempData["ErrorMessage"] = "The warning title must contain between 3 and 150 characters.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id = contractId });
        }

        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length < 5 || content.Trim().Length > 1000)
        {
            TempData["ErrorMessage"] = "The warning message must contain between 5 and 1,000 characters.";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id = contractId });
        }

        try
        {
            var result = await api.SendTerminationWarningAsync(contractId, title.Trim(), content.Trim(), cancellationToken);
            TempData["SuccessMessage"] = $"Internal violation warning #{result.TerminationNoticeNo}/3 recorded and sent to the employee (advisory tracking only).";
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Terminate), new { id = contractId });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden)
            {
                TempData["ErrorMessage"] = ex.Message;
                return RedirectToAction(nameof(Index));
            }
            TempData["ErrorMessage"] = ex.Message;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id = contractId });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);
            return RedirectToAction(nameof(Details), new { id = contractId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> PreviewPdf(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(Index));
        try
        {
            var res = await api.GetPdfPreviewAsync(id, cancellationToken);
            return File(res.Bytes, res.ContentType);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(Index));
        try
        {
            await api.SendContractAsync(id, cancellationToken);
            TempData["SuccessMessage"] = "The contract PDF has been generated and sent to the staff member successfully.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(Index));
        try
        {
            var updated = await api.ApproveContractAsync(id, cancellationToken);
            TempData["SuccessMessage"] = $"Contract {updated.ContractNumber} has been approved and is now {updated.Status}.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnToDraft(int id, string? reason = null, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(Index));
        try
        {
            await api.ReturnToDraftAsync(id, reason, cancellationToken);
            TempData["SuccessMessage"] = "The contract has been returned to DRAFT. Please update and resend it to the staff member for confirmation.";
            return RedirectToAction(nameof(Edit), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Pdf(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(Index));
        try
        {
            var res = await api.GetPdfFileAsync(id, isDownload: false, cancellationToken);
            return File(res.Bytes, res.ContentType);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadPdf(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(Index));
        try
        {
            var res = await api.GetPdfFileAsync(id, isDownload: true, cancellationToken);
            return File(res.Bytes, res.ContentType, res.FileName ?? $"Contract_{id}.pdf");
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    // ==========================================
    // Contract Change Requests
    // ==========================================

    [HttpGet]
    public async Task<IActionResult> ChangeRequests(
        string? status = "SUBMITTED",
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var model = await api.GetChangeRequestsPagedAsync(status, page, 10, cancellationToken);
            return View(model);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Auth");
            TempData["ErrorMessage"] = $"Unable to load change requests list: {ex.Message}";
            return View(new ManagerContractChangeRequestListViewModel { StatusFilter = status });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = $"An error occurred: {ex.Message}";
            return View(new ManagerContractChangeRequestListViewModel { StatusFilter = status });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ChangeRequestDetails(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(ChangeRequests));
        try
        {
            var detail = await api.GetChangeRequestByIdAsync(id, cancellationToken);
            detail.PositionOptions = await api.GetActivePositionOptionsAsync(cancellationToken);
            return View(detail);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Auth");
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(ChangeRequests));
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = $"Change request details not found: {ex.Message}";
            return RedirectToAction(nameof(ChangeRequests));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveChangeRequest(
        int id,
        ApproveContractChangeRequestViewModel model,
        CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(ChangeRequests));

        try
        {
            await api.ApproveChangeRequestAsync(id, model, cancellationToken);
            TempData["SuccessMessage"] = "The change request has been approved and the contract updated. The revised contract has been sent to the staff member for acceptance.";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = $"Unable to approve change request: {ex.Message}";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = $"An error occurred while approving the change request: {ex.Message}";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectChangeRequest(
        int id,
        RejectContractChangeRequestViewModel model,
        CancellationToken cancellationToken = default)
    {
        if (id <= 0) return RedirectToAction(nameof(ChangeRequests));

        if (string.IsNullOrWhiteSpace(model.Reason))
        {
            TempData["ErrorMessage"] = "A reason for rejecting the change request is required.";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }

        try
        {
            await api.RejectChangeRequestAsync(id, model.Reason, cancellationToken);
            TempData["SuccessMessage"] = "The change request has been rejected. The contract status has been restored.";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = $"Unable to reject change request: {ex.Message}";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = $"An error occurred while rejecting the change request: {ex.Message}";
            return RedirectToAction(nameof(ChangeRequestDetails), new { id });
        }
    }

    private async Task PopulateEditDisplayFieldsAsync(int id, EditContractViewModel model, CancellationToken ct)
    {
        try
        {
            var existing = await api.GetByIdAsync(id, ct);
            model.ContractNumber = existing.ContractNumber;
            model.EmployeeFullName = existing.EmployeeFullName;
            model.BranchName = existing.BranchName;
            model.RegionName = existing.RegionName;
            model.CurrentHourlyRate = existing.HourlyRate;
            model.Status = existing.Status;
            model.PositionOptions = await api.GetActivePositionOptionsAsync(ct);

            var rule = await api.GetApplicableWorkingTimeRuleAsync(model.StartDate ?? existing.StartDate, ct);
            if (rule != null)
            {
                model.ApplicableRuleName = rule.RuleName;
                model.ApplicableRuleStatus = rule.Status;
                model.ApplicableRuleEffectiveFrom = rule.EffectiveFrom;
                model.ApplicableRuleMaxDailyHours = rule.MaxDailyHours;
                model.ApplicableRuleMaxWeeklyHours = rule.MaxWeeklyHours;
            }
        }
        catch
        {
            // Ignore display-enrichment failure on error redisplay
        }
    }

    private async Task<IActionResult> ReloadAsync(CreateContractViewModel model, CancellationToken ct)
    {
        try
        {
            var isRenewal = string.Equals(model.ContractType, "RENEWAL", StringComparison.OrdinalIgnoreCase);
            var mode = isRenewal ? "RENEWAL" : "NEW";
            var options = await api.GetStaffOptionsAsync(mode, ct);
            model.StaffOptions = options;
            if (isRenewal)
            {
                model.RenewalStaffOptions = options;
            }
            else
            {
                model.NewStaffOptions = options;
            }

            if (model.StaffUserId.HasValue && string.IsNullOrWhiteSpace(model.EmployeePosition))
            {
                var selected = options.FirstOrDefault(s => s.StaffUserId == model.StaffUserId.Value);
                if (!string.IsNullOrWhiteSpace(selected?.CurrentPosition))
                {
                    model.EmployeePosition = selected.CurrentPosition;
                }
            }
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            if (ex.StatusCode == HttpStatusCode.Forbidden) return RedirectToAction("AccessDenied", "Auth");
            ModelState.AddModelError(string.Empty, "Unable to load staff list. Please try again.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { ModelState.AddModelError(string.Empty, "Staff list loading timed out. Please try again."); }
        catch (System.Text.Json.JsonException) { ModelState.AddModelError(string.Empty, "Unable to parse staff list data. Please try again."); }

        try
        {
            model.PositionOptions = await api.GetActivePositionOptionsAsync(ct);
        }
        catch
        {
            model.PositionOptions = [];
        }

        try
        {
            model.RegionalMinimumWage = await api.GetBranchMinimumWageAsync(ct);
            if (string.Equals(model.ContractType, "NEW", StringComparison.OrdinalIgnoreCase) && (!model.HourlyRate.HasValue || model.HourlyRate.Value <= 0) && model.RegionalMinimumWage > 0)
            {
                model.HourlyRate = model.RegionalMinimumWage;
            }
        }
        catch
        {
            model.RegionalMinimumWage = 0m;
        }

        try
        {
            var rule = await api.GetApplicableWorkingTimeRuleAsync(model.StartDate, ct);
            if (rule != null)
            {
                model.ApplicableRuleName = rule.RuleName;
                model.ApplicableRuleStatus = rule.Status;
                model.ApplicableRuleEffectiveFrom = rule.EffectiveFrom;
                model.ApplicableRuleMaxDailyHours = rule.MaxDailyHours;
                model.ApplicableRuleMaxWeeklyHours = rule.MaxWeeklyHours;
            }
        }
        catch
        {
            // Ignore rule enrichment failure on initial GET
        }

        return View("Create", model);
    }

    private async Task<IActionResult> ExpiredAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login", "Auth", new { returnUrl = Url.Action(nameof(Index), "ManagerContracts") });
    }

    [HttpGet]
    public async Task<IActionResult> PreviewMinWageAddendum(int contractId, int regionalMinimumWageId, DateOnly? effectiveFrom, CancellationToken cancellationToken = default)
    {
        try
        {
            var preview = await api.PreviewMinWageAddendumAsync(contractId, regionalMinimumWageId, effectiveFrom, cancellationToken);
            return Json(preview);
        }
        catch (Exception ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAddendum(int contractId, CreateContractAddendumInputModel model, CancellationToken cancellationToken = default)
    {
        try
        {
            var created = await api.CreateAddendumDraftAsync(contractId, model, cancellationToken);
            TempData["SuccessMessage"] = $"Addendum draft {created.AddendumNumber} created.";
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id = contractId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAddendum(int addendumId, int contractId, UpdateContractAddendumInputModel model, CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = await api.UpdateAddendumDraftAsync(addendumId, model, cancellationToken);
            TempData["SuccessMessage"] = $"Addendum draft {updated.AddendumNumber} updated.";
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id = contractId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendAddendum(int addendumId, int contractId, CancellationToken cancellationToken = default)
    {
        try
        {
            var sent = await api.SendAddendumAsync(addendumId, cancellationToken);
            TempData["SuccessMessage"] = $"Addendum {sent.AddendumNumber} sent to staff.";
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id = contractId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApproveAddendum(int addendumId, int contractId, CancellationToken cancellationToken = default)
    {
        try
        {
            var approved = await api.ApproveAddendumAsync(addendumId, cancellationToken);
            TempData["SuccessMessage"] = $"Addendum {approved.AddendumNumber} approved ({approved.Status}).";
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id = contractId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnAddendumToDraft(int addendumId, int contractId, string? reason = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var updated = await api.ReturnAddendumToDraftAsync(addendumId, reason, cancellationToken);
            TempData["SuccessMessage"] = $"Addendum {updated.AddendumNumber} returned to DRAFT.";
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id = contractId });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelAddendum(int addendumId, int contractId, string reason, CancellationToken cancellationToken = default)
    {
        try
        {
            var cancelled = await api.CancelAddendumAsync(addendumId, reason, cancellationToken);
            TempData["SuccessMessage"] = $"Addendum {cancelled.AddendumNumber} cancelled.";
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(Details), new { id = contractId });
    }

    [HttpGet]
    public async Task<IActionResult> AddendumPdf(int addendumId, int contractId, CancellationToken cancellationToken = default)
    {
        try
        {
            var res = await api.GetAddendumPdfAsync(addendumId, isDownload: false, cancellationToken);
            return File(res.Bytes, res.ContentType);
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id = contractId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadAddendumPdf(int addendumId, int contractId, CancellationToken cancellationToken = default)
    {
        try
        {
            var res = await api.GetAddendumPdfAsync(addendumId, isDownload: true, cancellationToken);
            return File(res.Bytes, res.ContentType, res.FileName);
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Details), new { id = contractId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> WageImpact(int wageId, bool showCaseA = false, CancellationToken cancellationToken = default)
    {
        if (wageId <= 0) return RedirectToAction(nameof(Index));
        try
        {
            var impact = await api.GetWageImpactAsync(wageId, cancellationToken);
            ViewBag.ShowCaseA = showCaseA;
            if (TempData["BulkOperationResultJson"] is string resultJson && !string.IsNullOrWhiteSpace(resultJson))
            {
                try
                {
                    ViewBag.BulkResult = System.Text.Json.JsonSerializer.Deserialize<BulkAddendumUiResultViewModel>(resultJson);
                }
                catch
                {
                    // Ignore malformed TempData payload
                }
            }
            return View(impact);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized) return await ExpiredAsync();
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkCreateAddendums(
        int wageId,
        List<int> contractIds,
        DateOnly? effectiveFrom,
        string reason,
        string? terms,
        CancellationToken cancellationToken = default)
    {
        if (wageId <= 0) return RedirectToAction(nameof(Index));
        if (contractIds == null || contractIds.Count == 0)
        {
            TempData["ErrorMessage"] = "Please select at least one eligible contract.";
            return RedirectToAction(nameof(WageImpact), new { wageId });
        }

        try
        {
            var res = await api.BulkCreateAddendumsAsync(wageId, contractIds, effectiveFrom, reason, terms, cancellationToken);
            StoreBulkResultTempData("Bulk Create", res);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return await ExpiredAsync();
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(WageImpact), new { wageId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkSendAddendums(
        int wageId,
        List<int> addendumIds,
        CancellationToken cancellationToken = default)
    {
        return await RunBulkAddendumActionAsync(wageId, addendumIds, "Bulk Send",
            ids => api.BulkSendAddendumsAsync(ids, cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkApproveAddendums(
        int wageId,
        List<int> addendumIds,
        CancellationToken cancellationToken = default)
    {
        return await RunBulkAddendumActionAsync(wageId, addendumIds, "Bulk Approve",
            ids => api.BulkApproveAddendumsAsync(ids, cancellationToken));
    }

    private async Task<IActionResult> RunBulkAddendumActionAsync(
        int wageId,
        List<int>? addendumIds,
        string label,
        Func<IReadOnlyCollection<int>, Task<BulkAddendumOperationResponseViewModel>> executor)
    {
        if (wageId <= 0) return RedirectToAction(nameof(Index));
        if (addendumIds == null || addendumIds.Count == 0)
        {
            TempData["ErrorMessage"] = "Please select at least one addendum.";
            return RedirectToAction(nameof(WageImpact), new { wageId });
        }

        try
        {
            var res = await executor(addendumIds);
            StoreBulkResultTempData(label, res);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            return await ExpiredAsync();
        }
        catch (Exception ex)
        {
            TempData["ErrorMessage"] = ex.Message;
        }
        return RedirectToAction(nameof(WageImpact), new { wageId });
    }

    private void StoreBulkResultTempData(string actionName, BulkAddendumOperationResponseViewModel res)
    {
        TempData["BulkOperationResultJson"] = System.Text.Json.JsonSerializer.Serialize(new BulkAddendumUiResultViewModel
        {
            ActionName = actionName,
            Result = res
        });

        var failedOrSkipped = res.FailedCount + res.SkippedCount;

        if (res.SucceededCount > 0 && failedOrSkipped == 0)
        {
            var (successTitle, successMessage) = actionName switch
            {
                "Bulk Create" => (
                    "Addendums created successfully.",
                    $"{res.SucceededCount} contract addendums have been created."
                ),
                "Bulk Send" => (
                    "Addendums sent successfully.",
                    $"{res.SucceededCount} contract addendums have been sent to staff."
                ),
                "Bulk Approve" => (
                    "Addendums approved successfully.",
                    $"{res.SucceededCount} contract addendums have been approved."
                ),
                _ => (
                    "Operation completed successfully.",
                    $"{res.SucceededCount} item(s) have been processed."
                )
            };

            TempData["SuccessTitle"] = successTitle;
            TempData["SuccessMessage"] = successMessage;
        }
        else if (res.SucceededCount > 0)
        {
            var actionTitle = actionName switch
            {
                "Bulk Create" => "Create Addendums",
                "Bulk Send" => "Send Addendums",
                "Bulk Approve" => "Approve Addendums",
                _ => actionName
            };
            TempData["WarningTitle"] = $"{actionTitle} — Partial Success";
            TempData["WarningMessage"] = $"{res.SucceededCount} succeeded, {res.SkippedCount} skipped, and {res.FailedCount} failed out of {res.RequestedCount} selected.";
        }
        else
        {
            var actionTitle = actionName switch
            {
                "Bulk Create" => "Create Addendums",
                "Bulk Send" => "Send Addendums",
                "Bulk Approve" => "Approve Addendums",
                _ => actionName
            };
            TempData["ErrorTitle"] = $"{actionTitle} Failed";
            TempData["ErrorMessage"] = res.RequestedCount > 0
                ? $"No addendums were processed ({res.SkippedCount} skipped, {res.FailedCount} failed)."
                : "No addendums were processed.";
        }
    }
}
