using System;
using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Manager.Request;

public class TerminateEmploymentContractRequest
{
    [Required(ErrorMessage = "A termination reason is required.")]
    [MaxLength(500, ErrorMessage = "The reason cannot exceed 500 characters.")]
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Ngày có hiệu lực chấm dứt hợp đồng. Nếu không cung cấp, mặc định là ngày hôm nay.
    /// </summary>
    public DateOnly? TerminationEffectiveDate { get; set; }

    /// <summary>
    /// Xác nhận thủ công của Manager rằng việc chấm dứt hợp đồng trước hạn tuân thủ Điều 34, 36, 122, 125 BLLĐ ngoài hệ thống.
    /// </summary>
    public bool LegalComplianceConfirmed { get; set; } = true;
}
