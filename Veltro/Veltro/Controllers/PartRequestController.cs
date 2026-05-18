using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Veltro.Data;
using Veltro.Helpers;
using Veltro.Models;

namespace Veltro.Controllers;

/// <summary>Staff/admin management of customer part requests.</summary>
[ApiController]
[Route("api/part-requests")]
[Authorize(Roles = "Admin,Staff")]
public class PartRequestController : ControllerBase
{
    private readonly AppDbContext _context;

    public PartRequestController(AppDbContext context) => _context = context;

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
                pr.RequestedAt,
                CustomerName = pr.Customer.User.FullName,
                CustomerPhone = pr.Customer.Phone,
                CustomerEmail = pr.Customer.User.Email
            })
            .ToListAsync();

        return Ok(ApiResponse<object>.Ok(items));
    }

    /// <summary>Updates the fulfilment status of a part request.</summary>
    [HttpPut("{id:guid}/status")]
    public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpdatePartRequestStatusDto dto)
    {
        if (!Enum.TryParse<PartRequestStatus>(dto.Status, true, out var status))
            return BadRequest(ApiResponse<object>.Fail("Invalid status. Use Pending, Fulfilled, or Rejected."));

        var request = await _context.PartRequests.FindAsync(id);
        if (request == null)
            return NotFound(ApiResponse<object>.Fail("Part request not found."));

        request.Status = status;
        await _context.SaveChangesAsync();

        var label = status switch
        {
            PartRequestStatus.Fulfilled => "fulfilled (available to order)",
            PartRequestStatus.Rejected => "rejected (unavailable)",
            _ => "marked as pending"
        };

        return Ok(ApiResponse<object>.Ok(new { }, $"Part request {label}."));
    }
}

public class UpdatePartRequestStatusDto
{
    public string Status { get; set; } = string.Empty;
}
