using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Veltro.Data;
using Veltro.DTOs.Request.Customer;
using Veltro.Helpers;
using Veltro.Models;
using Veltro.Services.Interfaces;

namespace Veltro.Controllers;

/// <summary>Staff endpoints for customer management, part requests, and appointment management.</summary>
[ApiController]
[Route("api/staff")]
[Authorize(Roles = "Admin,Staff")]
public class StaffController : ControllerBase
{
    private readonly ICustomerService _customerService;
    private readonly INotificationService _notificationService;
    private readonly IEmailService _emailService;
    private readonly AppDbContext _context;
    private readonly ILogger<StaffController> _logger;

    public StaffController(
        ICustomerService customerService,
        INotificationService notificationService,
        IEmailService emailService,
        AppDbContext context,
        ILogger<StaffController> logger)
    {
        _customerService     = customerService;
        _notificationService = notificationService;
        _emailService        = emailService;
        _context             = context;
        _logger              = logger;
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // ─── Customers ────────────────────────────────────────────────────────────

    /// <summary>Registers a new customer with an optional vehicle.</summary>
    [HttpPost("customers")]
    public async Task<IActionResult> CreateCustomer([FromBody] CreateCustomerDto dto)
    {
        try
        {
            var result = await _customerService.CreateCustomerAsync(dto);
            return StatusCode(201, ApiResponse<object>.Ok(result, "Customer registered."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Returns a paginated list of customers with optional name/phone search.</summary>
    [HttpGet("customers")]
    public async Task<IActionResult> GetCustomers(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null)
    {
        var result = await _customerService.SearchCustomersAsync(search ?? "", "name", page, pageSize);
        return Ok(ApiResponse<object>.Ok(result));
    }

    /// <summary>Returns a customer's profile and vehicle information.</summary>
    [HttpGet("customers/{id:guid}")]
    public async Task<IActionResult> GetCustomer(Guid id)
    {
        var customer = await _customerService.GetCustomerByIdAsync(id);
        return customer == null
            ? NotFound(ApiResponse<object>.Fail("Customer not found."))
            : Ok(ApiResponse<object>.Ok(customer));
    }

    /// <summary>Returns a customer's full purchase and service history.</summary>
    [HttpGet("customers/{id:guid}/history")]
    public async Task<IActionResult> GetCustomerHistory(Guid id)
    {
        var history = await _customerService.GetCustomerHistoryAsync(id);
        return history == null
            ? NotFound(ApiResponse<object>.Fail("Customer not found."))
            : Ok(ApiResponse<object>.Ok(history));
    }

    /// <summary>Searches customers by name, phone, ID, or vehicle registration number.</summary>
    [HttpGet("customers/search")]
    public async Task<IActionResult> SearchCustomers(
        [FromQuery] string q,
        [FromQuery] string type = "name",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        var result = await _customerService.SearchCustomersAsync(q, type, page, pageSize);
        return Ok(ApiResponse<object>.Ok(result));
    }

    // ─── Appointments ─────────────────────────────────────────────────────────

    /// <summary>Returns all appointments, optionally filtered by status.</summary>
    [HttpGet("/api/staff/appointments")]
    public async Task<IActionResult> GetAllAppointments([FromQuery] string? status = null)
    {
        var query = _context.Appointments
            .Include(a => a.Customer).ThenInclude(c => c.User)
            .Include(a => a.Vehicle)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<AppointmentStatus>(status, ignoreCase: true, out var parsed))
        {
            query = query.Where(a => a.Status == parsed);
        }

        var results = await query
            .OrderByDescending(a => a.ScheduledDate)
            .Select(a => new
            {
                a.AppointmentId,
                a.ScheduledDate,
                a.ServiceType,
                a.Notes,
                Status        = a.Status.ToString(),
                CustomerName  = a.Customer.User.FullName,
                CustomerPhone = a.Customer.Phone,
                CustomerEmail = a.Customer.User.Email,
                Vehicle       = a.Vehicle.Year + " " + a.Vehicle.Make + " " + a.Vehicle.Model,
                VehicleReg    = a.Vehicle.RegistrationNumber,
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(results));
    }

    /// <summary>Updates the status of an appointment and notifies the customer via in-app notification and email.</summary>
    [HttpPut("/api/staff/appointments/{id:guid}/status")]
    public async Task<IActionResult> UpdateAppointmentStatus(Guid id, [FromBody] UpdateAppointmentStatusDto dto)
    {
        var appointment = await _context.Appointments
            .Include(a => a.Customer).ThenInclude(c => c.User)
            .Include(a => a.Vehicle)
            .FirstOrDefaultAsync(a => a.AppointmentId == id);

        if (appointment == null)
            return NotFound(ApiResponse<object>.Fail("Appointment not found."));

        if (!Enum.TryParse<AppointmentStatus>(dto.Status, ignoreCase: true, out var newStatus))
            return BadRequest(ApiResponse<object>.Fail(
                $"Invalid status '{dto.Status}'. Valid values: Pending, Confirmed, Completed, Cancelled."));

        var oldStatus = appointment.Status;
        appointment.Status = newStatus;
        await _context.SaveChangesAsync();

        // Only notify on meaningful transitions
        if (newStatus != oldStatus)
        {
            var customer     = appointment.Customer;
            var customerUser = customer.User;
            var vehicle      = appointment.Vehicle;
            var vehicleLabel = $"{vehicle.Year} {vehicle.Make} {vehicle.Model}";
            var dateLabel    = appointment.ScheduledDate.ToString("ddd, MMM d 'at' h:mm tt");
            var serviceLabel = appointment.ServiceType ?? "Service";

            var (notifMsg, emailSubject, emailBody) = newStatus switch
            {
                AppointmentStatus.Confirmed => (
                    $"Your {serviceLabel} appointment on {dateLabel} has been confirmed.",
                    "Appointment Confirmed — Veltro",
                    $@"<p>Hi {customerUser.FullName},</p>
                       <p>Your <strong>{serviceLabel}</strong> appointment for your <strong>{vehicleLabel}</strong>
                       on <strong>{dateLabel}</strong> has been <strong style='color:#16a34a'>confirmed</strong>.</p>
                       <p>Please arrive 5 minutes early. If you need to reschedule, log in to your Veltro account.</p>
                       <p>— The Veltro Team</p>"
                ),
                AppointmentStatus.Completed => (
                    $"Your {serviceLabel} appointment on {dateLabel} has been completed. Thank you!",
                    "Service Completed — Veltro",
                    $@"<p>Hi {customerUser.FullName},</p>
                       <p>Your <strong>{serviceLabel}</strong> for your <strong>{vehicleLabel}</strong>
                       has been <strong style='color:#16a34a'>completed</strong>.</p>
                       <p>We hope everything went smoothly. You can leave a review from your Veltro dashboard.</p>
                       <p>— The Veltro Team</p>"
                ),
                AppointmentStatus.Cancelled => (
                    $"Your {serviceLabel} appointment on {dateLabel} has been cancelled.",
                    "Appointment Cancelled — Veltro",
                    $@"<p>Hi {customerUser.FullName},</p>
                       <p>Your <strong>{serviceLabel}</strong> appointment for your <strong>{vehicleLabel}</strong>
                       on <strong>{dateLabel}</strong> has been <strong style='color:#dc2626'>cancelled</strong>.</p>
                       <p>If this was unexpected, please contact us or book a new appointment.</p>
                       <p>— The Veltro Team</p>"
                ),
                _ => (null, null, null)
            };

            if (notifMsg != null)
            {
                // In-app notification
                try
                {
                    await _notificationService.CreateNotificationAsync(
                        customerUser.Id, notifMsg, NotificationType.General);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to create in-app notification for appointment {Id}", id);
                }

                // Email notification (non-blocking — don't fail the request if email fails)
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await _emailService.SendEmailAsync(
                            customerUser.Email, customerUser.FullName, emailSubject!, emailBody!);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to send appointment email to {Email}", customerUser.Email);
                    }
                });
            }
        }

        return Ok(ApiResponse<object>.Ok(new { }, $"Appointment marked as {newStatus}."));
    }
}

// ─── Inline DTOs ──────────────────────────────────────────────────────────────

public class UpdateAppointmentStatusDto
{
    [System.ComponentModel.DataAnnotations.Required]
    public string Status { get; set; } = string.Empty;
}
