using Veltro.DTOs.Request.Invoice;
using Veltro.DTOs.Response.Invoice;
using Veltro.Helpers;

namespace Veltro.Services.Interfaces;

/// <summary>Invoice management service contract.</summary>
public interface IInvoiceService
{
    Task<PurchaseInvoiceResponseDto> CreatePurchaseInvoiceAsync(CreatePurchaseInvoiceDto dto);
    Task<PagedResult<PurchaseInvoiceResponseDto>> GetAllPurchaseInvoicesAsync(int page, int pageSize);
    Task<PurchaseInvoiceResponseDto?> GetPurchaseInvoiceByIdAsync(Guid id);

    Task<SalesInvoiceResponseDto> CreateSalesInvoiceAsync(CreateSalesInvoiceDto dto, Guid staffUserId);
    Task<PagedResult<SalesInvoiceResponseDto>> GetAllSalesInvoicesAsync(int page, int pageSize);
    Task<SalesInvoiceResponseDto?> GetSalesInvoiceByIdAsync(Guid id);
    Task SendInvoiceEmailAsync(Guid invoiceId);

    /// <summary>Returns all unpaid sales invoices with customer details, oldest first.</summary>
    Task<IEnumerable<SalesInvoiceResponseDto>> GetUnpaidInvoicesAsync();

    /// <summary>Records a partial or full payment against an invoice. Marks fully paid when balance reaches zero.</summary>
    Task<(decimal amountPaid, decimal remaining, bool fullyPaid)> RecordPaymentAsync(Guid invoiceId, decimal amount);

    /// <summary>Marks an invoice as paid and records the payment timestamp.</summary>
    Task MarkInvoicePaidAsync(Guid invoiceId);

    /// <summary>Sends an overdue payment reminder email for a specific invoice.</summary>
    Task SendOverdueReminderAsync(Guid invoiceId);
}
