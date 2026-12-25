namespace BlazorComponents;

public interface ISpeaker
{
    event EventHandler? ReadyChanged;

    event EventHandler? SpeakingChanged;

    bool IsReady { get; }

    bool IsSpeaking { get; }

    Task PrepareAsync();

    Task<bool> PlayAsync(params IEnumerable<Tone> tones);

    Task<bool> SpeakAsync(string text, SpeechOptions? options = null);

    Task CancelAsync();

    Task<IReadOnlyList<SpeechVoice>> GetVoicesAsync();
}
