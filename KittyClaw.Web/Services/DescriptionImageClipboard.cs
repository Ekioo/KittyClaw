using KittyClaw.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace KittyClaw.Web.Services;

internal sealed class DescriptionImageClipboard(IJSRuntime js, ElementReference editor) : IAsyncDisposable
{
    private readonly List<IJSStreamReference> _references = [];

    public IReadOnlyList<TicketDescriptionImage> Read(string description) => TicketDescriptionImage.Find(description)
        .Select(image => new TicketDescriptionImage(image.Placeholder, ct => OpenAsync(image.Id, ct)))
        .ToArray();

    private async Task<Stream> OpenAsync(string id, CancellationToken ct)
    {
        var image = await js.InvokeAsync<IJSStreamReference>("ticketDescriptionImages.open", ct, editor, id);
        _references.Add(image);
        return await image.OpenReadStreamAsync(TicketImageFormat.MaximumBytes, ct);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var image in _references)
        {
            try { await image.DisposeAsync(); }
            catch (JSDisconnectedException) { }
            catch (JSException) { }
            catch (OperationCanceledException) { }
        }
    }
}
