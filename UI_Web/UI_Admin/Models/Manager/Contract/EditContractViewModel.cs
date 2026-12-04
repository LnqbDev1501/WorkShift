using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace UI_Admin.Models.Manager;

public class EditContractViewModel : IValidatableObject
{
    [BindNever, ValidateNever]
    public int ContractId { get; set; }

    [BindNever, ValidateNever]
    public string ContractNumber { get; set; } = string.Empty;

    [BindNever, ValidateNever]
    public string EmployeeFullName { get; set; } = string.Empty;

    [BindNever, ValidateNever]
    public string BranchName { get; set; } = string.Empty;

    [BindNever, ValidateNever]
    public string RegionName { get; set; } = string.Empty;

    [BindNever, ValidateNever]
    public decimal CurrentHourlyRate { get; set; }

    [BindNever, ValidateNever]
    public string Status { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter a start date.")]
    [DataType(DataType.Date)]
    public DateOnly? StartDate { get; set; }

    [DataType(DataType.Date)]
    public DateOnly? EndDate { get; set; }

    [Required(ErrorMessage = "Please enter a position/title.")]
    [StringLength(100, ErrorMessage = "Position cannot exceed 100 characters.")]
    public string EmployeePosition { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter maximum daily working hours.")]
    [Range(typeof(decimal), "0.25", "24", ErrorMessage = "Maximum daily working hours must be between 0.25 and 24 hours.")]
    public decimal? MaxDailyWorkingHours { get; set; }

    [Required(ErrorMessage = "Please enter maximum weekly working hours.")]
    [Range(typeof(decimal), "0.25", "168", ErrorMessage = "Maximum weekly working hours must be between 0.25 and 168 hours.")]
    public decimal? MaxWeeklyWorkingHours { get; set; }

    public string? ContractTerms { get; set; }

    [BindNever, ValidateNever]
    public IReadOnlyList<string> PositionOptions { get; set; } = [];

    [BindNever, ValidateNever]
    public string? ApplicableRuleName { get; set; }

    [BindNever, ValidateNever]
    public string? ApplicableRuleStatus { get; set; }

    [BindNever, ValidateNever]
    public DateOnly? ApplicableRuleEffectiveFrom { get; set; }

    [BindNever, ValidateNever]
    public decimal? ApplicableRuleMaxDailyHours { get; set; }

    [BindNever, ValidateNever]
    public decimal? ApplicableRuleMaxWeeklyHours { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartDate == default(DateOnly))
            yield return new("Invalid start date.", [nameof(StartDate)]);
        if (EndDate.HasValue && StartDate.HasValue && EndDate <= StartDate)
            yield return new("End date must be after start date.", [nameof(EndDate)]);
        if (string.IsNullOrWhiteSpace(EmployeePosition))
            yield return new("Please enter a position/title.", [nameof(EmployeePosition)]);
        if (MaxDailyWorkingHours.HasValue && MaxDailyWorkingHours.Value % 0.25m != 0)
            yield return new("Maximum daily working hours must be in 0.25-hour increments.", [nameof(MaxDailyWorkingHours)]);
        if (MaxWeeklyWorkingHours.HasValue && MaxWeeklyWorkingHours.Value % 0.25m != 0)
            yield return new("Maximum weekly working hours must be in 0.25-hour increments.", [nameof(MaxWeeklyWorkingHours)]);
        if (MaxDailyWorkingHours.HasValue && MaxWeeklyWorkingHours.HasValue && MaxWeeklyWorkingHours.Value < MaxDailyWorkingHours.Value)
            yield return new("Maximum weekly working hours must be greater than or equal to maximum daily working hours.", [nameof(MaxWeeklyWorkingHours)]);
    }
}
