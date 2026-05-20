using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Veltro.Data;
using Veltro.DTOs.Request.Appointment;
using Veltro.DTOs.Request.Customer;
using Veltro.DTOs.Response.Customer;
using Veltro.DTOs.Response.Invoice;
using Veltro.Helpers;
using Veltro.Models;
using Veltro.Services.Interfaces;

namespace Veltro.Controllers;

/// <summary>Customer self-service endpoints — profile, vehicles, appointments, part requests, and reviews.</summary>
[ApiController]
[Route("api/customers")]
[Authorize(Roles = "Customer")]
public class CustomerController : ControllerBase
{
    private readonly ICustomerService _customerService;
    private readonly IAppointmentService _appointmentService;
    private readonly AppDbContext _context;

    public CustomerController(ICustomerService customerService,
        IAppointmentService appointmentService,
        AppDbContext context)
    {
        _customerService = customerService;
        _appointmentService = appointmentService;
        _context = context;
    }

    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // ─── Profile ──────────────────────────────────────────────────────────────

    /// <summary>Returns the authenticated customer's profile.</summary>
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        return customer == null
            ? NotFound(ApiResponse<object>.Fail("Profile not found."))
            : Ok(ApiResponse<object>.Ok(customer));
    }

    /// <summary>Updates the authenticated customer's profile.</summary>
    [HttpPut("profile")]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateCustomerDto dto)
    {
        var customer = await _customerService.UpdateCustomerAsync(CurrentUserId, dto);
        return customer == null
            ? NotFound(ApiResponse<object>.Fail("Profile not found."))
            : Ok(ApiResponse<object>.Ok(customer, "Profile updated."));
    }

    // ─── Vehicles ─────────────────────────────────────────────────────────────

    /// <summary>Adds a vehicle to the authenticated customer's profile.</summary>
    [HttpPost("vehicles")]
    public async Task<IActionResult> AddVehicle([FromBody] CreateVehicleDto dto)
    {
        try
        {
            await _customerService.AddVehicleAsync(CurrentUserId, dto);
            return StatusCode(201, ApiResponse<object>.Ok(new { }, "Vehicle added."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Updates an existing vehicle on the customer's profile.</summary>
    [HttpPut("vehicles/{id:guid}")]
    public async Task<IActionResult> UpdateVehicle(Guid id, [FromBody] CreateVehicleDto dto)
    {
        try
        {
            await _customerService.UpdateVehicleAsync(id, dto);
            return Ok(ApiResponse<object>.Ok(new { }, "Vehicle updated."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Deletes a vehicle from the customer's profile.</summary>
    [HttpDelete("vehicles/{id:guid}")]
    public async Task<IActionResult> DeleteVehicle(Guid id)
    {
        try
        {
            var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
            if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

            await _customerService.DeleteVehicleAsync(id, customer.CustomerId);
            return Ok(ApiResponse<object>.Ok(new { }, "Vehicle deleted."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    // ─── Appointments ─────────────────────────────────────────────────────────

    /// <summary>Returns slot booking counts for a given date. Returns { hour: count } map.
    /// Slots at capacity (5) are considered fully booked. Sundays return empty (closed).</summary>
    [HttpGet("/api/appointments/slots")]
    public async Task<IActionResult> GetBookedSlots([FromQuery] string date)
    {
        if (!DateOnly.TryParse(date, out var parsedDate))
            return BadRequest(ApiResponse<object>.Fail("Invalid date format. Use YYYY-MM-DD."));

        // Sundays are closed — return a special response the frontend can detect
        if (parsedDate.DayOfWeek == DayOfWeek.Sunday)
            return Ok(ApiResponse<object>.Ok(new { isSunday = true, slotCounts = new Dictionary<int, int>() }));

        var slotCounts = await _appointmentService.GetSlotCountsAsync(parsedDate);
        return Ok(ApiResponse<object>.Ok(new { isSunday = false, slotCounts }));
    }

    /// <summary>Books a new service appointment.</summary>
    [HttpPost("/api/appointments")]
    public async Task<IActionResult> BookAppointment([FromBody] CreateAppointmentDto dto)
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        try
        {
            var appointment = await _appointmentService.CreateAppointmentAsync(customer.CustomerId, dto);
            return StatusCode(201, ApiResponse<object>.Ok(new { appointment.AppointmentId }, "Appointment booked."));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Returns all appointments for the authenticated customer.</summary>
    [HttpGet("/api/appointments")]
    public async Task<IActionResult> GetAppointments()
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var appointments = await _appointmentService.GetCustomerAppointmentsAsync(customer.CustomerId);
        return Ok(ApiResponse<object>.Ok(appointments));
    }

    /// <summary>Cancels an appointment by ID.</summary>
    [HttpPut("/api/appointments/{id:guid}")]
    public async Task<IActionResult> CancelAppointment(Guid id)
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var cancelled = await _appointmentService.CancelAppointmentAsync(id, customer.CustomerId);
        return cancelled
            ? Ok(ApiResponse<object>.Ok(new { }, "Appointment cancelled."))
            : NotFound(ApiResponse<object>.Fail("Appointment not found or not owned by you."));
    }

    // ─── Part Requests ────────────────────────────────────────────────────────

    /// <summary>Submits a request for an unavailable part.</summary>
    [HttpPost("/api/part-requests")]
    public async Task<IActionResult> RequestPart([FromBody] PartRequestDto dto)
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var request = new PartRequest
        {
            CustomerId = customer.CustomerId,
            PartName = dto.PartName,
            Description = dto.Description
        };
        await _context.PartRequests.AddAsync(request);
        await _context.SaveChangesAsync();
        return StatusCode(201, ApiResponse<object>.Ok(new { request.RequestId }, "Part request submitted."));
    }

    /// <summary>Returns all part requests for the authenticated customer.</summary>
    [HttpGet("/api/part-requests/my")]
    public async Task<IActionResult> GetMyPartRequests()
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var requests = await _context.PartRequests
            .Where(pr => pr.CustomerId == customer.CustomerId)
            .OrderByDescending(pr => pr.RequestedAt)
            .Select(pr => new
            {
                pr.RequestId,
                pr.PartName,
                pr.Description,
                pr.RequestedAt,
                pr.Status
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(requests));
    }

    // ─── Reviews ──────────────────────────────────────────────────────────────

    /// <summary>Submits a service review with a 1–5 star rating. Limited to one review per calendar month per customer.</summary>
    [HttpPost("/api/reviews")]
    public async Task<IActionResult> SubmitReview([FromBody] ReviewDto dto)
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        // Enforce one review per calendar month
        var now = DateTime.UtcNow;
        var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var startOfNextMonth = startOfMonth.AddMonths(1);

        var alreadyReviewedThisMonth = await _context.Reviews
            .AnyAsync(r => r.CustomerId == customer.CustomerId
                        && r.CreatedAt >= startOfMonth
                        && r.CreatedAt < startOfNextMonth);

        if (alreadyReviewedThisMonth)
            return BadRequest(ApiResponse<object>.Fail(
                "You have already submitted a review this month. You can submit another one next month."));

        var review = new Review
        {
            CustomerId = customer.CustomerId,
            Rating = dto.Rating,
            Comment = dto.Comment
        };
        await _context.Reviews.AddAsync(review);
        await _context.SaveChangesAsync();
        return StatusCode(201, ApiResponse<object>.Ok(new { review.ReviewId }, "Review submitted."));
    }

    /// <summary>Returns all reviews submitted by the authenticated customer.</summary>
    [HttpGet("/api/reviews/my")]
    public async Task<IActionResult> GetMyReviews()
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var reviews = await _context.Reviews
            .Where(r => r.CustomerId == customer.CustomerId)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.ReviewId,
                r.Rating,
                r.Comment,
                r.IsApproved,
                r.CreatedAt
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(reviews));
    }

    /// <summary>Returns all approved reviews (public endpoint).</summary>
    [HttpGet("/api/reviews")]
    [AllowAnonymous]
    public async Task<IActionResult> GetApprovedReviews()
    {
        var reviews = await _context.Reviews
            .Include(r => r.Customer)
            .ThenInclude(c => c.User)
            .Where(r => r.IsApproved)
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.ReviewId,
                r.Rating,
                r.Comment,
                r.CreatedAt,
                CustomerName = r.Customer.User.FullName
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(reviews));
    }

    // ─── AI Vehicle Health ────────────────────────────────────────────────────

    /// <summary>
    /// Returns an AI-computed health report for the specified vehicle.
    /// Scores are derived from mileage, last service date, and parts purchased.
    /// Standard service intervals used:
    ///   Brake Pads  — every 40,000 km
    ///   Engine Oil  — every 5,000 km
    ///   Air Filter  — every 20,000 km
    ///   Battery     — every 3 years (1,095 days)
    /// </summary>
    [HttpGet("vehicles/{vehicleId:guid}/health")]
    public async Task<IActionResult> GetVehicleHealth(Guid vehicleId)
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null)
            return NotFound(ApiResponse<object>.Fail("Customer not found."));

        // Verify the vehicle belongs to this customer
        var vehicle = await _context.Vehicles
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.VehicleId == vehicleId && v.CustomerId == customer.CustomerId);

        if (vehicle == null)
            return NotFound(ApiResponse<object>.Fail("Vehicle not found."));

        var mileage = vehicle.Mileage;

        // Find the most recent completed appointment for this vehicle
        var lastService = await _context.Appointments
            .AsNoTracking()
            .Where(a => a.VehicleId == vehicleId && a.Status == AppointmentStatus.Completed)
            .OrderByDescending(a => a.ScheduledDate)
            .Select(a => (DateTime?)a.ScheduledDate)
            .FirstOrDefaultAsync();

        var daysSinceService = lastService.HasValue
            ? (int)(DateTime.UtcNow - lastService.Value).TotalDays
            : 999;

        // Find the most recent purchase of each part type by keyword matching on part name
        var partPurchases = await _context.SalesInvoiceItems
            .AsNoTracking()
            .Include(i => i.SalesInvoice)
            .Include(i => i.Part)
            .Where(i => i.SalesInvoice.CustomerId == customer.CustomerId)
            .OrderByDescending(i => i.SalesInvoice.SaleDate)
            .Select(i => new { i.Part.Name, i.SalesInvoice.SaleDate })
            .ToListAsync();

        // Helper: find km since a part was last replaced
        // We use mileage modulo interval as a proxy when no purchase history exists
        int KmSinceLastReplacement(string[] keywords, int interval)
        {
            var lastPurchase = partPurchases
                .FirstOrDefault(p => keywords.Any(k => p.Name.Contains(k, StringComparison.OrdinalIgnoreCase)));

            if (lastPurchase != null)
            {
                // Estimate km driven since purchase: assume average 1,000 km/month
                var monthsSince = (DateTime.UtcNow - lastPurchase.SaleDate).TotalDays / 30.0;
                return (int)(monthsSince * 1000);
            }

            // No purchase history — use mileage modulo interval
            return mileage > 0 ? mileage % interval : interval / 2;
        }

        // ── Component calculations ────────────────────────────────────────────
        const int BRAKE_INTERVAL  = 40_000;
        const int OIL_INTERVAL    = 5_000;
        const int FILTER_INTERVAL = 20_000;
        const int BATTERY_DAYS    = 1_095; // 3 years

        var brakeKmUsed   = KmSinceLastReplacement(new[] { "brake", "pad" },   BRAKE_INTERVAL);
        var oilKmUsed     = KmSinceLastReplacement(new[] { "oil", "engine oil" }, OIL_INTERVAL);
        var filterKmUsed  = KmSinceLastReplacement(new[] { "air filter", "filter" }, FILTER_INTERVAL);

        int Pct(int used, int interval) => Math.Max(0, Math.Min(100, (int)((1.0 - (double)used / interval) * 100)));

        var brakePct  = Pct(brakeKmUsed,  BRAKE_INTERVAL);
        var oilPct    = Pct(oilKmUsed,    OIL_INTERVAL);
        var filterPct = Pct(filterKmUsed, FILTER_INTERVAL);
        var batteryPct = Math.Max(0, Math.Min(100, (int)((1.0 - (double)Math.Min(daysSinceService, BATTERY_DAYS) / BATTERY_DAYS) * 100)));

        string Urgency(int pct) => pct < 20 ? "critical" : pct < 40 ? "warning" : "good";

        string ComponentNote(string name, int pct, int kmRemaining) =>
            pct < 20 ? $"Replace in ~{kmRemaining:N0} km" :
            pct < 40 ? $"Service soon — ~{kmRemaining:N0} km remaining" :
                       $"Good — ~{kmRemaining:N0} km remaining";

        string BatteryNote(int pct) =>
            pct < 20 ? $"Check soon — {pct}% capacity" :
            pct < 50 ? $"Fair — {pct}% capacity" :
                       $"Healthy — {pct}% capacity";

        // Weighted overall score: brakes 30%, oil 30%, filter 20%, battery 20%
        var overall = (int)(brakePct * 0.30 + oilPct * 0.30 + filterPct * 0.20 + batteryPct * 0.20);

        var report = new VehicleHealthDto
        {
            VehicleId   = vehicle.VehicleId,
            VehicleName = $"{vehicle.Year} {vehicle.Make} {vehicle.Model}",
            Mileage     = mileage,
            OverallScore = overall,
            BrakePads = new ComponentHealthDto
            {
                Name          = "Brake Pads",
                HealthPercent = brakePct,
                KmRemaining   = BRAKE_INTERVAL - brakeKmUsed,
                StatusNote    = ComponentNote("Brake Pads", brakePct, BRAKE_INTERVAL - brakeKmUsed),
                Urgency       = Urgency(brakePct)
            },
            EngineOil = new ComponentHealthDto
            {
                Name          = "Engine Oil",
                HealthPercent = oilPct,
                KmRemaining   = OIL_INTERVAL - oilKmUsed,
                StatusNote    = ComponentNote("Engine Oil", oilPct, OIL_INTERVAL - oilKmUsed),
                Urgency       = Urgency(oilPct)
            },
            AirFilter = new ComponentHealthDto
            {
                Name          = "Air Filter",
                HealthPercent = filterPct,
                KmRemaining   = FILTER_INTERVAL - filterKmUsed,
                StatusNote    = ComponentNote("Air Filter", filterPct, FILTER_INTERVAL - filterKmUsed),
                Urgency       = Urgency(filterPct)
            },
            Battery = new ComponentHealthDto
            {
                Name          = "Battery",
                HealthPercent = batteryPct,
                KmRemaining   = null, // battery is time-based, not km-based
                StatusNote    = BatteryNote(batteryPct),
                Urgency       = Urgency(batteryPct)
            }
        };

        return Ok(ApiResponse<object>.Ok(report));
    }

    // ─── History ──────────────────────────────────────────────────────────────

    /// <summary>Returns a single sales invoice belonging to the authenticated customer (with line items).</summary>
    [HttpGet("invoices/{id:guid}")]
    public async Task<IActionResult> GetMyInvoice(Guid id)
    {
        var customer = await _context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.UserId == CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var invoice = await _context.SalesInvoices
            .AsNoTracking()
            .Include(i => i.Customer).ThenInclude(c => c.User)
            .Include(i => i.Staff).ThenInclude(s => s.User)
            .Include(i => i.Items).ThenInclude(item => item.Part)
            .FirstOrDefaultAsync(i => i.InvoiceId == id && i.CustomerId == customer.CustomerId);

        if (invoice == null)
            return NotFound(ApiResponse<object>.Fail("Invoice not found."));

        var dto = new SalesInvoiceResponseDto
        {
            InvoiceId = invoice.InvoiceId,
            CustomerId = invoice.CustomerId,
            CustomerName = invoice.Customer?.User?.FullName ?? "",
            CustomerEmail = invoice.Customer?.User?.Email ?? "",
            StaffId = invoice.StaffId,
            StaffName = invoice.Staff?.User?.FullName ?? "",
            TotalAmount = invoice.TotalAmount,
            DiscountApplied = invoice.DiscountApplied,
            IsPaid = invoice.IsPaid,
            PaidAt = invoice.PaidAt,
            SaleDate = invoice.SaleDate,
            Items = invoice.Items.Select(item => new InvoiceItemDto
            {
                ItemId = item.ItemId,
                PartId = item.PartId,
                PartName = item.Part?.Name ?? "",
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice
            }).ToList()
        };

        return Ok(ApiResponse<object>.Ok(dto));
    }

    /// <summary>Returns the authenticated customer's purchase history.</summary>
    [HttpGet("history/purchases")]
    public async Task<IActionResult> GetPurchaseHistory()
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var history = await _customerService.GetCustomerHistoryAsync(customer.CustomerId);
        return Ok(ApiResponse<object>.Ok(history?.Purchases));
    }

    /// <summary>Returns the authenticated customer's appointment history.</summary>
    [HttpGet("history/appointments")]
    public async Task<IActionResult> GetAppointmentHistory()
    {
        var customer = await _customerService.GetCustomerByUserIdAsync(CurrentUserId);
        if (customer == null) return NotFound(ApiResponse<object>.Fail("Customer not found."));

        var history = await _customerService.GetCustomerHistoryAsync(customer.CustomerId);
        return Ok(ApiResponse<object>.Ok(history?.Appointments));
    }
}

// ─── Inline request DTOs for simple one-off payloads ─────────────────────────

/// <summary>Payload for submitting a part request.</summary>
public class PartRequestDto
{
    [System.ComponentModel.DataAnnotations.Required]
    public string PartName { get; set; } = string.Empty;
    public string? Description { get; set; }
}

/// <summary>Payload for submitting a review.</summary>
public class ReviewDto
{
    [System.ComponentModel.DataAnnotations.Range(1, 5)]
    public int Rating { get; set; }
    public string? Comment { get; set; }
}
