using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.BLL.DTOs.Manager.Request;
using WorkShiftManagement.BLL.DTOs.Manager.Response;

namespace WorkShiftManagement.BLL.Interfaces.Manager;

public interface IManagerContractAddendumService
{
    Task<IReadOnlyList<ManagerContractAddendumResponse>> GetByContractIdAsync(Guid managerId, int contractId, CancellationToken cancellationToken = default);
    Task<ManagerContractAddendumResponse> GetByIdAsync(Guid managerId, int addendumId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RegionalWageOptionResponse>> GetRegionalWageOptionsAsync(Guid managerId, CancellationToken cancellationToken = default);
    Task<MinimumWageAddendumPreviewResponse> PreviewMinimumWageAdjustmentAsync(Guid managerId, int contractId, int regionalMinimumWageId, DateOnly? effectiveFrom = null, CancellationToken cancellationToken = default);

    Task<ManagerContractAddendumResponse> CreateDraftAsync(Guid managerId, int contractId, CreateContractAddendumRequest request, CancellationToken cancellationToken = default);
    Task<ManagerContractAddendumResponse> UpdateDraftAsync(Guid managerId, int addendumId, UpdateContractAddendumRequest request, CancellationToken cancellationToken = default);
    Task<ManagerContractAddendumResponse> SendToStaffAsync(Guid managerId, int addendumId, CancellationToken cancellationToken = default);
    Task<ManagerContractAddendumResponse> ApproveAsync(Guid managerId, int addendumId, CancellationToken cancellationToken = default);
    Task<ManagerContractAddendumResponse> ReturnToDraftAsync(Guid managerId, int addendumId, string? reason = null, CancellationToken cancellationToken = default);
    Task<ManagerContractAddendumResponse> CancelAsync(Guid managerId, int addendumId, CancelContractAddendumRequest request, CancellationToken cancellationToken = default);
    Task<(byte[] Bytes, string ContentType, string FileName)> GetPdfFileAsync(Guid managerId, int addendumId, bool isDownload, CancellationToken cancellationToken = default);
    Task<int> ActivateDueAddendumsAsync(CancellationToken cancellationToken = default);

    Task<BulkAddendumOperationResponse> BulkCreateDraftsAsync(Guid managerId, BulkCreateContractAddendumsRequest request, CancellationToken cancellationToken = default);
    Task<BulkAddendumOperationResponse> BulkSendToStaffAsync(Guid managerId, BulkAddendumActionRequest request, CancellationToken cancellationToken = default);
    Task<BulkAddendumOperationResponse> BulkApproveAsync(Guid managerId, BulkAddendumActionRequest request, CancellationToken cancellationToken = default);
}
