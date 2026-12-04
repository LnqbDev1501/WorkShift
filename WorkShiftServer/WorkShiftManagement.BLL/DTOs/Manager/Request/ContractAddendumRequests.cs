using System;
using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Manager.Request;

public class CreateContractAddendumRequest
{
    [Required, StringLength(40)]
    public string AddendumType { get; set; } = string.Empty;

    public int? PreviousAddendumId { get; set; }

    public int? RegionalMinimumWageId { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    [Required, StringLength(2000)]
    public string Reason { get; set; } = string.Empty;

    public string? Terms { get; set; }
}

public class UpdateContractAddendumRequest
{
    public int? PreviousAddendumId { get; set; }

    public int? RegionalMinimumWageId { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    [Required, StringLength(2000)]
    public string Reason { get; set; } = string.Empty;

    public string? Terms { get; set; }
}

public class CancelContractAddendumRequest
{
    [Required, StringLength(1000)]
    public string Reason { get; set; } = string.Empty;
}

public class ReturnContractAddendumToDraftRequest
{
    [StringLength(500)]
    public string? Reason { get; set; }
}

public class BulkCreateContractAddendumsRequest
{
    [Range(1, int.MaxValue)]
    public int RegionalMinimumWageId { get; set; }

    [Required, MinLength(1)]
    public List<int> ContractIds { get; set; } = [];

    public DateOnly? EffectiveFrom { get; set; }

    [Required, StringLength(2000)]
    public string Reason { get; set; } = string.Empty;

    public string? Terms { get; set; }
}

public class BulkAddendumActionRequest
{
    [Required, MinLength(1)]
    public List<int> AddendumIds { get; set; } = [];
}
