using System.ComponentModel.DataAnnotations;

namespace Veltro.DTOs.Request.Invoice;

/// <summary>Payload for creating a sales invoice (Staff selling to Customer).</summary>
public class CreateSalesInvoiceDto
{
    [Required]
    public Guid CustomerId { get; set; }

    [Required, MinLength(1)]
    public List<SalesInvoiceItemDto> Items { get; set; } = new();

    /// <summary>True = Paid immediately; False = Credit (unpaid).</summary>
    public bool IsPaid { get; set; } = false;

    /// <summary>Optional override for the sale date. Defaults to now if not provided.</summary>
    public DateTime? SaleDate { get; set; }
}

/// <summary>Single line item within a sales invoice.</summary>
public class SalesInvoiceItemDto
{
    [Required]
    public Guid PartId { get; set; }

    [Required, Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}
