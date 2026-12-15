using WorkShiftManagement.BLL.DTOs.Admin.Request;
using WorkShiftManagement.BLL.DTOs.Admin.Response;

namespace WorkShiftManagement.BLL.Interfaces.Admin;

public interface IRoleTransferService
{
    Task<RoleTransferCandidatePagedResponse> GetCandidatesAsync(
        GetRoleTransferCandidatesRequest request,
        CancellationToken cancellationToken = default);

    Task<RoleTransferMetadataResponse> GetMetadataAsync(CancellationToken cancellationToken = default);

    Task<ExecuteRoleTransferResponse> TransferRoleAsync(
        Guid userId,
        ExecuteRoleTransferRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default);

    Task<ExecuteRoleTransferResponse> TransferStaffBranchAsync(
        Guid userId,
        ExecuteBranchTransferRequest request,
        Guid adminUserId,
        CancellationToken cancellationToken = default);
}
