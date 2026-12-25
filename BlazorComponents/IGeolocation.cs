namespace BlazorComponents;

public interface IGeolocation
{
    Task<GeolocationResult> GetLocationAsync(bool highAccuracy = false, TimeSpan? timeout = null);
}
