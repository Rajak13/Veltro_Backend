using Veltro.DTOs.Request.Appointment;
using Veltro.Models;

namespace Veltro.Services.Interfaces;

/// <summary>Appointment management service contract.</summary>
public interface IAppointmentService
{
    Task<Appointment> CreateAppointmentAsync(Guid customerId, CreateAppointmentDto dto);
    Task<IEnumerable<Appointment>> GetCustomerAppointmentsAsync(Guid customerId);
    Task<bool> CancelAppointmentAsync(Guid appointmentId, Guid customerId);

    /// <summary>Returns the list of booked hour slots (0-23) for a given UTC date.</summary>
    Task<IEnumerable<int>> GetBookedSlotsAsync(DateOnly date);

    /// <summary>Returns a dictionary of { hour: bookingCount } for a given UTC date.</summary>
    Task<Dictionary<int, int>> GetSlotCountsAsync(DateOnly date);
}
