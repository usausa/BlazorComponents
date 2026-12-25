namespace BlazorComponents;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

internal static class EventCallbackExtensions
{
    public static Task NotifyAsync(this EventCallback callback, ICallbackOwner owner)
    {
        try
        {
            return ObserveAsync(callback.InvokeAsync(), owner);
        }
        catch (Exception ex) when (IsFailure(ex))
        {
            return ObserveAsync(Task.FromException(ex), owner);
        }
    }

    public static Task NotifyAsync<T>(this EventCallback<T> callback, T value, ICallbackOwner owner)
    {
        try
        {
            return ObserveAsync(callback.InvokeAsync(value), owner);
        }
        catch (Exception ex) when (IsFailure(ex))
        {
            return ObserveAsync(Task.FromException(ex), owner);
        }
    }

    private static bool IsFailure(Exception exception) =>
        exception is not (JSDisconnectedException or OperationCanceledException);

    private static Task ObserveAsync(Task task, ICallbackOwner owner) =>
        task.IsCompletedSuccessfully ? task : ReportFailureAsync(task, owner);

    private static async Task ReportFailureAsync(Task task, ICallbackOwner owner)
    {
        try
        {
            await task.ConfigureAwait(true);
        }
        catch (Exception ex) when (!owner.IsDisposed && IsFailure(ex))
        {
            await owner.DispatchExceptionAsync(ex).ConfigureAwait(true);
            throw;
        }
    }
}
