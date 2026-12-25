namespace BlazorComponents;

public interface IClipboard
{
    Task<bool> SetTextAsync(string text);
}
