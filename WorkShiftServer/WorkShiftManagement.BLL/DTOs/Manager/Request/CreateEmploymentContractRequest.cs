using System;
using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Manager.Request;

public class CreateEmploymentContractRequest
{
    public Guid StaffUserId { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    [Required, StringLength(100)]
    public string EmployeePosition { get; set; } = string.Empty;
    public string? ContractTerms { get; set; }
    public string? ContractType { get; set; } = "NEW";
    public int? ReplacesContractId { get; set; }
    public decimal? HourlyRate { get; set; }
    [Required(ErrorMessage = "Maximum Daily Working Hours is required.")]
    public decimal? MaxDailyWorkingHours { get; set; }
    [Required(ErrorMessage = "Maximum Weekly Working Hours is required.")]
    public decimal? MaxWeeklyWorkingHours { get; set; }
}
