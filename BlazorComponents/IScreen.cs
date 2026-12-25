namespace BlazorComponents;

public interface IScreen
{
    event EventHandler? ScreenKeptOnChanged;

    bool IsScreenKeptOn { get; }

    Task KeepScreenOnAsync(bool value);

    Task KeepFullscreenAsync(bool value);
}
