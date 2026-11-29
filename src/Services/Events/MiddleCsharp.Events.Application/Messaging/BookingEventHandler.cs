using Microsoft.Extensions.Logging;
using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.Concurrency;

namespace MiddleCsharp.Events.Application.Messaging;

public interface IBookingEventHandler
{
    Task HandleConfirmedAsync(BookingConfirmed message, CancellationToken cancellationToken = default);

    Task HandleCancelledAsync(BookingCancelled message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Applies booking messages to the event aggregate. Bad messages are logged and
/// skipped: the consumer must survive a booking for a missing event or an oversold event.
/// </summary>
internal sealed class BookingEventHandler : IBookingEventHandler
{
    private readonly IEventRepository _events;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISeatReservationLock _seatReservationLock;
    private readonly ILogger<BookingEventHandler> _logger;

    public BookingEventHandler(
        IEventRepository events,
        IUnitOfWork unitOfWork,
        ISeatReservationLock seatReservationLock,
        ILogger<BookingEventHandler> logger)
    {
        _events = events;
        _unitOfWork = unitOfWork;
        _seatReservationLock = seatReservationLock;
        _logger = logger;
    }

    public async Task HandleConfirmedAsync(
        BookingConfirmed message,
        CancellationToken cancellationToken = default)
    {
        if (message.Seats <= 0)
        {
            _logger.LogWarning(
                "Ignoring BookingConfirmed {BookingId}: seat count {Seats} is invalid",
                message.BookingId,
                message.Seats);
            return;
        }

        await _seatReservationLock.WaitAsync(cancellationToken);

        try
        {
            var evt = await _events.GetByIdForUpdateAsync(message.EventId, cancellationToken);

            if (evt is null)
            {
                _logger.LogWarning(
                    "Ignoring BookingConfirmed {BookingId}: event {EventId} was not found",
                    message.BookingId,
                    message.EventId);
                return;
            }

            if (!evt.TryReserveSeats(message.Seats))
            {
                _logger.LogWarning(
                    "Ignoring BookingConfirmed {BookingId}: event {EventId} has no available seats",
                    message.BookingId,
                    message.EventId);
                return;
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "BookingConfirmed {BookingId} consumed: event {EventId} now has {AvailableSeats} available seats",
                message.BookingId,
                message.EventId,
                evt.AvailableSeats);
        }
        finally
        {
            _seatReservationLock.Release();
        }
    }

    public async Task HandleCancelledAsync(
        BookingCancelled message,
        CancellationToken cancellationToken = default)
    {
        if (message.Seats <= 0)
        {
            _logger.LogWarning(
                "Ignoring BookingCancelled {BookingId}: seat count {Seats} is invalid",
                message.BookingId,
                message.Seats);
            return;
        }

        await _seatReservationLock.WaitAsync(cancellationToken);

        try
        {
            var evt = await _events.GetByIdForUpdateAsync(message.EventId, cancellationToken);

            if (evt is null)
            {
                _logger.LogWarning(
                    "Ignoring BookingCancelled {BookingId}: event {EventId} was not found",
                    message.BookingId,
                    message.EventId);
                return;
            }

            evt.ReleaseSeats(message.Seats);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogInformation(
                "BookingCancelled {BookingId} consumed: event {EventId} now has {AvailableSeats} available seats",
                message.BookingId,
                message.EventId,
                evt.AvailableSeats);
        }
        finally
        {
            _seatReservationLock.Release();
        }
    }
}
