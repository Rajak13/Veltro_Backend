namespace Veltro.Services.Interfaces;

/// <summary>
/// Manages one-time password (OTP) generation, storage, and verification
/// for email-based identity confirmation during customer self-registration.
/// </summary>
public interface IOtpService
{
    /// <summary>
    /// Generates a 6-digit OTP for the given email, stores it with a 10-minute
    /// expiry, and sends it to the user via email.
    /// </summary>
    Task SendOtpAsync(string email);

    /// <summary>
    /// Returns true if the supplied OTP matches the stored value for the email
    /// and has not yet expired. Consuming the OTP removes it from the store.
    /// </summary>
    bool VerifyOtp(string email, string otp);
}
