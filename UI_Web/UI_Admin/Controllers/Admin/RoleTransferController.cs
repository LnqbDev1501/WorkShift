using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UI_Admin.Models.Admin.RoleTransfer;
using UI_Admin.Services.Admin;

namespace UI_Admin.Controllers.Admin;

[Authorize(Roles = "ADMIN")]
public class RoleTransferController : Controller
{
    private readonly RoleTransferApiService _roleTransferApiService;

    public RoleTransferController(RoleTransferApiService roleTransferApiService)
    {
        _roleTransferApiService = roleTransferApiService;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        [FromQuery] string? search,
        [FromQuery] int? roleId,
        [FromQuery] int pageNumber = 1,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var model = await _roleTransferApiService.GetIndexAsync(search, roleId, pageNumber, cancellationToken);
            return View(model);
        }
        catch (Exception ex)
        {
            ViewBag.LoadError = $"Unable to connect to WorkShift API ({ex.Message}). Please verify WorkShiftServer.API is running.";
            return View(new RoleTransferIndexViewModel
            {
                Search = search,
                RoleId = roleId,
                PageNumber = pageNumber
            });
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Transfer(
        ExecuteRoleTransferFormModel form,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            TempData["RoleTransferError"] = "Please select valid Target Role and Target Branch.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var message = await _roleTransferApiService.TransferRoleAsync(form, cancellationToken);
            TempData["RoleTransferSuccess"] = message;
        }
        catch (HttpRequestException ex)
        {
            TempData["RoleTransferError"] = ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TransferBranch(
        ExecuteBranchTransferFormModel form,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            TempData["RoleTransferError"] = "Please select valid Target Branch and Employee Type.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var message = await _roleTransferApiService.TransferStaffBranchAsync(form, cancellationToken);
            TempData["RoleTransferSuccess"] = message;
        }
        catch (HttpRequestException ex)
        {
            TempData["RoleTransferError"] = ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}
