namespace BlazorComponents;

internal interface ICallbackOwner
{
    bool IsDisposed { get; }

    Task DispatchExceptionAsync(Exception exception);
}
