using System.ComponentModel.DataAnnotations;

namespace UI_Admin.Models.Admin.RoleTransfer;

public class RoleTransferCandidateItemViewModel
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

public class RoleTransferOptionViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class RoleTransferRoleOptionViewModel
{
    public int RoleId { get; set; }
    public string RoleName { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class RoleTransferIndexViewModel
{
    public string? Search { get; set; }
    public int? RoleId { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalItems { get; set; }
    public int TotalPages { get; set; }

    public IReadOnlyList<RoleTransferCandidateItemViewModel> Items { get; set; } = Array.Empty<RoleTransferCandidateItemViewModel>();
    public IReadOnlyList<RoleTransferRoleOptionViewModel> Roles { get; set; } = Array.Empty<RoleTransferRoleOptionViewModel>();
    public IReadOnlyList<RoleTransferOptionViewModel> Branches { get; set; } = Array.Empty<RoleTransferOptionViewModel>();
    public IReadOnlyList<RoleTransferOptionViewModel> EmployeeTypes { get; set; } = Array.Empty<RoleTransferOptionViewModel>();
}

public class ExecuteRoleTransferFormModel
{
    [Required]
    public Guid UserId { get; set; }

    [Required]
    public int TargetRoleId { get; set; }

    [Required]
    public int TargetBranchId { get; set; }

    public int? EmployeeTypeId { get; set; }
}

public class ExecuteBranchTransferFormModel
{
    [Required]
    public Guid UserId { get; set; }

    [Required]
    public int TargetBranchId { get; set; }

    [Required]
    public int EmployeeTypeId { get; set; }
}
