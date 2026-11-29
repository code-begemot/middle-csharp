namespace MiddleCsharp.Events.Application.DTOs;

public class PaginatedResult<T>
{
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
}
