namespace BlazorComponents;

using Microsoft.JSInterop;

public static class ScriptExtensions
{
    public static Task SetFocus(this IJSRuntime runtime, string id) =>
        InvokeIgnoringDisconnectAsync(runtime, "BlazorComponents.setFocus", id);

    public static Task HistoryBack(this IJSRuntime runtime) =>
        InvokeIgnoringDisconnectAsync(runtime, "history.back");

    public static Task HistoryForward(this IJSRuntime runtime) =>
        InvokeIgnoringDisconnectAsync(runtime, "history.forward");

    public static Task HistoryGo(this IJSRuntime runtime, int delta) =>
        InvokeIgnoringDisconnectAsync(runtime, "history.go", delta);

    public static async Task SaveAsFile(this IJSRuntime runtime, string filename, string contentType, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var streamReference = new DotNetStreamReference(stream, leaveOpen: true);
        await InvokeIgnoringDisconnectAsync(runtime, "BlazorComponents.saveAsFile", filename, contentType, streamReference).ConfigureAwait(false);
    }

    public static async Task OpenNewWindow(this IJSRuntime runtime, string contentType, byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var streamReference = new DotNetStreamReference(stream, leaveOpen: true);
        await InvokeIgnoringDisconnectAsync(runtime, "BlazorComponents.openNewWindow", contentType, streamReference).ConfigureAwait(false);
    }

    private static async Task InvokeIgnoringDisconnectAsync(IJSRuntime runtime, string identifier, params object?[] args)
    {
        try
        {
            await runtime.InvokeVoidAsync(identifier, args).ConfigureAwait(false);
        }
        catch (JSDisconnectedException)
        {
        }
    }
}
