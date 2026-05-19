using System.Collections.Concurrent;
using Veltro.Services.Interfaces;

namespace Veltro.Services;

/// <summary>
/// In-memory OTP store with 10-minute expiry.
/// Registered as Singleton so the dictionary persists across all requests.
/// IEmailService is Scoped, so it is resolved via IServiceScopeFactory per send
/// to avoid the "cannot consume scoped service from singleton" DI error.
/// </summary>
public class OtpService : IOtpService
{
    // key = normalised email, value = (code, expiresAt)
    private static readonly ConcurrentDictionary<string, (string Code, DateTime ExpiresAt)> _store = new();

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OtpService> _logger;

    public OtpService(IServiceScopeFactory scopeFactory, ILogger<OtpService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task SendOtpAsync(string email)
    {
        var key = email.ToLowerInvariant();

        var otp = Random.Shared.Next(100_000, 999_999).ToString();
        var expiresAt = DateTime.UtcNow.AddMinutes(10);

        _store[key] = (otp, expiresAt);
        _logger.LogInformation("OTP generated for {Email}, expires at {ExpiresAt}", email, expiresAt);

        var html = $"""
            <div style="font-family:Inter,sans-serif;max-width:480px;margin:0 auto;padding:32px;background:#fafafa;border-radius:12px;border:1px solid #e4e4e7">
              <div style="text-align:center;margin-bottom:24px">
                <div style="display:inline-block;width:32px;height:32px;background:#f97316;border-radius:8px;line-height:32px">
                  <span style="color:#fff;font-size:16px;font-weight:700">V</span>
                </div>
                <span style="font-size:18px;font-weight:600;color:#18181b;vertical-align:middle;margin-left:8px">Veltro</span>
              </div>
              <h2 style="font-size:20px;font-weight:600;color:#18181b;margin:0 0 8px">Verify your email</h2>
              <p style="font-size:14px;color:#71717a;margin:0 0 24px">
                Use the code below to complete your registration. It expires in <strong>10 minutes</strong>.
              </p>
              <div style="background:#fff;border:2px dashed #f97316;border-radius:12px;padding:24px;text-align:center;margin-bottom:24px">
                <span style="font-size:36px;font-weight:700;letter-spacing:12px;color:#18181b">{otp}</span>
              </div>
              <p style="font-size:12px;color:#a1a1aa;margin:0">
                If you did not request this, you can safely ignore this email.
              </p>
            </div>
            """;

        // Create a short-lived scope to resolve the Scoped IEmailService
        using var scope = _scopeFactory.CreateScope();
        var emailService = scope.ServiceProvider.GetRequiredService<IEmailService>();
        await emailService.SendEmailAsync(email, email, "Your Veltro verification code", html);
    }

    /// <inheritdoc/>
    public bool VerifyOtp(string email, string otp)
    {
        var key = email.ToLowerInvariant();

        if (!_store.TryGetValue(key, out var entry))
            return false;

        if (DateTime.UtcNow > entry.ExpiresAt)
        {
            _store.TryRemove(key, out _);
            return false;
        }

        if (entry.Code != otp.Trim())
            return false;

        // Consume — one-time use only
        _store.TryRemove(key, out _);
        return true;
    }
}
