namespace BlazorComponents;

using Microsoft.JSInterop;

internal sealed class Geolocation : IGeolocation, IAsyncDisposable
{
    private const string ModulePath = "./_content/Components.Blazor/geolocation.js";

    private readonly ScriptObject<Geolocation> script;

    public Geolocation(IJSRuntime jsRuntime)
    {
        script = new ScriptObject<Geolocation>(jsRuntime, ModulePath, this);
    }

    public async Task<GeolocationResult> GetLocationAsync(bool highAccuracy = false, TimeSpan? timeout = null)
    {
        var milliseconds = timeout is { Ticks: <= Int32.MaxValue * TimeSpan.TicksPerMillisecond } value ? (long)value.TotalMilliseconds : -1;
        double[] values;
        try
        {
            var controller = await script.GetAsync().ConfigureAwait(true);
            values = await controller.InvokeAsync<double[]>("getLocation", CancellationToken.None, [highAccuracy, milliseconds]).ConfigureAwait(true);
        }
        catch (JSDisconnectedException)
        {
            return new GeolocationResult(GeolocationStatus.Unavailable, null);
        }

        var status = (GeolocationStatus)(int)values[0];
        return new GeolocationResult(status, status == GeolocationStatus.Success ? new GeolocationPosition(values[1], values[2], values[3]) : null);
    }

    public ValueTask DisposeAsync() => script.DisposeAsync();
}
