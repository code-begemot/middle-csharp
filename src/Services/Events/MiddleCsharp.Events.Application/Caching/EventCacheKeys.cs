namespace MiddleCsharp.Events.Application.Caching;

internal static class EventCacheKeys
{
    public const string TopEvents = "events:top10";

    public static string ForEvent(Guid id) => $"event:{id}";
}
