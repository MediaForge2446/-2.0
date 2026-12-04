using System.Speech.Synthesis;

namespace Antiochus.Game.Services;

public sealed class NarrationService : IDisposable
{
    private readonly SpeechSynthesizer? _synthesizer;
    private bool _disposed;

    public event Action? SpeechUnavailable;

    public NarrationService()
    {
        try
        {
            var synthesizer = new SpeechSynthesizer();
            var hebrewVoice = synthesizer.GetInstalledVoices()
                .FirstOrDefault(voice =>
                    voice.Enabled &&
                    voice.VoiceInfo.Culture.Name.StartsWith("he", StringComparison.OrdinalIgnoreCase));

            if (hebrewVoice is null)
            {
                synthesizer.Dispose();
                return;
            }

            synthesizer.SelectVoice(hebrewVoice.VoiceInfo.Name);
            synthesizer.Rate = -1;
            synthesizer.Volume = 95;
            _synthesizer = synthesizer;
        }
        catch
        {
            _synthesizer = null;
        }
    }

    public void Speak(string text)
    {
        if (_disposed)
            return;

        if (_synthesizer is null)
        {
            SpeechUnavailable?.Invoke();
            return;
        }

        try
        {
            _synthesizer.SpeakAsyncCancelAll();
            _synthesizer.SpeakAsync(text);
        }
        catch
        {
            SpeechUnavailable?.Invoke();
        }
    }

    public void Cancel()
    {
        if (_disposed || _synthesizer is null)
            return;

        try { _synthesizer.SpeakAsyncCancelAll(); }
        catch { }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_synthesizer is null)
            return;

        try
        {
            _synthesizer.SpeakAsyncCancelAll();
            _synthesizer.Dispose();
        }
        catch { }
    }
}