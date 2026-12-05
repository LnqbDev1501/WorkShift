using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using WorkShiftManagement.BLL.DTOs.Manager.Request;
using WorkShiftManagement.BLL.DTOs.Manager.Response;
using WorkShiftManagement.BLL.Interfaces.Manager;

namespace WorkShiftServer.API.Controllers.Manager;

[ApiController]
[Authorize(Roles = "MANAGER")]
[Route("api/manager")]
public class ManagerContractAddendumController(
    IManagerContractAddendumService service,
    WorkShiftManagement.BLL.Interfaces.Admin.IRegionalMinimumWageService regionalMinimumWageService,
    ILogger<ManagerContractAddendumController> logger) : ControllerBase
{
    private Guid? GetManagerId()
    {
        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue("user_id");
        return Guid.TryParse(subject, out var id) ? id : null;
    }

    [HttpGet("regional-minimum-wages/{wageId:int}/impact")]
    public async Task<ActionResult<WorkShiftManagement.BLL.DTOs.Admin.Response.RegionalMinimumWageImpactListResponse>> GetWageImpact(
        [FromRoute] int wageId, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await regionalMinimumWageService.GetManagerImpactListAsync(managerId.Value, wageId, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load minimum wage impact list for wage {WageId}", wageId);
            return StatusCode(500, new { message = "Impact list could not be retrieved." });
        }
    }

    [HttpGet("contracts/{contractId:int}/addendums")]
    public async Task<ActionResult<IReadOnlyList<ManagerContractAddendumResponse>>> GetByContract(
        [FromRoute] int contractId, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.GetByContractIdAsync(managerId.Value, contractId, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get addendums for contract {ContractId}", contractId);
            return StatusCode(500, new { message = "Contract addendums could not be retrieved." });
        }
    }

    [HttpGet("contract-addendums/regional-wages")]
    public async Task<ActionResult<IReadOnlyList<RegionalWageOptionResponse>>> GetRegionalWageOptions(CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.GetRegionalWageOptionsAsync(managerId.Value, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get regional wage options.");
            return StatusCode(500, new { message = "Regional minimum wage options could not be retrieved." });
        }
    }

    [HttpGet("contracts/{contractId:int}/addendums/min-wage-preview")]
    public async Task<ActionResult<MinimumWageAddendumPreviewResponse>> PreviewMinWage(
        [FromRoute] int contractId,
        [FromQuery] int regionalMinimumWageId,
        [FromQuery] DateOnly? effectiveFrom,
        CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.PreviewMinimumWageAdjustmentAsync(managerId.Value, contractId, regionalMinimumWageId, effectiveFrom, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to preview minimum wage adjustment for contract {ContractId}", contractId);
            return StatusCode(500, new { message = "Unable to preview minimum wage adjustment." });
        }
    }

    [HttpGet("contract-addendums/{id:int}")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> GetById(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.GetByIdAsync(managerId.Value, id, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be retrieved." });
        }
    }

    [HttpPost("contracts/{contractId:int}/addendums")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> CreateDraft(
        [FromRoute] int contractId,
        [FromBody] CreateContractAddendumRequest request,
        CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            var created = await service.CreateDraftAsync(managerId.Value, contractId, request, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, created);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to create addendum draft for contract {ContractId}", contractId);
            return StatusCode(500, new { message = "Contract addendum could not be created." });
        }
    }

    [HttpPut("contract-addendums/{id:int}")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> UpdateDraft(
        [FromRoute] int id,
        [FromBody] UpdateContractAddendumRequest request,
        CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.UpdateDraftAsync(managerId.Value, id, request, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to update addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be updated." });
        }
    }

    [HttpPost("contract-addendums/{id:int}/send")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> Send(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.SendToStaffAsync(managerId.Value, id, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be sent." });
        }
    }

    [HttpPost("contract-addendums/{id:int}/approve")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> Approve(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.ApproveAsync(managerId.Value, id, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to approve addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be approved." });
        }
    }

    [HttpPost("contract-addendums/bulk-create")]
    public async Task<ActionResult<BulkAddendumOperationResponse>> BulkCreate(
        [FromBody] BulkCreateContractAddendumsRequest request, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.BulkCreateDraftsAsync(managerId.Value, request, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to bulk create contract addendums");
            return StatusCode(500, new { message = "Bulk create contract addendums failed." });
        }
    }

    [HttpPost("contract-addendums/bulk-send")]
    public async Task<ActionResult<BulkAddendumOperationResponse>> BulkSend(
        [FromBody] BulkAddendumActionRequest request, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.BulkSendToStaffAsync(managerId.Value, request, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to bulk send contract addendums");
            return StatusCode(500, new { message = "Bulk send contract addendums failed." });
        }
    }

    [HttpPost("contract-addendums/bulk-approve")]
    public async Task<ActionResult<BulkAddendumOperationResponse>> BulkApprove(
        [FromBody] BulkAddendumActionRequest request, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.BulkApproveAsync(managerId.Value, request, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to bulk approve contract addendums");
            return StatusCode(500, new { message = "Bulk approve contract addendums failed." });
        }
    }

    [HttpPost("contract-addendums/{id:int}/return-to-draft")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> ReturnToDraft(
        [FromRoute] int id,
        [FromBody] ReturnContractAddendumToDraftRequest? request,
        CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.ReturnToDraftAsync(managerId.Value, id, request?.Reason, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to return addendum {AddendumId} to draft", id);
            return StatusCode(500, new { message = "Contract addendum could not be returned to draft." });
        }
    }

    [HttpPost("contract-addendums/{id:int}/cancel")]
    public async Task<ActionResult<ManagerContractAddendumResponse>> Cancel(
        [FromRoute] int id,
        [FromBody] CancelContractAddendumRequest request,
        CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.CancelAsync(managerId.Value, id, request, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to cancel addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be cancelled." });
        }
    }

    [HttpGet("contract-addendums/{id:int}/pdf")]
    public async Task<IActionResult> GetPdf([FromRoute] int id, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            var (bytes, contentType, fileName) = await service.GetPdfFileAsync(managerId.Value, id, false, cancellationToken);
            Response.Headers.Append("Content-Disposition", $"inline; filename=\"{fileName}\"");
            return File(bytes, contentType);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to retrieve PDF for addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Unable to retrieve addendum PDF." });
        }
    }

    [HttpGet("contract-addendums/{id:int}/pdf/download")]
    public async Task<IActionResult> DownloadPdf([FromRoute] int id, CancellationToken cancellationToken)
    {
        var managerId = GetManagerId();
        if (!managerId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            var (bytes, contentType, fileName) = await service.GetPdfFileAsync(managerId.Value, id, true, cancellationToken);
            return File(bytes, contentType, fileName);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to download PDF for addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Unable to download addendum PDF." });
        }
    }
}
