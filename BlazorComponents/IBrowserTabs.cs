namespace BlazorComponents;

public interface IBrowserTabs
{
    Task RunLockedAsync(string name, Func<Task> action, TimeSpan? timeout = null);

    Task<T> RunLockedAsync<T>(string name, Func<Task<T>> action, TimeSpan? timeout = null);

    Task<IAsyncDisposable> ListenAsync(string name, Func<string, Task> received);

    Task TellAsync(string name, string message);
}
