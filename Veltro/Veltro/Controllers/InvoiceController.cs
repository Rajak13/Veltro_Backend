using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Veltro.DTOs.Request.Invoice;
using Veltro.Helpers;
using Veltro.Services.Interfaces;

namespace Veltro.Controllers;

/// <summary>Purchase and sales invoice management.</summary>
[ApiController]
[Route("api/invoices")]
public class InvoiceController : ControllerBase
{
    private readonly IInvoiceService _invoiceService;
    private readonly ICustomerService _customerService;

    public InvoiceController(IInvoiceService invoiceService, ICustomerService customerService)
    {
        _invoiceService = invoiceService;
        _customerService = customerService;
    }

    // ─── Purchase Invoices (Admin) ────────────────────────────────────────────

    /// <summary>Creates a purchase invoice (Admin buying stock from a Vendor). Updates StockQuantity.</summary>
    [HttpPost("purchase")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreatePurchase([FromBody] CreatePurchaseInvoiceDto dto)
    {
        try
        {
            var result = await _invoiceService.CreatePurchaseInvoiceAsync(dto);
            return CreatedAtAction(nameof(GetPurchaseById), new { id = result.InvoiceId },
                ApiResponse<object>.Ok(result, "Purchase invoice created."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Returns a paginated list of all purchase invoices.</summary>
    [HttpGet("purchase")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetAllPurchase([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _invoiceService.GetAllPurchaseInvoicesAsync(page, pageSize);
        return Ok(ApiResponse<object>.Ok(result));
    }

    /// <summary>Returns a single purchase invoice by ID.</summary>
    [HttpGet("purchase/{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetPurchaseById(Guid id)
    {
        var invoice = await _invoiceService.GetPurchaseInvoiceByIdAsync(id);
        return invoice == null
            ? NotFound(ApiResponse<object>.Fail("Invoice not found."))
            : Ok(ApiResponse<object>.Ok(invoice));
    }

    // ─── Sales Invoices (Staff) ───────────────────────────────────────────────

    /// <summary>
    /// Creates a sales invoice. Reduces stock, applies 10% loyalty discount if subtotal > 5000,
    /// and triggers low-stock notifications.
    /// </summary>
    [HttpPost("sales")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> CreateSales([FromBody] CreateSalesInvoiceDto dto)
    {
        try
        {
            var staffUserId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var result = await _invoiceService.CreateSalesInvoiceAsync(dto, staffUserId);
            return CreatedAtAction(nameof(GetSalesById), new { id = result.InvoiceId },
                ApiResponse<object>.Ok(result, "Sales invoice created."));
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

    /// <summary>Returns a paginated list of all sales invoices.</summary>
    [HttpGet("sales")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> GetAllSales([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var result = await _invoiceService.GetAllSalesInvoicesAsync(page, pageSize);
        return Ok(ApiResponse<object>.Ok(result));
    }

    /// <summary>Returns a single sales invoice by ID.</summary>
    [HttpGet("sales/{id:guid}")]
    [Authorize(Roles = "Admin,Staff,Customer")]
    public async Task<IActionResult> GetSalesById(Guid id)
    {
        var invoice = await _invoiceService.GetSalesInvoiceByIdAsync(id);
        if (invoice == null)
            return NotFound(ApiResponse<object>.Fail("Invoice not found."));

        if (User.IsInRole("Customer"))
        {
            var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var customer = await _customerService.GetCustomerByUserIdAsync(userId);
            if (customer == null || invoice.CustomerId != customer.CustomerId)
                return NotFound(ApiResponse<object>.Fail("Invoice not found."));
        }

        return Ok(ApiResponse<object>.Ok(invoice));
    }

    /// <summary>Sends the sales invoice as a formatted HTML email to the customer via MailKit.</summary>
    [HttpPost("sales/{id:guid}/send-email")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> SendEmail(Guid id)
    {
        try
        {
            await _invoiceService.SendInvoiceEmailAsync(id);
            return Ok(ApiResponse<object>.Ok(new { }, "Invoice email sent."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    // ─── Credit Management (Staff) ────────────────────────────────────────────

    /// <summary>Records a partial or full payment against an unpaid invoice.</summary>
    [HttpPost("sales/{id:guid}/record-payment")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> RecordPayment(Guid id, [FromBody] RecordPaymentDto dto)
    {
        try
        {
            var (amountPaid, remaining, fullyPaid) = await _invoiceService.RecordPaymentAsync(id, dto.Amount);
            return Ok(ApiResponse<object>.Ok(new { amountPaid, remaining, fullyPaid },
                fullyPaid ? "Invoice fully paid." : $"Payment recorded. Remaining balance: Rs. {remaining:N2}."));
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

    /// <summary>Returns all unpaid sales invoices with customer details, sorted by oldest first.</summary>
    [HttpGet("sales/unpaid")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> GetUnpaidInvoices()
    {
        var invoices = await _invoiceService.GetUnpaidInvoicesAsync();
        return Ok(ApiResponse<object>.Ok(invoices));
    }

    /// <summary>Marks a sales invoice as paid and records the payment timestamp.</summary>
    [HttpPut("sales/{id:guid}/mark-paid")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> MarkAsPaid(Guid id)
    {
        try
        {
            await _invoiceService.MarkInvoicePaidAsync(id);
            return Ok(ApiResponse<object>.Ok(new { }, "Invoice marked as paid."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Manually triggers an overdue reminder email for a specific unpaid invoice.</summary>
    [HttpPost("sales/{id:guid}/send-overdue-reminder")]
    [Authorize(Roles = "Admin,Staff")]
    public async Task<IActionResult> SendOverdueReminder(Guid id)
    {
        try
        {
            await _invoiceService.SendOverdueReminderAsync(id);
            return Ok(ApiResponse<object>.Ok(new { }, "Overdue reminder sent."));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }
}

/// <summary>Payload for recording a payment against an invoice.</summary>
public class RecordPaymentDto
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.Range(0.01, double.MaxValue, ErrorMessage = "Amount must be greater than zero.")]
    public decimal Amount { get; set; }
}
