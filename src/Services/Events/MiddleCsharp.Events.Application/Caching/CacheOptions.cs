namespace MiddleCsharp.Events.Application.Caching;

public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    public TimeSpan EventTtl { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan TopEventsTtl { get; set; } = TimeSpan.FromMinutes(1);
}
