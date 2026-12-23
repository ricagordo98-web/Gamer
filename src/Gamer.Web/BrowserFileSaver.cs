using Gamer.Ui.Services;
using Microsoft.JSInterop;

namespace Gamer.Web;

public class BrowserFileSaver(IJSRuntime js) : IFileSaver
{
    public async Task SaveAsync(string fileName, byte[] content)
    {
        await using IJSObjectReference module = await js.InvokeAsync<IJSObjectReference>("import", "./download.js");
        await module.InvokeVoidAsync("save", fileName, content);
    }
}
