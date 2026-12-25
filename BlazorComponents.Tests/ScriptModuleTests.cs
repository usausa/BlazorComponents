namespace BlazorComponents;

using System.Runtime.CompilerServices;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using TestContext = Xunit.TestContext;

public sealed class ScriptModuleTests
{
    private const string ModulePath = "./module.js";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static Task WaitAsync(Task task) =>
        task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

    private static Task<TValue> WaitAsync<TValue>(Task<TValue> task) =>
        task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ImportsOnceForCallsMadeWhileLoading()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);

        var first = module.InvokeVoidAsync("first");
        var second = module.InvokeVoidAsync("second");
        runtime.CompleteImport(0);
        var script = runtime.Modules[0];
        await WaitAsync(Task.WhenAll(first, second));

        Assert.Single(runtime.Imports);
        Assert.Equal(ModulePath, runtime.ImportPaths[0]);
        Assert.Equal("first,second", string.Join(',', script.Calls));
        Assert.Equal<CancellationToken?>([null, null], script.Tokens);

        await module.DisposeAsync();
    }

    [Fact]
    public async Task CallMadeWhileSendingQueuedCallsGoesLast()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);
        var third = Task.CompletedTask;

        var first = module.InvokeVoidAsync("first");
        var second = module.InvokeVoidAsync("second");
        runtime.CompleteImport(0, invoked: identifier =>
        {
            if (identifier == "first")
            {
                third = module.InvokeVoidAsync("third");
            }
        });
        await WaitAsync(Task.WhenAll(first, second));
        await WaitAsync(third);

        Assert.Equal("first,second,third", string.Join(',', runtime.Modules[0].Calls));

        await module.DisposeAsync();
    }

    [Fact]
    public async Task ReturnsValueFromModule()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);

        var queued = module.InvokeAsync<int>("value");
        runtime.CompleteImport(0, result: 42);

        Assert.Equal(42, await WaitAsync(queued));
        Assert.Equal(42, await module.InvokeAsync<int>("value"));

        await module.DisposeAsync();
    }

    [Fact]
    public async Task RetriesImportAfterFailure()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);

        var failed = module.InvokeVoidAsync("first");
        runtime.FailImport(0, new JSException("import failed"));
        await Assert.ThrowsAsync<JSException>(() => WaitAsync(failed));

        var retried = module.InvokeVoidAsync("second");
        runtime.CompleteImport(1);
        await WaitAsync(retried);

        Assert.Equal(2, runtime.Imports.Count);
        Assert.Equal("second", string.Join(',', runtime.Modules[0].Calls));

        await module.DisposeAsync();
    }

    [Fact]
    public async Task DisposeWhileLoadingFailsQueuedCallsAndReleasesModule()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);

        var queued = module.InvokeVoidAsync("first");
        await module.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => WaitAsync(queued));

        runtime.CompleteImport(0);
        await WaitAsync(runtime.Modules[0].Disposal);

        Assert.Empty(runtime.Modules[0].Calls);
    }

    [Fact]
    public async Task DisposeIgnoresDisconnectedRuntime()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);

        var call = module.InvokeVoidAsync("first");
        runtime.CompleteImport(0, disposeException: new JSDisconnectedException("disconnected"));
        await WaitAsync(call);
        await module.DisposeAsync();

        Assert.True(runtime.Modules[0].Disposal.IsCompleted);
    }

    [Fact]
    public async Task PassesCancellationTokenToModule()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);
        using var source = new CancellationTokenSource();

        var queued = module.InvokeVoidAsync("first", source.Token);
        runtime.CompleteImport(0);
        await WaitAsync(queued);
        await module.InvokeVoidAsync("second", source.Token);

        Assert.Equal<CancellationToken?>([source.Token, source.Token], runtime.Modules[0].Tokens);

        await module.DisposeAsync();
    }

    [Fact]
    public async Task CancelsCallWhileLoading()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);
        using var source = new CancellationTokenSource();

        var canceled = module.InvokeVoidAsync("first", source.Token);
        var queued = module.InvokeVoidAsync("second", TestContext.Current.CancellationToken);
        await source.CancelAsync();
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WaitAsync(canceled));

        runtime.CompleteImport(0);
        await WaitAsync(queued);

        Assert.Equal(source.Token, exception.CancellationToken);
        Assert.Equal("second", string.Join(',', runtime.Modules[0].Calls));

        await module.DisposeAsync();
    }

    [Fact]
    public async Task CancelsQueuedCallWhileModuleIsRunning()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);
        using var source = new CancellationTokenSource();
        var invoked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var queued = module.InvokeAsync<int>("first", source.Token);
        runtime.CompleteImport(0, invoked: _ => invoked.SetResult(), response: Task.Delay(System.Threading.Timeout.Infinite, source.Token));
        await WaitAsync(invoked.Task);
        await source.CancelAsync();
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WaitAsync(queued));

        Assert.Equal(source.Token, exception.CancellationToken);

        await module.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReleasesCancellationTokenAfterLoading(bool fails)
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);
        using var source = new CancellationTokenSource();

        var (argument, call) = InvokeWithArgument(module, source.Token);
        if (fails)
        {
            runtime.FailImport(0, new JSException("import failed"));
            await Assert.ThrowsAsync<JSException>(() => WaitAsync(call));
        }
        else
        {
            runtime.CompleteImport(0);
            await WaitAsync(call);
        }

        for (var i = 0; (i < 50) && argument.IsAlive; i++)
        {
            GC.Collect();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.False(argument.IsAlive);

        await module.DisposeAsync();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Argument, Task Call) InvokeWithArgument(ScriptModule module, CancellationToken cancellationToken)
    {
        var argument = new object();
        return (new WeakReference(argument), module.InvokeVoidAsync("first", cancellationToken, argument));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoidCallWaitsForModule(bool cancelable)
    {
        var response = new TaskCompletionSource();
        var module = new ScriptModule(new FakeScriptRuntime("second", response.Task), ModulePath);
        await module.InvokeVoidAsync("first");

        var call = InvokeSecondAsync(module, cancelable);
        Assert.False(call.IsCompleted);

        response.SetResult();
        await WaitAsync(call);
        await module.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task VoidCallThrowsFailureOfModule(bool cancelable)
    {
        var module = new ScriptModule(new FakeScriptRuntime("second", Task.FromException(new JSException("failed"))), ModulePath);
        await module.InvokeVoidAsync("first");

        await Assert.ThrowsAsync<JSException>(() => WaitAsync(InvokeSecondAsync(module, cancelable)));
        await module.DisposeAsync();
    }

    [Fact]
    public async Task CallFailureReachesEventHandler()
    {
        var module = new ScriptModule(new FakeScriptRuntime("draw", Task.FromException(new JSException("failed"))), ModulePath);

        var clicked = EventCallback.Factory.Create(this, () => module.InvokeVoidAsync("draw", 1));

        await Assert.ThrowsAsync<JSException>(clicked.InvokeAsync);
        await module.DisposeAsync();
    }

    private static Task InvokeSecondAsync(ScriptModule module, bool cancelable) =>
        cancelable ? module.InvokeVoidAsync("second", TestContext.Current.CancellationToken) : module.InvokeVoidAsync("second");

    [Fact]
    public async Task QueuedCallThrowsFailureRaisedAtOnce()
    {
        var runtime = new FakeRuntime();
        var module = new ScriptModule(runtime, ModulePath);

        var queued = module.InvokeVoidAsync("first", TestContext.Current.CancellationToken);
        runtime.CompleteImport(0, invoked: static _ => throw new JSDisconnectedException("disconnected"));

        await Assert.ThrowsAsync<JSDisconnectedException>(() => WaitAsync(queued));
        await module.DisposeAsync();
    }

    [Fact]
    public async Task CallAfterDisposeThrows()
    {
        var module = new ScriptModule(new FakeRuntime(), ModulePath);
        await module.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => module.InvokeVoidAsync("first"));
    }

    private sealed class FakeRuntime : IJSRuntime
    {
        public List<TaskCompletionSource<IJSObjectReference>> Imports { get; } = [];

        public List<string?> ImportPaths { get; } = [];

        public List<FakeModule> Modules { get; } = [];

        public void CompleteImport(int index, object? result = null, Exception? disposeException = null, Action<string>? invoked = null, Task? response = null)
        {
            var module = new FakeModule(result, disposeException, invoked, response);
            Modules.Add(module);
            Imports[index].SetResult(module);
        }

        public void FailImport(int index, Exception exception) => Imports[index].SetException(exception);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            var import = new TaskCompletionSource<IJSObjectReference>(TaskCreationOptions.RunContinuationsAsynchronously);
            Imports.Add(import);
            ImportPaths.Add(args?[0] as string);
            return new ValueTask<TValue>((Task<TValue>)(object)import.Task);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class FakeModule : IJSObjectReference
    {
        private readonly TaskCompletionSource disposal = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly object? result;

        private readonly Exception? disposeException;

        private readonly Action<string>? invoked;

        private readonly Task? response;

        public FakeModule(object? result, Exception? disposeException, Action<string>? invoked, Task? response)
        {
            this.result = result;
            this.disposeException = disposeException;
            this.invoked = invoked;
            this.response = response;
        }

        public List<string> Calls { get; } = [];

        public List<CancellationToken?> Tokens { get; } = [];

        public Task Disposal => disposal.Task;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeCoreAsync<TValue>(identifier, null);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeCoreAsync<TValue>(identifier, cancellationToken);

        public ValueTask DisposeAsync()
        {
            disposal.TrySetResult();
            return disposeException is null ? ValueTask.CompletedTask : ValueTask.FromException(disposeException);
        }

        private ValueTask<TValue> InvokeCoreAsync<TValue>(string identifier, CancellationToken? cancellationToken)
        {
            Calls.Add(identifier);
            Tokens.Add(cancellationToken);
            invoked?.Invoke(identifier);
            return RespondAsync<TValue>();
        }

        private async ValueTask<TValue> RespondAsync<TValue>()
        {
            if (response is not null)
            {
                await response.ConfigureAwait(false);
            }

            return result is TValue value ? value : default!;
        }
    }
}
