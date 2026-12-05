using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using UI_Admin.Controllers.EmployeeAdjustments;
using UI_Admin.Models.EmployeeAdjustments;
using UI_Admin.Services;

namespace UI_Admin.Controllers.Manager;

[Authorize(Roles = "MANAGER")]
public sealed class ManagerEmployeePenaltiesController(EmployeeAdjustmentApiService api,
    ManagerStaffApiService staff, ILogger<ManagerEmployeePenaltiesController> logger)
    : ManagerEmployeeAdjustmentControllerBase(api, staff, logger)
{
    protected override string AdjustmentType => EmployeeAdjustmentTypes.Penalty;
    protected override string EntityLabel => "Compensation";

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestAdjustment(
        int id,
        [Bind(Prefix = "AdjustmentRequest")] RequestCompensationAdjustmentViewModel request,
        CancellationToken ct)
    {
        if (id <= 0) return NotFound();

        if (!ModelState.IsValid)
        {
            try
            {
                var item = await Api.DetailAsync(AdjustmentType, id, ct);
                return View(ViewRoot + "Details.cshtml", new EmployeeAdjustmentDetailsViewModel
                {
                    Item = item,
                    AdjustmentRequest = request
                });
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { return Failure(ex); }
        }

        try
        {
            var created = await Api.RequestAdjustmentAsync(id, request, ct);
            TempData["EmployeeAdjustmentSuccess"] = $"Compensation adjustment (Revision #{created.RevisionNo}) sent to Admin for approval.";
            return RedirectToAction(nameof(Details), new { id = created.RewardCompensationId });
        }
        catch (EmployeeAdjustmentApiException ex) when (ex.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            return Failure(ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Logger.LogError(ex, "Compensation adjustment request failed for root {Id}.", id);
            TempData["EmployeeAdjustmentError"] = Error(ex);
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
