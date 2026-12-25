namespace BlazorComponents;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using TestContext = Xunit.TestContext;

public sealed class EventCallbackExtensionsTests
{
    private readonly Owner owner = new();

    [Fact]
    public async Task InvokesHandler()
    {
        var count = 0;

        await new EventCallback(null, Handle).NotifyAsync(owner);

        Assert.Equal(1, count);
        Assert.Empty(owner.Failures);

        void Handle() => count++;
    }

    [Fact]
    public async Task InvokesHandlerWithValue()
    {
        var values = new List<string>();

        await new EventCallback<string>(null, values.Add).NotifyAsync("value", owner);

        Assert.Equal("value", Assert.Single(values));
        Assert.Empty(owner.Failures);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompletesAfterHandler(bool typed)
    {
        var handling = new TaskCompletionSource();

        var notifying = NotifyAsync(typed, () => handling.Task);

        Assert.False(notifying.IsCompleted);
        handling.SetResult();
        await notifying.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Empty(owner.Failures);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ReportsFailureAndRethrows(bool typed, bool asynchronous)
    {
        var failure = new InvalidOperationException("failed");

        var notifying = NotifyAsync(typed, () => asynchronous ? FailAsync(failure) : throw failure);

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => notifying));
        Assert.Same(failure, Assert.Single(owner.Failures));
    }

    [Fact]
    public async Task CompletesAfterReport()
    {
        var reporting = new TaskCompletionSource();
        owner.Reporting = reporting.Task;

        var notifying = NotifyAsync(false, static () => throw new InvalidOperationException("failed"));

        Assert.Single(owner.Failures);
        Assert.False(notifying.IsCompleted);
        reporting.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => notifying);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DoesNotReportCancellation(bool typed)
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NotifyAsync(typed, static () => throw new OperationCanceledException()));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NotifyAsync(typed, static () => FailAsync(new OperationCanceledException())));

        Assert.Empty(owner.Failures);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DoesNotReportDisconnection(bool typed)
    {
        await Assert.ThrowsAsync<JSDisconnectedException>(() => NotifyAsync(typed, static () => throw new JSDisconnectedException("disconnected")));
        await Assert.ThrowsAsync<JSDisconnectedException>(() => NotifyAsync(typed, static () => FailAsync(new JSDisconnectedException("disconnected"))));

        Assert.Empty(owner.Failures);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DoesNotReportAfterDispose(bool typed)
    {
        var failure = new InvalidOperationException("failed");

        var notifying = NotifyAsync(typed, () =>
        {
            owner.IsDisposed = true;
            return FailAsync(failure);
        });

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => notifying));
        Assert.Empty(owner.Failures);
    }

    private Task NotifyAsync(bool typed, Func<Task> handler) =>
        typed ? new EventCallback<string>(null, handler).NotifyAsync("value", owner) : new EventCallback(null, handler).NotifyAsync(owner);

    private static async Task FailAsync(Exception exception)
    {
        await Task.Yield();
        throw exception;
    }

    private sealed class Owner : ICallbackOwner
    {
        public List<Exception> Failures { get; } = [];

        public Task Reporting { get; set; } = Task.CompletedTask;

        public bool IsDisposed { get; set; }

        public Task DispatchExceptionAsync(Exception exception)
        {
            Failures.Add(exception);
            return Reporting;
        }
    }
}
