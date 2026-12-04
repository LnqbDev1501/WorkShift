using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Staff.Request;

public class RejectContractAddendumRequest
{
    [Required, StringLength(1000)]
    public string Reason { get; set; } = string.Empty;
}
