using System.IO;
using System.Media;

namespace Antiochus.Game.Services;

public sealed class SoundService
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Antiochus20Audio");
    public SoundService() => Directory.CreateDirectory(_folder);

    public void Play(string cue)
    {
        try
        {
            var (freq, duration, noise) = cue switch
            {
                "breach" => (42, 1500, true),
                "impact" => (58, 650, true),
                "alarm" => (880, 900, false),
                "final" => (523, 1300, false),
                _ => (190, 360, false)
            };
            var path = Path.Combine(_folder, cue + ".wav");
            if (!File.Exists(path)) CreateWave(path, freq, duration, noise);
            using var player = new SoundPlayer(path);
            player.Play();
        }
        catch { /* Audio is optional; visuals and captions must never stop the experience. */ }
    }

    private static void CreateWave(string path, int frequency, int milliseconds, bool noise)
    {
        const int rate = 22050;
        int count = rate * milliseconds / 1000;
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + count * 2);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16); writer.Write((short)1);
        writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(count * 2);
        var random = new Random(31);
        for (int i = 0; i < count; i++)
        {
            double t = i / (double)rate;
            double envelope = Math.Min(1, i / 700.0) * Math.Min(1, (count - i) / 1800.0);
            double sample = noise ? (random.NextDouble() * 2 - 1) * .6 + Math.Sin(2 * Math.PI * frequency * t) * .4
                                  : Math.Sin(2 * Math.PI * frequency * t) * .55 + Math.Sin(2 * Math.PI * frequency * 1.5 * t) * .15;
            writer.Write((short)(Math.Clamp(sample * envelope, -1, 1) * short.MaxValue));
        }
    }
}