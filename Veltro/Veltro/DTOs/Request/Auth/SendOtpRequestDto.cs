using System.ComponentModel.DataAnnotations;

namespace Veltro.DTOs.Request.Auth;

/// <summary>Payload for requesting an OTP to be sent to an email address.</summary>
public class SendOtpRequestDto
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;
}
