namespace KittyClaw.Web.Api;

public sealed record ChatMessagesPageDto(IReadOnlyList<ChatMessageDto> Items, int PageSize, int? NextBeforeId)
{
    public bool HasMore => NextBeforeId.HasValue;
}
