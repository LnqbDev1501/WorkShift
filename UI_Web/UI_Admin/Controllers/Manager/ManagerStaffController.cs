using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UI_Admin.Models;
using UI_Admin.Models.Catalog;
using UI_Admin.Services;

namespace UI_Admin.Controllers;

[Authorize(Roles = "MANAGER")]
public class ManagerStaffController : Controller
{
    private readonly ManagerStaffApiService _managerStaffApiService;
    private readonly CategoryApiService _categoryApiService;
    private readonly ILogger<ManagerStaffController> _logger;

    public ManagerStaffController(
        ManagerStaffApiService managerStaffApiService,
        CategoryApiService categoryApiService,
        ILogger<ManagerStaffController> logger)
    {
        _managerStaffApiService = managerStaffApiService;
        _categoryApiService = categoryApiService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        [FromQuery] string? search,
        [FromQuery] string? status = "all",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = ListPaginationViewModel.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = ListPaginationViewModel.DefaultPageSize;

        var viewModel = await _managerStaffApiService.GetStaffListAsync(search, status, page, pageSize, cancellationToken);

        if (TempData["SuccessMessage"] is string success)
            viewModel.SuccessMessage = success;
        if (TempData["ErrorMessage"] is string error)
            viewModel.ErrorMessage = error;

        return View("Index", viewModel);
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? search,
        [FromQuery] string? status = "all",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = ListPaginationViewModel.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        return await Index(search, status, page, pageSize, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var detail = await _managerStaffApiService.GetStaffDetailAsync(id, cancellationToken);
        if (detail == null)
        {
            TempData["ErrorMessage"] = "Staff account not found.";
            return RedirectToAction(nameof(Index));
        }

        return View(detail);
    }

    [HttpGet]
    public async Task<IActionResult> Create(CancellationToken cancellationToken = default)
    {
        return View(new CreateStaffAccountViewModel
        {
            Categories = await _categoryApiService.GetActiveOptionsAsync(cancellationToken),
            EmployeeTypes = await _managerStaffApiService.GetActiveEmployeeTypeOptionsAsync(cancellationToken)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateStaffAccountViewModel model, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            model.Categories = await _categoryApiService.GetActiveOptionsAsync(cancellationToken);
            model.EmployeeTypes = await _managerStaffApiService.GetActiveEmployeeTypeOptionsAsync(cancellationToken);
            return View(model);
        }

        var (success, errorMessage) = await _managerStaffApiService.CreateStaffAsync(model, cancellationToken);
        if (success)
        {
            TempData["SuccessMessage"] = $"Staff account '{model.Email}' created successfully.";
            return RedirectToAction(nameof(Index));
        }

        model.Categories = await _categoryApiService.GetActiveOptionsAsync(cancellationToken);
        model.EmployeeTypes = await _managerStaffApiService.GetActiveEmployeeTypeOptionsAsync(cancellationToken);
        ModelState.AddModelError(string.Empty, errorMessage ?? "Failed to create staff account.");
        return View(model);
    }

    /* Hidden: Edit Staff Account for Manager
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty) return NotFound();

        var detail = await _managerStaffApiService.GetStaffDetailAsync(id, cancellationToken);
        if (detail == null)
        {
            TempData["ErrorMessage"] = "Staff account not found.";
            return RedirectToAction(nameof(Index));
        }

        if (detail.Status.Equals("INACTIVE", StringComparison.OrdinalIgnoreCase))
        {
            TempData["ErrorMessage"] = "Deactivated staff cannot be edited. Restore the account first.";
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new EditStaffAccountViewModel
        {
            UserId = detail.UserId,
            FullName = detail.FullName,
            Email = detail.Email,
            Phone = detail.Phone,
            IdentityNo = detail.IdentityNo,
            Gender = detail.Gender,
            DateOfBirth = detail.DateOfBirth,
            Address = detail.Address ?? string.Empty,
            Status = detail.Status,
            AvatarUrl = detail.AvatarUrl,
            BranchName = detail.BranchName,
            BranchCode = detail.BranchCode
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, EditStaffAccountViewModel model, CancellationToken cancellationToken = default)
    {
        if (id != model.UserId) return BadRequest();

        var phoneRegex = new System.Text.RegularExpressions.Regex(@"^(03[2-9]|05[689]|07[06-9]|08[1-689]|09[0134678])\d{7}$");
        if (string.IsNullOrWhiteSpace(model.Phone) || !phoneRegex.IsMatch(model.Phone.Trim()))
        {
            ModelState.AddModelError(nameof(model.Phone), "Phone number must be a valid 10-digit Vietnamese mobile number (032-039, 056, 058, 059, 070, 076-079, 081-086, 088, 089, 090, 091, 093, 094, 096-098).");
        }

        if (string.Equals(model.Status, "PENDING", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(model.Email) || model.Email.Trim().Length > 254 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(model.Email.Trim()))
            {
                ModelState.AddModelError(nameof(model.Email), "A valid email address (max 254 characters) is required.");
            }

            var identityRegex = new System.Text.RegularExpressions.Regex(@"^(00[1-9]|0[1-8][0-9]|09[0-6])(\d{6}|\d{9})$");
            if (string.IsNullOrWhiteSpace(model.IdentityNo) || !identityRegex.IsMatch(model.IdentityNo.Trim()))
            {
                ModelState.AddModelError(nameof(model.IdentityNo), "Identity number is invalid. It must contain 9 or 12 digits starting with a valid Vietnam provincial code.");
            }

            if (!model.DateOfBirth.HasValue)
            {
                ModelState.AddModelError(nameof(model.DateOfBirth), "Date of birth is required.");
            }
            else
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (model.DateOfBirth.Value < new DateOnly(1900, 1, 1))
                {
                    ModelState.AddModelError(nameof(model.DateOfBirth), "Date of birth must be on or after January 1, 1900.");
                }
                else if (model.DateOfBirth.Value > today)
                {
                    ModelState.AddModelError(nameof(model.DateOfBirth), "Date of birth cannot be in the future.");
                }
                else if (model.DateOfBirth.Value > today.AddYears(-18))
                {
                    ModelState.AddModelError(nameof(model.DateOfBirth), "Staff must be at least 18 years old.");
                }
            }
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var (success, redirectToList, errorMessage) = await _managerStaffApiService.UpdateStaffAsync(id, model, cancellationToken);
        if (success)
        {
            var isPending = string.Equals(model.Status, "PENDING", StringComparison.OrdinalIgnoreCase);
            TempData["SuccessMessage"] = isPending
                ? $"Staff account '{model.FullName}' updated and setup email resent successfully."
                : $"Staff account '{model.FullName}' updated successfully.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (redirectToList)
        {
            TempData["ErrorMessage"] = errorMessage ?? "This staff account has already completed password setup and is now active.";
            return RedirectToAction(nameof(Index));
        }

        ModelState.AddModelError(string.Empty, errorMessage ?? "Failed to update staff account.");
        return View(model);
    }
    */

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken = default)
    {
        var (success, errorMessage) = await _managerStaffApiService.DeactivateStaffAsync(id, cancellationToken);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] =
            success ? "Staff account deactivated successfully." : (errorMessage ?? "Failed to deactivate staff account.");

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken = default)
    {
        var (success, errorMessage) = await _managerStaffApiService.RemovePendingStaffAsync(id, cancellationToken);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] =
            success ? "Pending staff account removed successfully. You can now recreate it with corrected information." : (errorMessage ?? "Failed to remove pending staff account.");

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(Guid id, CancellationToken cancellationToken = default)
    {
        var (success, errorMessage) = await _managerStaffApiService.RestoreStaffAsync(id, cancellationToken);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] =
            success ? "Staff account restored successfully." : (errorMessage ?? "Failed to restore staff account.");

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendSetupLink(Guid id, CancellationToken cancellationToken = default)
    {
        var (success, errorMessage) = await _managerStaffApiService.ResendSetupLinkAsync(id, cancellationToken);
        TempData[success ? "SuccessMessage" : "ErrorMessage"] =
            success ? "Setup link has been resent to the staff email." : (errorMessage ?? "Failed to resend setup link.");

        return RedirectToAction(nameof(Index));
    }
}