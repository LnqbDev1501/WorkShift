using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkShiftManagement.BLL.DTOs.Admin.Request;
using WorkShiftManagement.BLL.DTOs.Admin.Response;
using WorkShiftManagement.BLL.Interfaces.Admin;

namespace WorkShiftServer.API.Controllers.Admin;

[ApiController]
[Authorize(Policy = "Admin")]
[Route("api/admin/role-transfers")]
public class AdminRoleTransferController : ControllerBase
{
    private readonly IRoleTransferService _roleTransferService;
    private readonly ILogger<AdminRoleTransferController> _logger;

    public AdminRoleTransferController(
        IRoleTransferService roleTransferService,
        ILogger<AdminRoleTransferController> logger)
    {
        _roleTransferService = roleTransferService;
        _logger = logger;
    }

    [HttpGet("candidates")]
    [ProducesResponseType(typeof(RoleTransferCandidatePagedResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<RoleTransferCandidatePagedResponse>> GetCandidates(
        [FromQuery] GetRoleTransferCandidatesRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _roleTransferService.GetCandidatesAsync(request, cancellationToken));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error retrieving role transfer candidates.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load role transfer candidates." });
        }
    }

    [HttpGet("metadata")]
    [ProducesResponseType(typeof(RoleTransferMetadataResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<RoleTransferMetadataResponse>> GetMetadata(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _roleTransferService.GetMetadataAsync(cancellationToken));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error retrieving role transfer metadata.");
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Could not load role transfer metadata." });
        }
    }

    [HttpPost("{userId:guid}")]
    [ProducesResponseType(typeof(ExecuteRoleTransferResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(object), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(object), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(object), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExecuteRoleTransferResponse>> TransferRole(
        Guid userId,
        [FromBody] ExecuteRoleTransferRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var adminIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            Guid.TryParse(adminIdStr, out var adminUserId);

            return Ok(await _roleTransferService.TransferRoleAsync(userId, request, adminUserId, cancellationToken));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error transferring role for user {UserId}.", userId);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Role transfer failed. Please try again later." });
        }
    }

    [HttpPost("{userId:guid}/transfer-branch")]
    [ProducesResponseType(typeof(ExecuteRoleTransferResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(object), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(object), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(object), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExecuteRoleTransferResponse>> TransferStaffBranch(
        Guid userId,
        [FromBody] ExecuteBranchTransferRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var adminIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            Guid.TryParse(adminIdStr, out var adminUserId);

            return Ok(await _roleTransferService.TransferStaffBranchAsync(userId, request, adminUserId, cancellationToken));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error transferring branch for staff {UserId}.", userId);
            return StatusCode(StatusCodes.Status500InternalServerError, new { message = "Staff branch transfer failed. Please try again later." });
        }
    }
}
