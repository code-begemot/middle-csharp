namespace MiddleCsharp.Bookings.Application.Options;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";
    public const int DefaultBatchSize = 50;

    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(1);

    public int BatchSize { get; set; } = DefaultBatchSize;
}
