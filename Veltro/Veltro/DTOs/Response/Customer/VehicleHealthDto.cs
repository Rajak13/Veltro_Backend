namespace Veltro.DTOs.Response.Customer;

/// <summary>
/// AI-computed vehicle health report based on mileage, service history,
/// and parts purchased. Scores are 0–100 (higher = healthier).
/// </summary>
public class VehicleHealthDto
{
    public Guid VehicleId { get; set; }
    public string VehicleName { get; set; } = string.Empty;
    public int Mileage { get; set; }

    /// <summary>Weighted overall health score (0–100).</summary>
    public int OverallScore { get; set; }

    public ComponentHealthDto BrakePads { get; set; } = new();
    public ComponentHealthDto EngineOil { get; set; } = new();
    public ComponentHealthDto AirFilter { get; set; } = new();
    public ComponentHealthDto Battery { get; set; } = new();

    /// <summary>UTC timestamp of when this report was generated.</summary>
    public DateTime GeneratedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Health status for a single vehicle component.</summary>
public class ComponentHealthDto
{
    /// <summary>Component name, e.g. "Brake Pads".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Health percentage 0–100.</summary>
    public int HealthPercent { get; set; }

    /// <summary>Estimated km remaining before service is needed. Null if unknown.</summary>
    public int? KmRemaining { get; set; }

    /// <summary>Human-readable status note shown in the UI.</summary>
    public string StatusNote { get; set; } = string.Empty;

    /// <summary>Urgency level: "good" | "warning" | "critical"</summary>
    public string Urgency { get; set; } = "good";
}
