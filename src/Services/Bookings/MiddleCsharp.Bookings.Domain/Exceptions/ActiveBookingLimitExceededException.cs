namespace MiddleCsharp.Bookings.Domain.Exceptions;

public sealed class ActiveBookingLimitExceededException : Exception
{
    public ActiveBookingLimitExceededException(Guid userId, int limit)
        : base($"User '{userId}' has reached the limit of {limit} active bookings.")
    {
        UserId = userId;
        Limit = limit;
    }

    public Guid UserId { get; }

    public int Limit { get; }
}
