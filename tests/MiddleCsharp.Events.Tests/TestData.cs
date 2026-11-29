using MiddleCsharp.Events.Application.Commands;
using MiddleCsharp.Events.Application.DTOs;

namespace MiddleCsharp.Events.Tests;

internal static class TestData
{
    // BookingService uses TimeProvider with Now = 2025-01-10 10:00 UTC,
    // so default events must start later to stay bookable.
    public static readonly DateTime DefaultStartAt = new(2025, 2, 10, 10, 0, 0);
    public static readonly DateTime DefaultEndAt = new(2025, 2, 10, 11, 0, 0);

    public static EventFilter NoFilter => new(null, null, null);

    public static CreateEventCommand NewCreateCommand(
        string title = "Meeting",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = 10) => new(
            title,
            "Sprint planning",
            startAt ?? DefaultStartAt,
            endAt ?? DefaultEndAt,
            totalSeats);

    public static UpdateEventCommand NewUpdateCommand(
        string title = "Meeting",
        DateTime? startAt = null,
        DateTime? endAt = null) => new(
            title,
            "Sprint planning",
            startAt ?? DefaultStartAt,
            endAt ?? DefaultEndAt);
}
