namespace BlazorComponents;

using Microsoft.JSInterop;

internal sealed class FakeScriptRuntime : IJSRuntime
{
    private readonly string target;

    private readonly Queue<Task> responses;

    public FakeScriptRuntime(string target, params Task[] responses)
    {
        this.target = target;
        this.responses = new Queue<Task>(responses);
    }

    public List<string> Calls { get; } = [];

    public List<object?[]?> Arguments { get; } = [];

    public async ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
    {
        Calls.Add(identifier);
        Arguments.Add(args);
        if ((identifier == target) && responses.TryDequeue(out var response))
        {
            await response.ConfigureAwait(false);
        }

        return typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)new FakeModule(this) : default!;
    }

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
        InvokeAsync<TValue>(identifier, args);

    private sealed class FakeModule : IJSObjectReference
    {
        private readonly FakeScriptRuntime runtime;

        public FakeModule(FakeScriptRuntime runtime)
        {
            this.runtime = runtime;
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            runtime.InvokeAsync<TValue>(identifier, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            runtime.InvokeAsync<TValue>(identifier, cancellationToken, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
