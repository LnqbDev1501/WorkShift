using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WorkShiftManagement.BLL.DTOs.Manager.EmployeeAdjustments;
using WorkShiftManagement.BLL.Interfaces.Manager;
namespace WorkShiftServer.API.Controllers.Manager;

[Route("api/employee-compensations")]
[Route("api/employee-penalties")]
public sealed class EmployeePenaltiesController(IEmployeeAdjustmentService service, ILogger<EmployeePenaltiesController> logger)
    : EmployeeAdjustmentControllerBase(service, logger)
{
    protected override string AdjustmentType => "PENALTY";

    [HttpGet("{id:int}/revisions")]
    [ProducesResponseType(typeof(CompensationRevisionHistoryResponse), StatusCodes.Status200OK)]
    public Task<IActionResult> Revisions(int id, CancellationToken ct)
        => Execute(async actor => Ok(await AdjustmentService.GetRevisionsAsync(actor, id, ct)));

    [HttpPost("{id:int}/adjustments"), Authorize(Roles = "MANAGER")]
    [ProducesResponseType(typeof(EmployeeAdjustmentResponse), StatusCodes.Status201Created)]
    public Task<IActionResult> RequestAdjustment(int id, [FromBody] RequestCompensationAdjustmentRequest request, CancellationToken ct)
        => Execute(async actor =>
        {
            var result = await AdjustmentService.RequestAdjustmentAsync(actor, id, request, ct);
            return CreatedAtAction(nameof(Detail), new { id = result.RewardCompensationId }, result);
        });
}
