using Microsoft.Extensions.Logging;
using MiddleCsharp.Bookings.Application.Abstractions.Persistence;
using MiddleCsharp.Bookings.Application.Concurrency;
using MiddleCsharp.Bookings.Domain.Enums;
using MiddleCsharp.Contracts;

namespace MiddleCsharp.Bookings.Application.Messaging;

public interface IBookingRejectedHandler
{
    Task HandleRejectedAsync(BookingRejected message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Compensation handler for <see cref="BookingRejected"/>. Events publishes it when a
/// booking cannot be applied (unknown event or no seats left), so the local confirmation
/// does not stay confirmed without a seat. Repeated messages are harmless: only Pending
/// and Confirmed bookings are rejected.
/// </summary>
internal sealed class BookingRejectedHandler : IBookingRejectedHandler
{
    private readonly IBookingRepository _bookings;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBookingStateLock _bookingStateLock;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BookingRejectedHandler> _logger;

    public BookingRejectedHandler(
        IBookingRepository bookings,
        IUnitOfWork unitOfWork,
        IBookingStateLock bookingStateLock,
        TimeProvider timeProvider,
        ILogger<BookingRejectedHandler> logger)
    {
        _bookings = bookings;
        _unitOfWork = unitOfWork;
        _bookingStateLock = bookingStateLock;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task HandleRejectedAsync(
        BookingRejected message,
        CancellationToken cancellationToken = default)
    {
        await _bookingStateLock.WaitAsync(cancellationToken);

        try
        {
            _unitOfWork.ClearChanges();

            var booking = await _bookings.GetByIdForUpdateAsync(message.BookingId, cancellationToken);

            if (booking is null)
            {
                _logger.LogWarning(
                    "Ignoring BookingRejected {BookingId}: the booking was not found",
                    message.BookingId);
                return;
            }

            if (booking.Status is not (BookingStatus.Pending or BookingStatus.Confirmed))
            {
                _logger.LogInformation(
                    "Ignoring BookingRejected {BookingId}: booking is already {Status}",
                    message.BookingId,
                    booking.Status);
                return;
            }

            booking.RejectAfterReservationFailure(_timeProvider.GetUtcNow().UtcDateTime);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "Booking {BookingId} was rejected by Events: {Reason}",
                booking.Id,
                message.Reason);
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
}
