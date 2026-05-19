using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Veltro.Data;
using Veltro.Helpers;
using Veltro.Models;
using Veltro.Services.Interfaces;

namespace Veltro.Controllers;

/// <summary>Staff/admin management of customer part requests.</summary>
[ApiController]
[Route("api/part-requests")]
[Authorize(Roles = "Admin,Staff")]
public class PartRequestController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly INotificationService _notificationService;
    private readonly IEmailService _emailService;
    private readonly ILogger<PartRequestController> _logger;

    public PartRequestController(
        AppDbContext context,
        INotificationService notificationService,
        IEmailService emailService,
        ILogger<PartRequestController> logger)
    {
        _context             = context;
        _notificationService = notificationService;
        _emailService        = emailService;
        _logger              = logger;
    }

    /// <summary>Returns all part requests with optional status filter.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? status = null)
    {
        IQueryable<PartRequest> query = _context.PartRequests
            .Include(pr => pr.Customer)
            .ThenInclude(c => c.User)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<PartRequestStatus>(status, true, out var parsed))
            query = query.Where(pr => pr.Status == parsed);

        var items = await query
            .OrderByDescending(pr => pr.RequestedAt)
            .Select(pr => new
            {
                pr.RequestId,
                pr.PartName,
                pr.Description,
                pr.Status,
                pr.StaffNote,
                pr.RequestedAt,
                CustomerName  = pr.Customer.User.FullName,
                CustomerPhone = pr.Customer.Phone,
                CustomerEmail = pr.Customer.User.Email
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(items));
    }

    /// <summary>Updates the fulfilment status of a part request and notifies the customer.</summary>
    [HttpPut("{id:guid}/status")]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdatePartRequestStatusDto dto)
    {
        if (!Enum.TryParse<PartRequestStatus>(dto.Status, true, out var newStatus))
            return BadRequest(ApiResponse<object>.Fail("Invalid status. Use Pending, Fulfilled, or Rejected."));

        var request = await _context.PartRequests
            .Include(pr => pr.Customer).ThenInclude(c => c.User)
            .FirstOrDefaultAsync(pr => pr.RequestId == id);

        if (request == null)
            return NotFound(ApiResponse<object>.Fail("Part request not found."));

        var oldStatus = request.Status;
        request.Status = newStatus;

        // Save staff note if provided
        if (!string.IsNullOrWhiteSpace(dto.StaffNote))
            request.StaffNote = dto.StaffNote.Trim();

        await _context.SaveChangesAsync();

        // Notify customer on meaningful transitions
        if (newStatus != oldStatus)
        {
            var customerUser = request.Customer.User;
            var noteClause = !string.IsNullOrWhiteSpace(request.StaffNote)
                ? $" Note from our team: {request.StaffNote}"
                : string.Empty;
            var noteHtml = !string.IsNullOrWhiteSpace(request.StaffNote)
                ? $"<p><strong>Note from our team:</strong> {System.Net.WebUtility.HtmlEncode(request.StaffNote)}</p>"
                : string.Empty;

            var (notifMsg, emailSubject, emailBody) = newStatus switch
            {
                PartRequestStatus.Fulfilled => (
                    $"Great news! Your part request for \"{request.PartName}\" has been sourced and is now available.{noteClause}",
                    $"Part Available: {request.PartName} — Veltro",
                    $@"<p>Hi {customerUser.FullName},</p>
                       <p>We have sourced the part you requested: <strong>{request.PartName}</strong>.</p>
                       <p>It is now available. Please visit us or contact the workshop to arrange collection or fitting.</p>
                       {noteHtml}
                       <p>— The Veltro Team</p>"
                ),
                PartRequestStatus.Rejected => (
                    $"Unfortunately, your part request for \"{request.PartName}\" could not be fulfilled.{noteClause}",
                    $"Part Request Update: {request.PartName} — Veltro",
                    $@"<p>Hi {customerUser.FullName},</p>
                       <p>We were unable to source the part you requested: <strong>{request.PartName}</strong>.</p>
                       {noteHtml}
                       <p>Please contact us if you would like to explore alternatives.</p>
                       <p>— The Veltro Team</p>"
                ),
                _ => (null, null, null)
            };

            if (notifMsg != null)
            {
                try
                {
                    await _notificationService.CreateNotificationAsync(
                        customerUser.Id, notifMsg, NotificationType.General);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to create in-app notification for part request {Id}", id);
                }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _emailService.SendEmailAsync(
                            customerUser.Email, customerUser.FullName, emailSubject!, emailBody!);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to send part request email to {Email}", customerUser.Email);
                    }
                });
            }
        }

        var label = newStatus switch
        {
            PartRequestStatus.Fulfilled => "fulfilled (available to order)",
            PartRequestStatus.Rejected  => "rejected (unavailable)",
            _                           => "marked as pending"
        };

        return Ok(ApiResponse<object>.Ok(new { }, $"Part request {label}."));
    }
}

public class UpdatePartRequestStatusDto
{
    public string Status { get; set; } = string.Empty;

    /// <summary>Optional note from staff to the customer (e.g. ETA, reason unavailable, alternatives).</summary>
    public string? StaffNote { get; set; }
}
