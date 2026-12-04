using System.Speech.Synthesis;

namespace Antiochus.Game.Services;

public sealed class NarrationService
{
    private readonly SpeechSynthesizer? _synth;
    public event Action? SpeechUnavailable;
    public NarrationService()
    {
        try
        {
            _synth = new SpeechSynthesizer();
            var hebrew = _synth.GetInstalledVoices().FirstOrDefault(v =>
                v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("he", StringComparison.OrdinalIgnoreCase));
            if (hebrew is null) { _synth.Dispose(); _synth = null; }
            else _synth.SelectVoice(hebrew.VoiceInfo.Name);
        }
        catch { _synth = null; }
    }
    public void Speak(string text)
    {
        if (_synth is null) { SpeechUnavailable?.Invoke(); return; }
        try { _synth.SpeakAsyncCancelAll(); _synth.SpeakAsync(text); }
        catch { SpeechUnavailable?.Invoke(); }
    }
}