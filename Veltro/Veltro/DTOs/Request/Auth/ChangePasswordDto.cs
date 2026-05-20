using System.ComponentModel.DataAnnotations;

namespace Veltro.DTOs.Request.Auth;

/// <summary>Payload for changing the authenticated user's password.</summary>
public class ChangePasswordDto
{
    [Required]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, MinLength(6)]
    public string NewPassword { get; set; } = string.Empty;
}
