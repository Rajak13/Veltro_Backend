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
    private readonly AppDbContext _context;

    public StaffController(ICustomerService customerService, AppDbContext context)
    {
        _customerService = customerService;
        _context = context;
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

    // ─── Part Requests ────────────────────────────────────────────────────────

    /// <summary>Returns all part requests, optionally filtered by status.</summary>
    [HttpGet("/api/part-requests")]
    public async Task<IActionResult> GetAllPartRequests([FromQuery] string? status = null)
    {
        var query = _context.PartRequests
            .Include(pr => pr.Customer)
            .ThenInclude(c => c.User)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (Enum.TryParse<PartRequestStatus>(status, ignoreCase: true, out var parsed))
                query = query.Where(pr => pr.Status == parsed);
        }

        var results = await query
            .OrderByDescending(pr => pr.RequestedAt)
            .Select(pr => new
            {
                pr.RequestId,
                pr.PartName,
                pr.Description,
                pr.RequestedAt,
                Status = pr.Status.ToString(),
                CustomerName  = pr.Customer.User.FullName,
                CustomerPhone = pr.Customer.Phone,
                CustomerEmail = pr.Customer.User.Email,
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(results));
    }

    /// <summary>Updates the status of a part request (Pending → Fulfilled / Rejected).</summary>
    [HttpPut("/api/part-requests/{id:guid}/status")]
    public async Task<IActionResult> UpdatePartRequestStatus(Guid id, [FromBody] UpdatePartRequestStatusDto dto)
    {
        var request = await _context.PartRequests.FindAsync(id);
        if (request == null)
            return NotFound(ApiResponse<object>.Fail("Part request not found."));

        if (!Enum.TryParse<PartRequestStatus>(dto.Status, ignoreCase: true, out var newStatus))
            return BadRequest(ApiResponse<object>.Fail($"Invalid status '{dto.Status}'. Valid values: Pending, Fulfilled, Rejected."));

        request.Status = newStatus;
        await _context.SaveChangesAsync();
        return Ok(ApiResponse<object>.Ok(new { }, $"Request marked as {newStatus}."));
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

    /// <summary>Updates the status of an appointment (Confirmed, Completed, Cancelled).</summary>
    [HttpPut("/api/staff/appointments/{id:guid}/status")]
    public async Task<IActionResult> UpdateAppointmentStatus(Guid id, [FromBody] UpdateAppointmentStatusDto dto)
    {
        var appointment = await _context.Appointments.FindAsync(id);
        if (appointment == null)
            return NotFound(ApiResponse<object>.Fail("Appointment not found."));

        if (!Enum.TryParse<AppointmentStatus>(dto.Status, ignoreCase: true, out var newStatus))
            return BadRequest(ApiResponse<object>.Fail($"Invalid status '{dto.Status}'. Valid values: Pending, Confirmed, Completed, Cancelled."));

        appointment.Status = newStatus;
        await _context.SaveChangesAsync();
        return Ok(ApiResponse<object>.Ok(new { }, $"Appointment marked as {newStatus}."));
    }
}

// ─── Inline DTOs ──────────────────────────────────────────────────────────────

public class UpdatePartRequestStatusDto
{
    [System.ComponentModel.DataAnnotations.Required]
    public string Status { get; set; } = string.Empty;
}

public class UpdateAppointmentStatusDto
{
    [System.ComponentModel.DataAnnotations.Required]
    public string Status { get; set; } = string.Empty;
}
