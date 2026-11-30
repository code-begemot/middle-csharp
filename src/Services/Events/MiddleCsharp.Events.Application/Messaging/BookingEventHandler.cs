using Microsoft.Extensions.Logging;
using MiddleCsharp.Contracts;
using MiddleCsharp.Events.Application.Abstractions.Caching;
using MiddleCsharp.Events.Application.Abstractions.Persistence;
using MiddleCsharp.Events.Application.Caching;
using MiddleCsharp.Events.Application.Concurrency;
using MiddleCsharp.Events.Application.Exceptions;
using MiddleCsharp.Events.Domain.Entities;
using MiddleCsharp.Events.Domain.Enums;

namespace MiddleCsharp.Events.Application.Messaging;

public interface IBookingEventHandler
{
    Task HandleConfirmedAsync(BookingConfirmed message, CancellationToken cancellationToken = default);

    Task HandleCancelledAsync(BookingCancelled message, CancellationToken cancellationToken = default);
}

/// <summary>
/// Applies booking messages to the event aggregate. Every booking is recorded in
/// <see cref="BookingReservation"/>, which makes the handler idempotent: a message that
/// was already handled is ignored, and a cancellation releases seats only when they were
/// actually reserved. A cancellation that arrives before its confirmation leaves a
/// tombstone, so the late confirmation cannot take a seat. When a booking cannot be
/// applied, Bookings is told via <see cref="BookingRejected"/> instead of silently
/// keeping a confirmed booking.
/// </summary>
internal sealed class BookingEventHandler : IBookingEventHandler
{
    private const string RejectionRepublishedReason =
        "The booking was rejected earlier; the rejection is being republished.";

    private readonly IEventRepository _events;
    private readonly IBookingReservationRepository _reservations;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISeatReservationLock _seatReservationLock;
    private readonly IBookingRejectedPublisher _publisher;
    private readonly ICacheService _cache;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BookingEventHandler> _logger;

