namespace BlazorComponents;

using System.Diagnostics.CodeAnalysis;

using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;

public sealed class ScriptModule : IAsyncDisposable
{
    private const DynamicallyAccessedMemberTypes JsonSerialized =
        DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.PublicProperties;

    private readonly Lock sync = new();

    private readonly List<IPendingCall> pending = [];

    private readonly IJSRuntime runtime;

    private Task? loading;

    private IJSObjectReference? module;

    private bool disposed;

    public ScriptModule(IJSRuntime runtime, string path)
    {
        this.runtime = runtime;
        Path = path;
    }

    public string Path { get; }

    public Task InvokeVoidAsync(string identifier, params object?[]? args) =>
        InvokeAsync<IJSVoidResult>(identifier, args);

    public Task InvokeVoidAsync(string identifier, CancellationToken cancellationToken, params object?[]? args) =>
        InvokeAsync<IJSVoidResult>(identifier, cancellationToken, args);

    public Task<TValue> InvokeAsync<[DynamicallyAccessedMembers(JsonSerialized)] TValue>(string identifier, params object?[]? args) =>
        InvokeCoreAsync<TValue>(identifier, null, args);

    public Task<TValue> InvokeAsync<[DynamicallyAccessedMembers(JsonSerialized)] TValue>(string identifier, CancellationToken cancellationToken, params object?[]? args) =>
        InvokeCoreAsync<TValue>(identifier, cancellationToken, args);

    public ValueTask DisposeAsync()
    {
        IJSObjectReference? loaded;
        IPendingCall[] calls;
        lock (sync)
        {
            if (disposed)
            {
                return ValueTask.CompletedTask;
            }

            disposed = true;
            loaded = module;
            module = null;
            calls = [.. pending];
            pending.Clear();
        }

        var exception = new ObjectDisposedException(nameof(ScriptModule));
        foreach (var call in calls)
        {
            call.Fail(exception);
        }

        return loaded?.ReleaseAsync() ?? ValueTask.CompletedTask;
    }

#pragma warning disable BL0016
    private static ValueTask<TValue> InvokeModuleAsync<[DynamicallyAccessedMembers(JsonSerialized)] TValue>(IJSObjectReference loaded, string identifier, CancellationToken? cancellationToken, object?[]? args) =>
        cancellationToken is { } token ? loaded.InvokeAsync<TValue>(identifier, token, args) : loaded.InvokeAsync<TValue>(identifier, args);
#pragma warning restore BL0016

    private Task<TValue> InvokeCoreAsync<[DynamicallyAccessedMembers(JsonSerialized)] TValue>(string identifier, CancellationToken? cancellationToken, object?[]? args)
    {
        IJSObjectReference? loaded;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            loaded = module;
            if (loaded is null)
            {
                var call = new PendingCall<TValue>(identifier, cancellationToken, args);
                pending.Add(call);
                if ((loading is null) || loading.IsCompleted)
                {
                    loading = LoadAsync();
                }

                return call.Task;
            }
        }

        return InvokeModuleAsync<TValue>(loaded, identifier, cancellationToken, args).AsTask();
    }

    private async Task LoadAsync()
    {
        var import = ImportAsync();
        await ((Task)import).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        if (!import.IsCompletedSuccessfully)
        {
            var exception = import.Exception?.InnerException ?? new TaskCanceledException(import);
            IPendingCall[] calls;
            lock (sync)
            {
                loading = null;
                calls = [.. pending];
                pending.Clear();
            }

            foreach (var call in calls)
            {
                call.Fail(exception);
            }

            return;
        }

        var loaded = await import.ConfigureAwait(false);
        while (true)
        {
            IPendingCall[] calls;
            lock (sync)
            {
                if (disposed)
                {
                    break;
                }

                if (pending.Count == 0)
                {
                    module = loaded;
                    return;
                }

                calls = [.. pending];
                pending.Clear();
            }

            foreach (var call in calls)
            {
                call.Run(loaded);
            }
        }

        await loaded.ReleaseAsync().ConfigureAwait(false);
    }

#pragma warning disable BL0016
    private async Task<IJSObjectReference> ImportAsync() =>
        await runtime.InvokeAsync<IJSObjectReference>("import", Path).ConfigureAwait(false);
#pragma warning restore BL0016

    private interface IPendingCall
    {
        void Run(IJSObjectReference loaded);

        void Fail(Exception exception);
    }

    private sealed class PendingCall<[DynamicallyAccessedMembers(JsonSerialized)] TValue> : TaskCompletionSource<TValue>, IPendingCall
    {
        private readonly string identifier;

        private readonly CancellationToken? cancellationToken;

        private readonly object?[]? args;

        private readonly CancellationTokenRegistration registration;

        public PendingCall(string identifier, CancellationToken? cancellationToken, object?[]? args)
            : base(TaskCreationOptions.RunContinuationsAsynchronously)
        {
            this.identifier = identifier;
            this.cancellationToken = cancellationToken;
            this.args = args;
            registration = cancellationToken?.UnsafeRegister(static (state, token) => ((PendingCall<TValue>)state!).TrySetCanceled(token), this) ?? default;
        }

        public void Run(IJSObjectReference loaded)
        {
            registration.Dispose();
            if (!Task.IsCompleted)
            {
                _ = CompleteAsync(loaded);
            }
        }

        public void Fail(Exception exception)
        {
            registration.Dispose();
            TrySetException(exception);
        }

        private async Task CompleteAsync(IJSObjectReference loaded)
        {
            var call = InvokeCoreAsync(loaded);
            await ((Task)call).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            TrySetFromTask(call);
        }

        private async Task<TValue> InvokeCoreAsync(IJSObjectReference loaded) =>
            await InvokeModuleAsync<TValue>(loaded, identifier, cancellationToken, args).ConfigureAwait(false);
    }
}
