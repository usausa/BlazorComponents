namespace BlazorComponents;

using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

public sealed class BrowserTabsTests : BunitContext
{
    private const string ModulePath = "./_content/Components.Blazor/browser-tabs.js";

    private readonly CapturingLogger<BrowserTabs> log = new();

    public BrowserTabsTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public async Task RunsActionInsideLock()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("tell", static _ => true).SetVoidResult();
        var runLocked = controller.Setup<bool>("runLocked", static _ => true);
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        await tabs.TellAsync("prepare", "created");
        var runs = 0;

        var task = tabs.RunLockedAsync("lock", () => Task.FromResult(++runs * 42), TimeSpan.FromSeconds(1));
        var invocation = controller.VerifyInvoke("runLocked");
        var reference = Assert.IsType<DotNetObjectReference<BrowserTabs.LockedAction<int>>>(invocation.Arguments[2]);
        await reference.Value.RunAsync();
        runLocked.SetResult(true);
        var result = await task.ConfigureAwait(true);

        Assert.Equal(42, result);
        Assert.Equal(1, runs);
        Assert.Equal("lock", invocation.Arguments[0]);
        Assert.Equal(1000L, invocation.Arguments[1]);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task ThrowsExceptionOfAction()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("tell", static _ => true).SetVoidResult();
        var runLocked = controller.Setup<bool>("runLocked", static _ => true);
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        await tabs.TellAsync("prepare", "created");

