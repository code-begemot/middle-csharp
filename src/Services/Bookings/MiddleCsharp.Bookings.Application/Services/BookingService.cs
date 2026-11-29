using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.DTOs;
using MiddleCsharp.Bookings.Application.Messaging;
using MiddleCsharp.Bookings.Application.Options;
using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Bookings.Domain.Exceptions;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Services;

internal sealed class BookingService : IBookingService
{
    private const int SeatsPerBooking = 1;

    private readonly IBookingRepository _bookings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingStateLock _bookingStateLock;
    private readonly IBookingEventPublisher _publisher;
    private readonly BookingOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BookingService> _logger;

    public BookingService(
        IBookingRepository bookings,
        IUnitOfWork unitOfWork,
        IBookingStateLock bookingStateLock,
        IBookingEventPublisher publisher,
        IOptions<BookingOptions> options,
        TimeProvider timeProvider,
        ILogger<BookingService> logger)
    {
        _bookings = bookings;
        _unitOfWork = unitOfWork;
        _bookingStateLock = bookingStateLock;
        _publisher = publisher;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<BookingInfo> CreateBookingAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException("EventId is required.", nameof(eventId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        await _bookingStateLock.WaitAsync(cancellationToken);

        Booking booking;

        try
        {
            var activeBookings = await _bookings.CountActiveByUserAsync(userId, cancellationToken);

            if (activeBookings >= _options.MaxActiveBookingsPerUser)
            {
                throw new ActiveBookingLimitExceededException(userId, _options.MaxActiveBookingsPerUser);
            }

            booking = Booking.CreatePending(
                eventId,
                userId,
                _timeProvider.GetUtcNow().UtcDateTime);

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
            _bookingStateLock.Release();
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
        await _bookingStateLock.WaitAsync(cancellationToken);

        try
        {
            _unitOfWork.ClearChanges();

            var booking = await _bookings.GetByIdForUpdateAsync(bookingId, cancellationToken)
                ?? throw new BookingNotFoundException(bookingId);

            EnsureAccess(booking, requestingUserId, isAdmin);

            var seatWasReserved = booking.Status == BookingStatus.Confirmed;
            var cancelledAt = _timeProvider.GetUtcNow().UtcDateTime;

            booking.Cancel(cancelledAt);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            if (seatWasReserved)
            {
                await PublishCancelledAsync(booking, cancelledAt, cancellationToken);
            }
        }
        catch
        {
            _unitOfWork.ClearChanges();
            throw;
        }
        finally
        {
            _bookingStateLock.Release();
        }
    }

    private async Task PublishCancelledAsync(
        Booking booking,
        DateTime cancelledAt,
        CancellationToken cancellationToken)
    {
        try
        {
            await _publisher.PublishCancelledAsync(
                new BookingCancelled(
                    booking.Id,
                    booking.EventId,
                    booking.UserId,
                    SeatsPerBooking,
                    cancelledAt),
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The cancellation is already committed; a publish failure must not turn
            // a successful cancellation into a 500 for the caller.
            _logger.LogError(
                exception,
                "Booking {BookingId} was cancelled but BookingCancelled was not published",
                booking.Id);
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
