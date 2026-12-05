namespace KittyClaw.Core.Models;

public sealed record PageRequest(int Page = 1, int PageSize = 20)
{
    public const int MaxPageSize = 100;
    public int Offset => (Page - 1) * PageSize;

    public void Validate()
    {
        if (PageSize is < 1 or > MaxPageSize)
            throw new ArgumentOutOfRangeException(nameof(PageSize), "pageSize must be between 1 and 100.");
        if (Page < 1 || ((long)Page - 1) * PageSize > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(Page), "page must be at least 1 and its offset must fit in a 32-bit integer.");
    }

    public PageResult<T> Result<T>(IReadOnlyList<T> items, int totalCount) =>
        new(items, new PageMetadata(Page, PageSize, totalCount));

    public PageResult<T> Slice<T>(IEnumerable<T> orderedItems)
    {
        Validate();
        var snapshot = orderedItems.ToArray();
        return Result<T>(snapshot.Skip(Offset).Take(PageSize).ToArray(), snapshot.Length);
    }
}

public sealed record PageMetadata(int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)(((long)TotalCount + PageSize - 1) / PageSize);
    public bool HasMore => Page < TotalPages;
    public int? NextPage => HasMore ? Page + 1 : null;
}

public sealed record PageResult<T>(IReadOnlyList<T> Items, PageMetadata Pagination);

public sealed record TicketTimelineEntry(DateTime At, string Author, string Type, string Text, int? Id);
