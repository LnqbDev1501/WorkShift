using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using WorkShiftManagement.BLL.DTOs.Staff.Request;
using WorkShiftManagement.BLL.DTOs.Staff.Response;
using WorkShiftManagement.BLL.Interfaces.Staff;

namespace WorkShiftServer.API.Controllers.Staff;

[ApiController]
[Authorize(Roles = "STAFF")]
[Route("api/staff")]
public class StaffContractAddendumController(
    IStaffContractAddendumService service,
    ILogger<StaffContractAddendumController> logger) : ControllerBase
{
    private Guid? GetStaffId()
    {
        var subject = User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? User.FindFirstValue("sub")
            ?? User.FindFirstValue("user_id");
        return Guid.TryParse(subject, out var id) ? id : null;
    }

    [HttpGet("contracts/{contractId:int}/addendums")]
    public async Task<ActionResult<IReadOnlyList<StaffContractAddendumResponse>>> GetByContract(
        [FromRoute] int contractId, CancellationToken cancellationToken)
    {
        var staffId = GetStaffId();
        if (!staffId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.GetByContractIdAsync(staffId.Value, contractId, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Staff failed to get addendums for contract {ContractId}", contractId);
            return StatusCode(500, new { message = "Contract addendums could not be retrieved." });
        }
    }

    [HttpGet("contract-addendums/{id:int}")]
    public async Task<ActionResult<StaffContractAddendumResponse>> GetById(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        var staffId = GetStaffId();
        if (!staffId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.GetByIdAsync(staffId.Value, id, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Staff failed to get addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be retrieved." });
        }
    }

    [HttpPost("contract-addendums/{id:int}/accept")]
    public async Task<ActionResult<StaffContractAddendumResponse>> Accept(
        [FromRoute] int id, CancellationToken cancellationToken)
    {
        var staffId = GetStaffId();
        if (!staffId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.AcceptAsync(staffId.Value, id, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Staff failed to accept addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be accepted." });
        }
    }

    [HttpPost("contract-addendums/{id:int}/reject")]
    public async Task<ActionResult<StaffContractAddendumResponse>> Reject(
        [FromRoute] int id,
        [FromBody] RejectContractAddendumRequest request,
        CancellationToken cancellationToken)
    {
        var staffId = GetStaffId();
        if (!staffId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            return Ok(await service.RejectAsync(staffId.Value, id, request.Reason, cancellationToken));
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (ArgumentException ex) { return BadRequest(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Staff failed to reject addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Contract addendum could not be rejected." });
        }
    }

    [HttpGet("contract-addendums/{id:int}/pdf")]
    public async Task<IActionResult> GetPdf([FromRoute] int id, CancellationToken cancellationToken)
    {
        var staffId = GetStaffId();
        if (!staffId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            var (bytes, contentType, fileName) = await service.GetPdfFileAsync(staffId.Value, id, false, cancellationToken);
            Response.Headers.Append("Content-Disposition", $"inline; filename=\"{fileName}\"");
            return File(bytes, contentType);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Staff failed to retrieve PDF for addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Unable to retrieve addendum PDF." });
        }
    }

    [HttpGet("contract-addendums/{id:int}/pdf/download")]
    public async Task<IActionResult> DownloadPdf([FromRoute] int id, CancellationToken cancellationToken)
    {
        var staffId = GetStaffId();
        if (!staffId.HasValue) return Unauthorized(new { message = "A valid authenticated user ID is required." });
        try
        {
            var (bytes, contentType, fileName) = await service.GetPdfFileAsync(staffId.Value, id, true, cancellationToken);
            return File(bytes, contentType, fileName);
        }
        catch (UnauthorizedAccessException ex) { return StatusCode(403, new { message = ex.Message }); }
        catch (KeyNotFoundException ex) { return NotFound(new { message = ex.Message }); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Staff failed to download PDF for addendum {AddendumId}", id);
            return StatusCode(500, new { message = "Unable to download addendum PDF." });
        }
    }
}
