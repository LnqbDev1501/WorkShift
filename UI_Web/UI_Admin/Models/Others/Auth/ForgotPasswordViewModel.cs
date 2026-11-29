using System.ComponentModel.DataAnnotations;

namespace UI_Admin.Models;

public sealed class ForgotPasswordViewModel
{
    private string _email = string.Empty;

    [Required, EmailAddress]
    [StringLength(254, ErrorMessage = "Email cannot exceed 254 characters.")]
    public string Email
    {
        get => _email;
        set => _email = value?.Trim() ?? string.Empty;
    }

    public bool Submitted { get; set; }
}