    public BookingEventHandler(
        IEventRepository events,
        IBookingReservationRepository reservations,
        IUnitOfWork unitOfWork,
        ISeatReservationLock seatReservationLock,
        IBookingRejectedPublisher publisher,
        ICacheService cache,
        TimeProvider timeProvider,
        ILogger<BookingEventHandler> logger)
    {
        _events = events;
        _reservations = reservations;
        _unitOfWork = unitOfWork;
        _seatReservationLock = seatReservationLock;
        _publisher = publisher;
        _cache = cache;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task HandleConfirmedAsync(
        BookingConfirmed message,
        CancellationToken cancellationToken = default)
    {
        BookingReservation? existing = null;
        var result = new ApplyResult(Applied: false, Rejection: null);

        await _seatReservationLock.WaitAsync(cancellationToken);

        try
        {
            existing = await _reservations.GetTrackedByIdAsync(message.BookingId, cancellationToken);

            if (existing is null)
            {
                result = await ApplyConfirmedAsync(message, cancellationToken);
            }
        }
        finally
        {
            _seatReservationLock.Release();
        }

        if (existing is not null)
        {
            // A redelivery whose rejection could not be published the first time gets
            // another chance to compensate instead of leaving Bookings confirmed forever.
            if (existing.Status == BookingReservationStatus.Rejected)
            {
                _logger.LogWarning(
                    "BookingConfirmed {BookingId} was rejected earlier; republishing BookingRejected",
                    message.BookingId);

                await PublishRejectedAsync(
                    new BookingRejected(
                        existing.BookingId,
                        existing.EventId,
                        RejectionRepublishedReason,
                        existing.ProcessedAt),
                    cancellationToken);

                return;
            }

            if (existing.Status == BookingReservationStatus.Cancelled)
            {
                _logger.LogInformation(
                    "BookingConfirmed {BookingId} arrived after BookingCancelled; no seat is reserved",
                    message.BookingId);

                return;
            }

            _logger.LogInformation(
                "BookingConfirmed {BookingId} was already applied; ignoring duplicate",
                message.BookingId);

            return;
        }

        if (!result.Applied && result.Rejection is null)
        {
            _logger.LogInformation(
                "BookingConfirmed {BookingId} was stored by another instance first; ignoring duplicate",
                message.BookingId);
            return;
        }

        if (result.Rejection is not null)
        {
            _logger.LogWarning(
                "BookingConfirmed {BookingId} was rejected: {Reason}",
                message.BookingId,
                result.Rejection.Reason);

            await PublishRejectedAsync(result.Rejection, cancellationToken);
        }

        if (result.Applied)
        {
            // AvailableSeats changed, so a cached event response is stale now.
            await InvalidateEventCacheAsync(message.EventId, cancellationToken);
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

        Guid? invalidatedEventId = null;

        await _seatReservationLock.WaitAsync(cancellationToken);

        try
        {
            var reservation = await _reservations.GetTrackedByIdAsync(message.BookingId, cancellationToken);

            if (reservation is null)
            {
                // Kafka orders messages per topic, not across topics: this cancellation
                // may be delivered before its BookingConfirmed. The tombstone makes the
                // late confirmation a no-op instead of reserving a seat forever.
                var cancelledAt = _timeProvider.GetUtcNow().UtcDateTime;

                await _reservations.AddAsync(
                    BookingReservation.CreateCancelled(
                        message.BookingId,
                        message.EventId,
                        message.Seats,
                        cancelledAt),
                    cancellationToken);

                if (!await TrySaveAsync(cancellationToken))
                {
                    return;
                }

                _logger.LogInformation(
                    "BookingCancelled {BookingId} arrived before BookingConfirmed: cancellation recorded",
                    message.BookingId);

                return;
            }

            if (reservation.Status != BookingReservationStatus.Reserved)
            {
                _logger.LogInformation(
                    "Ignoring BookingCancelled {BookingId}: reservation is already {Status}",
                    message.BookingId,
                    reservation.Status);
                return;
            }

            var evt = await _events.GetTrackedByIdAsync(reservation.EventId, cancellationToken);

            if (evt is null)
            {
                _logger.LogWarning(
                    "BookingCancelled {BookingId}: event {EventId} was not found; nothing to release",
                    message.BookingId,
                    reservation.EventId);
            }
            else
            {
                evt.ReleaseSeats(reservation.Seats);
            }

            reservation.Release(_timeProvider.GetUtcNow().UtcDateTime);

            if (!await TrySaveAsync(cancellationToken))
            {
                return;
            }

            invalidatedEventId = reservation.EventId;

            _logger.LogInformation(
                "BookingCancelled {BookingId} consumed: event {EventId} now has {AvailableSeats} available seats",
                message.BookingId,
                reservation.EventId,
                evt?.AvailableSeats);
        }
        finally
        {
            _seatReservationLock.Release();
        }

        if (invalidatedEventId is not null)
        {
            // AvailableSeats changed, so a cached event response is stale now.
            await InvalidateEventCacheAsync(invalidatedEventId.Value, cancellationToken);
        }
    }

    private async Task<ApplyResult> ApplyConfirmedAsync(
        BookingConfirmed message,
        CancellationToken cancellationToken)
    {
        var processedAt = _timeProvider.GetUtcNow().UtcDateTime;
        var evt = await _events.GetTrackedByIdAsync(message.EventId, cancellationToken);

        var rejectionReason = message.Seats <= 0
            ? "Seat count is invalid."
            : evt is null
                ? "Event was not found."
                : evt.AvailableSeats < message.Seats
                    ? "No available seats for this event."
                    : null;

        if (rejectionReason is not null)
        {
            await _reservations.AddAsync(
                BookingReservation.CreateRejected(
                    message.BookingId,
                    message.EventId,
                    message.Seats,
                    processedAt),
                cancellationToken);

            if (!await TrySaveAsync(cancellationToken))
            {
                return new ApplyResult(Applied: false, Rejection: null);
            }

            return new ApplyResult(
                Applied: false,
                Rejection: new BookingRejected(message.BookingId, message.EventId, rejectionReason, processedAt));
        }

        // The seat check and the decrement happen under the process-wide lock, so the
        // reservation cannot fail after the check above.
        evt!.TryReserveSeats(message.Seats);

        await _reservations.AddAsync(
            BookingReservation.CreateReserved(
                message.BookingId,
                message.EventId,
                message.Seats,
                processedAt),
            cancellationToken);

        if (!await TrySaveAsync(cancellationToken))
        {
            return new ApplyResult(Applied: false, Rejection: null);
        }

        _logger.LogInformation(
            "BookingConfirmed {BookingId} consumed: event {EventId} now has {AvailableSeats} available seats",
            message.BookingId,
            message.EventId,
            evt.AvailableSeats);

        return new ApplyResult(Applied: true, Rejection: null);
    }

    private async Task PublishRejectedAsync(
        BookingRejected rejection,
        CancellationToken cancellationToken)
    {
        try
        {
            await _publisher.PublishRejectedAsync(rejection, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The reservation is already stored as rejected. Rethrowing lets the consumer
            // seek back and retry; the retry finds the stored rejection and republishes it.
            _logger.LogError(
                exception,
                "Booking {BookingId} was rejected locally but BookingRejected was not published",
                rejection.BookingId);

            throw;
        }
    }

    private Task InvalidateEventCacheAsync(Guid eventId, CancellationToken cancellationToken) =>
        _cache.RemoveAsync(EventCacheKeys.ForEvent(eventId), cancellationToken);

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DuplicateKeyException exception)
        {
            // Another consumer instance applied the same message first. The unique key on
            // booking_id also rolls back the seat decrement, so nothing was applied.
            _unitOfWork.ClearChanges();
            _logger.LogInformation(
                "A booking reservation was stored by another instance first: {Constraint}",
                exception.ConstraintName);

            return false;
        }
    }

    private readonly record struct ApplyResult(bool Applied, BookingRejected? Rejection);
}
