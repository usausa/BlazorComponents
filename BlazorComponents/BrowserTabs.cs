namespace BlazorComponents;

using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

internal sealed class BrowserTabs : IBrowserTabs, IAsyncDisposable
{
    private const string ModulePath = "./_content/Components.Blazor/browser-tabs.js";

    private readonly ILogger<BrowserTabs> log;

    private readonly List<Listener> listeners = [];

    private readonly ScriptObject<BrowserTabs> script;

    private Listener[]? snapshot;

    private bool disposed;

    public BrowserTabs(ILogger<BrowserTabs> log, IJSRuntime jsRuntime)
    {
        this.log = log;
        script = new ScriptObject<BrowserTabs>(jsRuntime, ModulePath, this);
    }

    public Task RunLockedAsync(string name, Func<Task> action, TimeSpan? timeout = null) =>
        RunLockedAsync(
            name,
            async () =>
            {
                await action().ConfigureAwait(true);
                return true;
            },
            timeout);

    public async Task<T> RunLockedAsync<T>(string name, Func<Task<T>> action, TimeSpan? timeout = null)
    {
        var locked = new LockedAction<T>(action);
        using var reference = DotNetObjectReference.Create(locked);
        var milliseconds = timeout is { Ticks: <= Int32.MaxValue * TimeSpan.TicksPerMillisecond } value ? (long)value.TotalMilliseconds : -1;
        bool acquired;
        try
        {
            var controller = await script.GetAsync().ConfigureAwait(true);
            acquired = await controller.InvokeAsync<bool>("runLocked", CancellationToken.None, [name, milliseconds, reference]).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
            acquired = locked.Running is not null;
        }

        return acquired && (locked.Running is { } running)
            ? await running.ConfigureAwait(true)
            : await action().ConfigureAwait(true);
    }

    public async Task<IAsyncDisposable> ListenAsync(string name, Func<string, Task> received)
    {
        var listener = new Listener(this, name, received);
        try
        {
            var controller = await script.GetAsync().ConfigureAwait(true);
            listeners.Add(listener);
            snapshot = null;
            await controller.InvokeVoidAsync("listen", name).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
        catch
        {
            listeners.Remove(listener);
            snapshot = null;
            throw;
        }

        return listener;
    }

    public async Task TellAsync(string name, string message)
    {
        try
        {
            var controller = await script.GetAsync().ConfigureAwait(true);
            await controller.InvokeVoidAsync("tell", name, message).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    [JSInvokable]
    public async Task NotifyMessage(string name, string message)
    {
        var targets = snapshot ??= [.. listeners];
        for (var i = IndexOf(targets, name, 0); i >= 0; i = IndexOf(targets, name, i + 1))
        {
            try
            {
                await targets[i].Received(message).ConfigureAwait(true);
            }
            catch (Exception ex) when (ex is not (JSDisconnectedException or OperationCanceledException))
            {
                log.ErrorTabListenerFailed(ex, name);
            }
            catch (JSDisconnectedException)
            {
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private static int IndexOf(Listener[] targets, string name, int start)
    {
        for (var i = start; i < targets.Length; i++)
        {
            if (targets[i].Name == name)
            {
                return i;
            }
        }

        return -1;
    }

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        listeners.Clear();
        snapshot = null;
        await script.DisposeAsync().ConfigureAwait(true);
    }

    private async ValueTask RemoveAsync(Listener listener)
    {
        snapshot = null;
        if (!listeners.Remove(listener) || disposed || listeners.Exists(x => x.Name == listener.Name))
        {
            return;
        }

        try
        {
            var controller = await script.GetAsync().ConfigureAwait(true);
            await controller.InvokeVoidAsync("unlisten", listener.Name).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
        }
    }

    internal sealed class LockedAction<T>
    {
        private readonly Func<Task<T>> action;

        public LockedAction(Func<Task<T>> action)
        {
            this.action = action;
        }

        public Task<T>? Running { get; private set; }

        [JSInvokable]
        public async Task RunAsync()
        {
            Running = InvokeAsync();
            await ((Task)Running).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        private async Task<T> InvokeAsync() => await action().ConfigureAwait(true);
    }

    private sealed class Listener : IAsyncDisposable
    {
        private readonly BrowserTabs owner;

        public Listener(BrowserTabs owner, string name, Func<string, Task> received)
        {
            this.owner = owner;
            Name = name;
            Received = received;
        }

        public string Name { get; }

        public Func<string, Task> Received { get; }

        public ValueTask DisposeAsync() => owner.RemoveAsync(this);
    }
}
