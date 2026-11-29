using System.Text.Json;
using Microsoft.Extensions.Options;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Application.DTOs;
using MiddleCsharp.Bookings.Application.Options;
using MiddleCsharp.Bookings.Domain.Entities;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Bookings.Domain.Exceptions;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Services;

internal sealed class BookingService : IBookingService
{
    private readonly IBookingRepository _bookings;
    private readonly IOutboxRepository _outbox;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingStateLock _bookingStateLock;
    private readonly BookingOptions _options;
    private readonly TimeProvider _timeProvider;

    public BookingService(
        IBookingRepository bookings,
        IOutboxRepository outbox,
        IUnitOfWork unitOfWork,
        IBookingStateLock bookingStateLock,
        IOptions<BookingOptions> options,
        TimeProvider timeProvider)
    {
        _bookings = bookings;
        _outbox = outbox;
        _unitOfWork = unitOfWork;
        _bookingStateLock = bookingStateLock;
        _options = options.Value;
        _timeProvider = timeProvider;
    }

    public async Task<BookingInfo> CreateBookingAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
        {
            throw new BookingValidationException("EventId is required.");
        }

        if (userId == Guid.Empty)
        {
            throw new BookingValidationException("UserId is required.");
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

            if (seatWasReserved)
            {
                var message = new BookingCancelled(
                    booking.Id,
                    booking.EventId,
                    booking.UserId,
                    Booking.SeatsPerBooking,
                    cancelledAt);

                await _outbox.AddAsync(
                    OutboxMessage.Create(
                        KafkaTopics.BookingCancelled,
                        booking.EventId.ToString(),
                        JsonSerializer.Serialize(message, KafkaJson.Options),
                        cancelledAt),
                    cancellationToken);
            }

            // The cancellation and its event are committed by one transaction. The
            // outbox publisher delivers the message afterwards, outside the lock.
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
    }

    private static void EnsureAccess(Booking booking, Guid requestingUserId, bool isAdmin)
    {
        if (!isAdmin && booking.UserId != requestingUserId)
        {
            throw new BookingAccessDeniedException(booking.Id);
        }
    }
}
