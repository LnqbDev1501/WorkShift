using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Admin.Request;

public class RecordPaymentRequest
{
    [Required]
    [Range(typeof(decimal), "0.01", "9999999999999999.99", ErrorMessage = "Amount must be between 0.01 and 9,999,999,999,999,999.99.")]
    public decimal Amount { get; set; }

    [Required]
    [MaxLength(50, ErrorMessage = "Payment method cannot exceed 50 characters.")]
    public string PaymentMethod { get; set; } = string.Empty;

    [MaxLength(100, ErrorMessage = "Reference number cannot exceed 100 characters.")]
    public string? ReferenceNumber { get; set; }

    [MaxLength(500, ErrorMessage = "Note cannot exceed 500 characters.")]
    public string? Note { get; set; }
}