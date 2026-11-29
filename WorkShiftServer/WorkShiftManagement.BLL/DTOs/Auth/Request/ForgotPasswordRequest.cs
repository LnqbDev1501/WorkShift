using System.ComponentModel.DataAnnotations;

namespace WorkShiftManagement.BLL.DTOs.Auth.Request;

public sealed class ForgotPasswordRequest
{
    private string _email = string.Empty;

    [Required, EmailAddress]
    [StringLength(254, ErrorMessage = "Email cannot exceed 254 characters.")]
    public string Email
    {
        get => _email;
        set => _email = value?.Trim() ?? string.Empty;
    }
}
