using Veltro.DTOs.Request.Appointment;
using Veltro.Models;
using Veltro.Repositories.Interfaces;
using Veltro.Services.Interfaces;

namespace Veltro.Services;

/// <summary>Manages customer service appointments.</summary>
public class AppointmentService : IAppointmentService
{
    // Allowed booking hours: 08:00 – 17:00 (last slot starts at 17, ends at 18)
    private const int SlotStart       = 8;
    private const int SlotEnd         = 17; // inclusive last start hour
    private const int MaxSlotCapacity = 5;  // max appointments per hour slot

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

    /// <summary>Books a new appointment, enforcing 24-hour advance notice, no Sundays, and max 5 per slot.</summary>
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
            var intendedHour = dto.ScheduledDate.Hour;

            // Rule 1: must be booked at least 24 hours in advance
            if (scheduledUtc - nowUtc < TimeSpan.FromHours(24))
                throw new InvalidOperationException(
                    "Appointments must be booked at least 24 hours in advance.");

            // Rule 2: no bookings on Sundays (DayOfWeek.Sunday == 0)
            if (dto.ScheduledDate.DayOfWeek == DayOfWeek.Sunday)
                throw new InvalidOperationException(
                    "The garage is closed on Sundays. Please choose a different day.");

            // Rule 3: slot must be within operating hours (08:00–18:00 local time)
            if (intendedHour < SlotStart || intendedHour > SlotEnd)
                throw new InvalidOperationException(
                    $"Appointments can only be booked between {SlotStart}:00 and {SlotEnd + 1}:00.");

            // Rule 4: max 5 appointments per slot
            var date = DateOnly.FromDateTime(scheduledUtc);
            var existing = await _appointmentRepo.GetByDateAsync(date);
            var slotCount = existing.Count(a =>
            {
                var existingUtc = a.ScheduledDate.Kind == DateTimeKind.Utc
                    ? a.ScheduledDate
                    : DateTime.SpecifyKind(a.ScheduledDate, DateTimeKind.Utc);
                return existingUtc.Hour == scheduledUtc.Hour;
            });

            if (slotCount >= MaxSlotCapacity)
                throw new InvalidOperationException(
                    $"The {intendedHour:D2}:00 slot on {date:MMM d} is fully booked (max {MaxSlotCapacity}). Please choose a different time.");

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

    /// <summary>Returns a dictionary of hour → booking count for a given UTC date.</summary>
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

    /// <summary>Returns a dictionary of { hour: bookingCount } for a given UTC date.</summary>
    public async Task<Dictionary<int, int>> GetSlotCountsAsync(DateOnly date)
    {
        var appointments = await _appointmentRepo.GetByDateAsync(date);
        return appointments
            .GroupBy(a =>
            {
                var utc = a.ScheduledDate.Kind == DateTimeKind.Utc
                    ? a.ScheduledDate
                    : DateTime.SpecifyKind(a.ScheduledDate, DateTimeKind.Utc);
                return utc.Hour;
            })
            .ToDictionary(g => g.Key, g => g.Count());
    }
}
