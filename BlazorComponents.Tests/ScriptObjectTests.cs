namespace BlazorComponents;

using Microsoft.JSInterop;

public sealed class ScriptObjectTests
{
    private const string ModulePath = "./module.js";

    [Fact]
    public async Task ReturnsCreatedObject()
    {
        var runtime = new FakeScriptRuntime("create");
        var script = new ScriptObject<ScriptObjectTests>(runtime, ModulePath, this);

        var first = await script.GetAsync();
        var second = await script.GetAsync();

        Assert.Same(first, second);
        Assert.Equal("import,create", string.Join(',', runtime.Calls));
        await script.DisposeAsync();
    }

    [Fact]
    public async Task CreatesOnceForCallsMadeWhileCreating()
    {
        var creating = new TaskCompletionSource();
        var runtime = new FakeScriptRuntime("create", creating.Task);
        var script = new ScriptObject<ScriptObjectTests>(runtime, ModulePath, this);

        var first = script.GetAsync();
        var second = script.GetAsync();
        creating.SetResult();
        var created = await Task.WhenAll(first, second);

        Assert.Same(created[0], created[1]);
        Assert.Equal("import,create", string.Join(',', runtime.Calls));
        await script.DisposeAsync();
    }

    [Theory]
    [InlineData("import", "import,import,create")]
    [InlineData("create", "import,create,create")]
    public async Task CreatesAgainAfterFailure(string failing, string expected)
    {
        var runtime = new FakeScriptRuntime(failing, Task.FromException(new JSException("failed")));
        var script = new ScriptObject<ScriptObjectTests>(runtime, ModulePath, this);

        await Assert.ThrowsAsync<JSException>(script.GetAsync);
        await script.GetAsync();

        Assert.Equal(expected, string.Join(',', runtime.Calls));
        await script.DisposeAsync();
    }

    [Fact]
    public async Task CreatesAgainAfterCancellation()
    {
        var runtime = new FakeScriptRuntime("create", Task.FromCanceled(new CancellationToken(true)));
        var script = new ScriptObject<ScriptObjectTests>(runtime, ModulePath, this);

        await Assert.ThrowsAsync<TaskCanceledException>(script.GetAsync);
        await script.GetAsync();

        Assert.Equal("import,create,create", string.Join(',', runtime.Calls));
        await script.DisposeAsync();
    }

    [Fact]
    public async Task PassesSameReferenceWhenCreatedAgain()
    {
        var runtime = new FakeScriptRuntime("create", Task.FromException(new JSException("failed")));
        var script = new ScriptObject<ScriptObjectTests>(runtime, ModulePath, this);

        await Assert.ThrowsAsync<JSException>(script.GetAsync);
        await script.GetAsync();

        Assert.Same(runtime.Arguments[1]![0], runtime.Arguments[2]![0]);
        await script.DisposeAsync();
    }
}
