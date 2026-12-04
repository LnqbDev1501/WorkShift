using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkShiftManagement.BLL.DTOs.Staff.Response;

namespace WorkShiftManagement.BLL.Interfaces.Staff;

public interface IStaffContractAddendumService
{
    Task<IReadOnlyList<StaffContractAddendumResponse>> GetByContractIdAsync(Guid staffUserId, int contractId, CancellationToken cancellationToken = default);
    Task<StaffContractAddendumResponse> GetByIdAsync(Guid staffUserId, int addendumId, CancellationToken cancellationToken = default);
    Task<StaffContractAddendumResponse> AcceptAsync(Guid staffUserId, int addendumId, CancellationToken cancellationToken = default);
    Task<StaffContractAddendumResponse> RejectAsync(Guid staffUserId, int addendumId, string reason, CancellationToken cancellationToken = default);
    Task<(byte[] Bytes, string ContentType, string FileName)> GetPdfFileAsync(Guid staffUserId, int addendumId, bool isDownload, CancellationToken cancellationToken = default);
}
