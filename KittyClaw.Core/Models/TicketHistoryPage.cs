namespace KittyClaw.Core.Models;

public sealed record TicketHistoryPageRequest(int CommentsPage = 1, int ActivitiesPage = 1, int PageSize = TicketHistoryPageRequest.DefaultPageSize)
{
    public const int DefaultPageSize = 5;
    public const int MaxPageSize = 50;

    public void Validate()
    {
        if (PageSize is < 1 or > MaxPageSize)
            throw new ArgumentOutOfRangeException(nameof(PageSize), $"pageSize must be between 1 and {MaxPageSize}.");
        ValidatePage(CommentsPage, nameof(CommentsPage));
        ValidatePage(ActivitiesPage, nameof(ActivitiesPage));
    }

    private void ValidatePage(int page, string name)
    {
        if (page < 1 || ((long)page - 1) * PageSize > int.MaxValue)
            throw new ArgumentOutOfRangeException(name, "Page must be at least 1 and its offset must fit in a 32-bit integer.");
    }
}

public sealed record TicketHistoryPage(int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)(((long)TotalCount + PageSize - 1) / PageSize);
    public bool HasMore => Page < TotalPages;
    public int? NextPage => HasMore ? Page + 1 : null;
}
