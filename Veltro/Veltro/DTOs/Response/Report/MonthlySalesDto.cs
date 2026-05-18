namespace Veltro.DTOs.Response.Report;

/// <summary>Revenue and expenses for a single month (dashboard chart).</summary>
public class MonthlySalesDto
{
    public string Month { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public decimal Expenses { get; set; }
}