        var task = tabs.RunLockedAsync<int>("lock", static () => throw new InvalidOperationException("failed"));
        var reference = Assert.IsType<DotNetObjectReference<BrowserTabs.LockedAction<int>>>(controller.VerifyInvoke("runLocked").Arguments[2]);
        await reference.Value.RunAsync();
        runLocked.SetResult(true);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => task);
        Assert.Equal("failed", exception.Message);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task RunsWithoutLockWhenNotTaken()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.Setup<bool>("runLocked", static _ => true).SetResult(false);
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var runs = 0;

        var result = await tabs.RunLockedAsync("lock", () => Task.FromResult(++runs));
        await tabs.RunLockedAsync("lock", () =>
        {
            runs++;
            return Task.CompletedTask;
        });

        Assert.Equal(1, result);
        Assert.Equal(2, runs);
        Assert.All(controller.VerifyInvoke("runLocked", 2), static invocation => Assert.Equal(-1L, invocation.Arguments[1]));
        await tabs.DisposeAsync();
    }

    [Theory]
    [InlineData(-1, -1)]
    [InlineData(2147483647, 2147483647)]
    [InlineData(2147483648, -1)]
    [InlineData(922337203685477, -1)]
    public async Task TreatsTooLongTimeoutAsInfinite(long timeout, long expected)
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.Setup<bool>("runLocked", static _ => true).SetResult(false);
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);

        await tabs.RunLockedAsync("lock", static () => Task.CompletedTask, TimeSpan.FromMilliseconds(timeout));

        Assert.Equal(expected, controller.VerifyInvoke("runLocked").Arguments[1]);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task ReceivesMessagesOfNameUntilDisposed()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        controller.SetupVoid("unlisten", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = new List<string>();

        var listening = await tabs.ListenAsync("session", message =>
        {
            received.Add(message);
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "logged-out");
        await tabs.NotifyMessage("other", "ignored");
        await listening.DisposeAsync();
        await tabs.NotifyMessage("session", "after");

        string[] expected = ["logged-out"];
        Assert.Equal(expected, received);
        Assert.Equal("session", controller.VerifyInvoke("listen").Arguments[0]);
        Assert.Equal("session", controller.VerifyInvoke("unlisten").Arguments[0]);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task ReachesListenerAddedAfterMessage()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = new List<string>();

        await tabs.ListenAsync("session", message =>
        {
            received.Add($"1:{message}");
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "first");
        await tabs.ListenAsync("session", message =>
        {
            received.Add($"2:{message}");
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "second");

        string[] expected = ["1:first", "1:second", "2:second"];
        Assert.Equal(expected, received);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task StopsListeningAfterLastListener()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        controller.SetupVoid("unlisten", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);

        var first = await tabs.ListenAsync("session", static _ => Task.CompletedTask);
        var second = await tabs.ListenAsync("session", static _ => Task.CompletedTask);
        await first.DisposeAsync();
        await first.DisposeAsync();
        controller.VerifyNotInvoke("unlisten");
        await second.DisposeAsync();

        controller.VerifyInvoke("unlisten");
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task RemovesListenerWhenListenFails()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        var listen = controller.SetupVoid("listen", static _ => true);
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = new List<string>();

        var listening = tabs.ListenAsync("session", message =>
        {
            received.Add(message);
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "before");
        listen.SetException(new JSException("failed"));
        await Assert.ThrowsAsync<JSException>(() => listening);
        await tabs.NotifyMessage("session", "after");

        string[] expected = ["before"];
        Assert.Equal(expected, received);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task LogsFailedListenerAndContinues()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = new List<string>();
        var thrown = new InvalidOperationException("thrown");
        var faulted = new InvalidOperationException("faulted");

        await tabs.ListenAsync("session", _ => throw thrown);
        await tabs.ListenAsync("session", async _ =>
        {
            await Task.Yield();
            throw faulted;
        });
        await tabs.ListenAsync("session", message =>
        {
            received.Add(message);
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "logged-out");

        string[] expected = ["logged-out"];
        Assert.Equal(expected, received);
        (LogLevel, string, Exception?)[] entries =
        [
            (LogLevel.Error, "Tab listener failed. name=[session]", thrown),
            (LogLevel.Error, "Tab listener failed. name=[session]", faulted)
        ];
        Assert.Equal(entries, log.Entries);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task ContinuesWithoutLogWhenListenerIsCanceledOrDisconnected()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = new List<string>();

        await tabs.ListenAsync("session", static _ => Task.FromCanceled(new CancellationToken(true)));
        await tabs.ListenAsync("session", static _ => Task.FromException(new JSDisconnectedException("disconnected")));
        await tabs.ListenAsync("session", message =>
        {
            received.Add(message);
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "logged-out");

        string[] expected = ["logged-out"];
        Assert.Equal(expected, received);
        Assert.Empty(log.Entries);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task ContinuesWhenListenerIsDisposedWhileReceiving()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = new List<string>();
        var listeners = new List<IAsyncDisposable>();

        listeners.Add(await tabs.ListenAsync("session", _ => listeners[0].DisposeAsync().AsTask()));
        await tabs.ListenAsync("session", message =>
        {
            received.Add(message);
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "logged-out");

        string[] expected = ["logged-out"];
        Assert.Equal(expected, received);
        Assert.Empty(log.Entries);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task RunsNextListenerInSynchronizationContext()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var access = new List<bool>();

        await tabs.ListenAsync("session", static async _ =>
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            throw new InvalidOperationException("failed");
        });
        await tabs.ListenAsync("session", _ =>
        {
            access.Add(Renderer.Dispatcher.CheckAccess());
            return Task.CompletedTask;
        });
        await Renderer.Dispatcher.InvokeAsync(() => tabs.NotifyMessage("session", "logged-out"));

        bool[] expected = [true];
        Assert.Equal(expected, access);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task TellsMessage()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("tell", static _ => true).SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);

        await tabs.TellAsync("session", "logged-out");

        object?[] expected = ["session", "logged-out"];
        Assert.Equal(expected, controller.VerifyInvoke("tell").Arguments);
        await tabs.DisposeAsync();
    }

    [Fact]
    public async Task DisposeReleasesController()
    {
        var module = JSInterop.SetupModule(ModulePath);
        var controller = module.SetupModule("create", static _ => true);
        controller.SetupVoid("listen", static _ => true).SetVoidResult();
        controller.SetupVoid("dispose").SetVoidResult();
        var tabs = new BrowserTabs(log, JSInterop.JSRuntime);
        var received = 0;
        var listening = await tabs.ListenAsync("session", _ =>
        {
            received++;
            return Task.CompletedTask;
        });
        await tabs.NotifyMessage("session", "before");

        await tabs.DisposeAsync();
        await tabs.NotifyMessage("session", "after");
        await listening.DisposeAsync();

        controller.VerifyInvoke("dispose");
        Assert.Equal(1, received);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => tabs.TellAsync("session", "after"));
    }
}
