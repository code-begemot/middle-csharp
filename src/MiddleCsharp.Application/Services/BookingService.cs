using Microsoft.Extensions.Options;
using MiddleCsharp.Application.Abstractions.Persistence;
using MiddleCsharp.Application.Concurrency;
using MiddleCsharp.Application.DTOs;
using MiddleCsharp.Application.Options;
using MiddleCsharp.Domain.Entities;
using MiddleCsharp.Domain.Enums;
using MiddleCsharp.Domain.Exceptions;

namespace MiddleCsharp.Application.Services;

internal sealed class BookingService : IBookingService
{
    private readonly IEventRepository _events;
    private readonly IBookingRepository _bookings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISeatReservationLock _seatReservationLock;
    private readonly BookingOptions _options;
    private readonly TimeProvider _timeProvider;

    public BookingService(
        IEventRepository events,
        IBookingRepository bookings,
        IUnitOfWork unitOfWork,
        ISeatReservationLock seatReservationLock,
        IOptions<BookingOptions> options,
        TimeProvider timeProvider)
    {
        _events = events;
        _bookings = bookings;
        _unitOfWork = unitOfWork;
        _seatReservationLock = seatReservationLock;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public async Task<BookingInfo> CreateBookingAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        await _seatReservationLock.WaitAsync(cancellationToken);

        Booking booking;

        try
        {
            var evt = await _events.GetByIdForUpdateAsync(eventId, cancellationToken)
                ?? throw new EventNotFoundException(eventId);

            // StartAt is a UTC wall-clock value (see Event), so compare it with UTC now.
            var now = _timeProvider.GetUtcNow().UtcDateTime;

            if (evt.StartAt <= now)
            {
                throw new EventAlreadyStartedException(evt.Id, evt.StartAt);
            }

            var activeBookings = await _bookings.CountActiveByUserAsync(userId, cancellationToken);

            if (activeBookings >= _options.MaxActiveBookingsPerUser)
            {
                throw new ActiveBookingLimitExceededException(userId, _options.MaxActiveBookingsPerUser);
            }

            if (!evt.TryReserveSeats())
            {
                throw new NoAvailableSeatsException();
            }

            booking = Booking.CreatePending(eventId, userId, now);

            await _bookings.AddAsync(booking, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _unitOfWork.ClearChanges();
            throw;
        }
        finally
        {
            _seatReservationLock.Release();
        }

        return booking.ToInfo();
    }

    public async Task<BookingInfo> GetBookingByIdAsync(
        Guid bookingId,
        Guid requestingUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        var booking = await _bookings.GetByIdAsync(bookingId, cancellationToken)
            ?? throw new BookingNotFoundException(bookingId);

        EnsureAccess(booking, requestingUserId, isAdmin);

        return booking.ToInfo();
    }

    public async Task CancelBookingAsync(
        Guid bookingId,
        Guid requestingUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        await _seatReservationLock.WaitAsync(cancellationToken);

        try
        {
            _unitOfWork.ClearChanges();

            var booking = await _bookings.GetByIdWithEventForUpdateAsync(bookingId, cancellationToken)
                ?? throw new BookingNotFoundException(bookingId);

            EnsureAccess(booking, requestingUserId, isAdmin);

            var seatWasReserved = booking.Status is BookingStatus.Pending or BookingStatus.Confirmed;

            booking.Cancel(_timeProvider.GetUtcNow().UtcDateTime);

            if (seatWasReserved)
            {
                booking.Event.ReleaseSeats();
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _unitOfWork.ClearChanges();
            throw;
        }
        finally
        {
            _seatReservationLock.Release();
        }
    }

    private static void EnsureAccess(Booking booking, Guid requestingUserId, bool isAdmin)
    {
        if (!isAdmin && booking.UserId != requestingUserId)
        {
            throw new BookingAccessDeniedException(booking.Id);
        }
    }
}
