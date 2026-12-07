namespace WorkShiftManagement.BLL.DTOs.Admin.Response;

public class RoleTransferCandidateItemResponse
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public int CurrentRoleId { get; set; }
    public string CurrentRoleName { get; set; } = string.Empty;
    public int? CurrentBranchId { get; set; }
    public string? CurrentBranchName { get; set; }
    public int? EmployeeTypeId { get; set; }
    public string? EmployeeTypeName { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? PreviousStatus { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class RoleTransferCandidatePagedResponse
{
    public IReadOnlyList<RoleTransferCandidateItemResponse> Items { get; set; } = Array.Empty<RoleTransferCandidateItemResponse>();
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalItems { get; set; }
    public int TotalPages { get; set; }
}

public class RoleTransferMetadataResponse
{
    public IReadOnlyList<RoleResponse> Roles { get; set; } = Array.Empty<RoleResponse>();
    public IReadOnlyList<RoleTransferOptionResponse> Branches { get; set; } = Array.Empty<RoleTransferOptionResponse>();
    public IReadOnlyList<RoleTransferOptionResponse> EmployeeTypes { get; set; } = Array.Empty<RoleTransferOptionResponse>();
}

public class RoleTransferOptionResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ExecuteRoleTransferResponse
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string PreviousRoleName { get; set; } = string.Empty;
    public string NewRoleName { get; set; } = string.Empty;
    public int? PreviousBranchId { get; set; }
    public int NewBranchId { get; set; }
    public string NewStatus { get; set; } = string.Empty;
    public DateTime TransferredAt { get; set; }
}
