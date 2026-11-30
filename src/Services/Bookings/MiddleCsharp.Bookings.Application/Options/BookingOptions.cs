namespace MiddleCsharp.Bookings.Application.Options;

public sealed class BookingOptions
{
    public const string SectionName = "Booking";
    public const int DefaultMaxActiveBookingsPerUser = 10;

    public int MaxActiveBookingsPerUser { get; set; } = DefaultMaxActiveBookingsPerUser;
}
