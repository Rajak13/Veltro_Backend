using Veltro.DTOs.Request.Appointment;
using Veltro.Models;
using Veltro.Repositories.Interfaces;
using Veltro.Services.Interfaces;

namespace Veltro.Services;

/// <summary>Manages customer service appointments.</summary>
public class AppointmentService : IAppointmentService
{
    // Allowed booking hours: 08:00 – 17:00 (last slot starts at 17, ends at 18)
    private const int SlotStart = 8;
    private const int SlotEnd   = 17; // inclusive last start hour

    private readonly IAppointmentRepository _appointmentRepo;
    private readonly ICustomerRepository _customerRepo;
    private readonly ILogger<AppointmentService> _logger;

    public AppointmentService(IAppointmentRepository appointmentRepo,
        ICustomerRepository customerRepo, ILogger<AppointmentService> logger)
    {
        _appointmentRepo = appointmentRepo;
        _customerRepo    = customerRepo;
        _logger          = logger;
    }

    /// <summary>Books a new appointment, enforcing 24-hour advance notice and no double-booking.</summary>
    public async Task<Appointment> CreateAppointmentAsync(Guid customerId, CreateAppointmentDto dto)
    {
        try
        {
            var nowUtc = DateTime.UtcNow;

            // Normalise to UTC for storage and comparisons
            var scheduledUtc = dto.ScheduledDate.Kind == DateTimeKind.Utc
                ? dto.ScheduledDate
                : dto.ScheduledDate.ToUniversalTime();

            // The intended hour is the hour as submitted by the client (local time)
            // We read it from the original DTO value before UTC conversion
            var intendedHour = dto.ScheduledDate.Hour;

            // Rule 1: must be booked at least 24 hours in advance
            if (scheduledUtc - nowUtc < TimeSpan.FromHours(24))
                throw new InvalidOperationException(
                    "Appointments must be booked at least 24 hours in advance.");

            // Rule 2: slot must be within operating hours (08:00–18:00 local time)
            if (intendedHour < SlotStart || intendedHour > SlotEnd)
                throw new InvalidOperationException(
                    $"Appointments can only be booked between {SlotStart}:00 and {SlotEnd + 1}:00.");

            // Rule 3: no double-booking — check by the UTC date of the scheduled slot
            var date = DateOnly.FromDateTime(scheduledUtc);
            var existing = await _appointmentRepo.GetByDateAsync(date);

            // Compare using the UTC hour stored in the DB (consistent with how we store)
            var slotTaken = existing.Any(a =>
            {
                var existingUtc = a.ScheduledDate.Kind == DateTimeKind.Utc
                    ? a.ScheduledDate
                    : DateTime.SpecifyKind(a.ScheduledDate, DateTimeKind.Utc);
                return existingUtc.Hour == scheduledUtc.Hour;
            });

            if (slotTaken)
                throw new InvalidOperationException(
                    $"The {intendedHour:D2}:00 slot on {date:MMM d} is already booked. Please choose a different time.");

            var appointment = new Appointment
            {
                CustomerId    = customerId,
                VehicleId     = dto.VehicleId,
                ScheduledDate = scheduledUtc,
                ServiceType   = dto.ServiceType,
                Notes         = dto.Notes,
                Status        = AppointmentStatus.Pending
            };

            await _appointmentRepo.AddAsync(appointment);
            await _appointmentRepo.SaveChangesAsync();
            return appointment;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create appointment for customer {Id}", customerId);
            throw;
        }
    }

    /// <summary>Returns all appointments for a specific customer.</summary>
    public async Task<IEnumerable<Appointment>> GetCustomerAppointmentsAsync(Guid customerId)
    {
        try
        {
            return await _appointmentRepo.GetByCustomerIdAsync(customerId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get appointments for customer {Id}", customerId);
            throw;
        }
    }

    /// <summary>Cancels an appointment — only the owning customer may cancel.</summary>
    public async Task<bool> CancelAppointmentAsync(Guid appointmentId, Guid customerId)
    {
        try
        {
            var appointment = await _appointmentRepo.GetByIdAsync(appointmentId);
            if (appointment == null || appointment.CustomerId != customerId)
                return false;

            appointment.Status = AppointmentStatus.Cancelled;
            _appointmentRepo.Update(appointment);
            return await _appointmentRepo.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to cancel appointment {Id}", appointmentId);
            throw;
        }
    }

    /// <summary>Returns the list of booked hour slots (0-23) for a given UTC date.</summary>
    public async Task<IEnumerable<int>> GetBookedSlotsAsync(DateOnly date)
    {
        var appointments = await _appointmentRepo.GetByDateAsync(date);
        // Return the UTC hour stored in the DB — the frontend must query using the UTC date
        return appointments
            .Select(a =>
            {
                var utc = a.ScheduledDate.Kind == DateTimeKind.Utc
                    ? a.ScheduledDate
                    : DateTime.SpecifyKind(a.ScheduledDate, DateTimeKind.Utc);
                return utc.Hour;
            })
            .Distinct();
    }
}
