using System.IO;
using System.Media;
using System.Text;

namespace Antiochus.Game.Services;

public sealed class SoundService : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Antiochus20Audio");
    private readonly List<SoundPlayer> _players = [];
    private readonly object _gate = new();
    private bool _disposed;

    public SoundService() => Directory.CreateDirectory(_folder);

    public void Play(string cue)
    {
        if (_disposed)
            return;

        try
        {
            var (frequency, milliseconds) = cue switch
            {
                "breach" => (62, 2600),
                "impact" => (74, 1100),
                "alarm" => (610, 2200),
                "final" => (392, 2900),
                "confirm" => (740, 850),
                _ => (210, 620)
            };

            var path = Path.Combine(_folder, cue + ".wav");
            if (!File.Exists(path))
                CreateWave(path, cue, frequency, milliseconds);

            // SoundPlayer.Play() is asynchronous. Keep the player alive until the
            // sequence is reset or the window is closed; disposing it immediately
            // can truncate playback on some systems.
            var player = new SoundPlayer(path);
            player.Load();
            lock (_gate)
                _players.Add(player);
            player.Play();
        }
        catch
        {
            // Audio is optional; visuals and captions must never stop the experience.
        }
    }

    public void StopAll()
    {
        lock (_gate)
        {
            foreach (var player in _players)
            {
                try { player.Stop(); }
                catch { }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        lock (_gate)
        {
            foreach (var player in _players)
            {
                try
                {
                    player.Stop();
                    player.Dispose();
                }
                catch { }
            }

            _players.Clear();
        }
    }

    private static void CreateWave(string path, string cue, int baseFrequency, int milliseconds)
    {
        const int sampleRate = 44100;
        const short bitsPerSample = 16;
        var sampleCount = sampleRate * milliseconds / 1000;
        var random = new Random(cue.GetHashCode(StringComparison.Ordinal));
        var temporaryPath = path + ".tmp";

        using (var stream = File.Create(temporaryPath))
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: false))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + sampleCount * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write(bitsPerSample);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(sampleCount * 2);

            for (var i = 0; i < sampleCount; i++)
            {
                var t = i / (double)sampleRate;
                var progress = i / (double)sampleCount;
                var noise = random.NextDouble() * 2 - 1;
                double signal;

                switch (cue)
                {
                    case "breach":
                    {
                        var sweep = 112 - 64 * progress + 10 * Math.Sin(2 * Math.PI * 1.7 * t);
                        signal = Math.Sin(2 * Math.PI * sweep * t) * 0.48
                               + Math.Sin(2 * Math.PI * 47 * t) * 0.28
                               + noise * 0.20 * (1 - progress * 0.6);
                        break;
                    }
                    case "impact":
                    {
                        var transient = Math.Exp(-t * 5.5);
                        signal = Math.Sin(2 * Math.PI * 58 * t) * 0.58 * transient
                               + Math.Sin(2 * Math.PI * 117 * t) * 0.20 * transient
                               + noise * 0.42 * Math.Exp(-t * 12);
                        break;
                    }
                    case "alarm":
                    {
                        var sweep = baseFrequency + 260 * Math.Sin(2 * Math.PI * 0.82 * t);
                        signal = Math.Sin(2 * Math.PI * sweep * t) * 0.55
                               + Math.Sin(2 * Math.PI * (sweep * 1.5) * t) * 0.13;
                        break;
                    }
                    case "final":
                    {
                        var note = progress < 0.25 ? 392 : progress < 0.5 ? 494 : progress < 0.75 ? 587 : 784;
                        signal = Math.Sin(2 * Math.PI * note * t) * 0.42
                               + Math.sin(2 * Math.PI * (note * 2) * t) * 0.10;
                        break;
                    }
                    case "confirm":
                        signal = Math.Sin(2 * Math.PI * baseFrequency * t) * 0.42
                               + Math.Sin(2 * Math.PI * (baseFrequency * 1.5) * t) * 0.12;
                        break;
                    default:
                        signal = Math.Sin(2 * Math.PI * baseFrequency * t) * 0.48
                               + Math.Sin(2 * Math.PI * (baseFrequency * 1.25) * t) * 0.12;
                        break;
                }

                var attack = Math.Min(1, t / 0.035);
                var release = Math.Min(1, (milliseconds / 1000d - t) / 0.16);
                var envelope = Math.Max(0, attack) * Math.Max(0, release);
                var sample = Math.Clamp(signal * envelope * 0.72, -1, 1);
                writer.Write((short)(sample * short.MaxValue));
            }
        }

        File.Move(temporaryPath, path, overwrite: true);
    }
}