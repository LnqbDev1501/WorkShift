using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Admin.Request;

public class GetRoleTransferCandidatesRequest
{
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Search { get; set; }
    public int? RoleId { get; set; }
}

public class ExecuteRoleTransferRequest
{
    [Required]
    public int TargetRoleId { get; set; }

    [Required]
    public int TargetBranchId { get; set; }

    public int? EmployeeTypeId { get; set; }
}

public class ExecuteBranchTransferRequest
{
    [Required]
    public int TargetBranchId { get; set; }

    public int? EmployeeTypeId { get; set; }
}
