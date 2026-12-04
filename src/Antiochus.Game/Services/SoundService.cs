using System.IO;
using System.Media;
using System.Text;

namespace Antiochus.Game.Services;

public sealed class SoundService : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Antiochus20Audio_Cinematic");
    private readonly List<SoundPlayer> _players = [];
    private readonly object _gate = new();
    private bool _disposed;

    private static readonly (string Name, int DurationMs)[] Cues =
    [
        ("whoosh", 1250), ("static", 1700), ("siren", 2300),
        ("impact", 1450), ("crash", 2100), ("explosion", 3200),
        ("reveal", 3900), ("pulse", 750), ("final", 3000), ("confirm", 650)
    ];

    public SoundService()
    {
        Directory.CreateDirectory(_folder);
        foreach (var cue in Cues)
        {
            var path = Path.Combine(_folder, cue.Name + ".wav");
            if (!File.Exists(path))
                CreateWave(path, cue.Name, cue.DurationMs);
        }
    }

    public void Play(string cue)
    {
        if (_disposed)
            return;

        try
        {
            var path = Path.Combine(_folder, cue + ".wav");
            if (!File.Exists(path))
                return;

            var player = new SoundPlayer(path);
            player.Load();

            lock (_gate)
            {
                _players.Add(player);
                while (_players.Count > 14)
                {
                    var old = _players[0];
                    _players.RemoveAt(0);
                    try { old.Stop(); old.Dispose(); } catch { }
                }
            }

            player.Play();
        }
        catch
        {
            // The audiovisual sequence must keep running even if Windows audio is unavailable.
        }
    }

    public void StopAll()
    {
        lock (_gate)
        {
            foreach (var player in _players)
            {
                try { player.Stop(); player.Dispose(); } catch { }
            }
            _players.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopAll();
    }

    private static void CreateWave(string path, string cue, int milliseconds)
    {
        const int sampleRate = 44100;
        var count = sampleRate * milliseconds / 1000;
        var random = new Random(StringComparer.Ordinal.GetHashCode(cue));
        var temp = path + ".tmp";
        var lowNoise = 0d;
        var highNoise = 0d;

        using (var stream = File.Create(temp))
        using (var writer = new BinaryWriter(stream, Encoding.ASCII))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + count * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(count * 2);

            for (var i = 0; i < count; i++)
            {
                var t = i / (double)sampleRate;
                var p = i / (double)count;
                var white = random.NextDouble() * 2 - 1;
                lowNoise += (white - lowNoise) * 0.018;
                highNoise += (white - highNoise) * 0.42;
                var rumble = Math.Sin(2 * Math.PI * (48 - 20 * p) * t + Math.Sin(t * 4) * 0.7);
                var snap = Math.Sin(2 * Math.PI * (1500 - 900 * p) * t);
                double signal;

                switch (cue)
                {
                    case "explosion":
                    case "crash":
                    case "impact":
                    {
                        var decay = cue == "explosion" ? 1.75 : cue == "crash" ? 2.8 : 4.8;
                        var tail = Math.Exp(-t * decay);
                        var transient = Math.Exp(-t * 13.5);
                        signal = rumble * 0.72 * tail
                               + lowNoise * 0.95 * Math.Exp(-t * 2.7)
                               + highNoise * 0.52 * transient
                               + snap * 0.18 * transient;
                        if (cue == "explosion")
                            signal += Math.Sin(2 * Math.PI * 31 * t) * 0.42 * Math.Exp(-t * 1.1);
                        break;
                    }
                    case "whoosh":
                    {
                        var swell = Math.Sin(Math.PI * Math.Min(1, p));
                        var sweep = 520 - 380 * p;
                        signal = highNoise * 0.85 * swell
                               + lowNoise * 0.45 * swell
                               + Math.Sin(2 * Math.PI * sweep * t) * 0.18 * swell;
                        break;
                    }
                    case "static":
                        signal = white * (0.28 + 0.62 * (random.NextDouble() > 0.76 ? 1 : 0))
                               + Math.Sign(Math.Sin(t * 83)) * 0.08;
                        break;
                    case "siren":
                    {
                        var sweep = 510 + 330 * Math.Sin(2 * Math.PI * 0.73 * t);
                        signal = Math.Sin(2 * Math.PI * sweep * t) * 0.58
                               + Math.Sin(2 * Math.PI * sweep * 0.5 * t) * 0.16;
                        break;
                    }
                    case "reveal":
                    {
                        var swell = Math.Min(1, p * 4) * Math.Min(1, (1 - p) * 3);
                        signal = Math.Sin(2 * Math.PI * 54 * t) * 0.48
                               + Math.Sin(2 * Math.PI * 81 * t) * 0.22
                               + Math.Sin(2 * Math.PI * 164 * t) * 0.12
                               + lowNoise * 0.26;
                        signal *= swell;
                        break;
                    }
                    case "final":
                    {
                        var note = p < 0.25 ? 392 : p < 0.5 ? 494 : p < 0.75 ? 587 : 784;
                        signal = Math.Sin(2 * Math.PI * note * t) * 0.42
                               + Math.Sin(2 * Math.PI * note * 2 * t) * 0.12
                               + lowNoise * 0.10;
                        break;
                    }
                    case "confirm":
                        signal = Math.Sin(2 * Math.PI * 740 * t) * 0.4
                               + Math.Sin(2 * Math.PI * 1110 * t) * 0.13;
                        break;
                    default:
                        signal = Math.Sin(2 * Math.PI * 185 * t) * 0.42 + lowNoise * 0.1;
                        break;
                }

                var attack = Math.Min(1, t / 0.018);
                var release = Math.Min(1, (milliseconds / 1000d - t) / 0.19);
                var envelope = Math.Max(0, attack) * Math.Max(0, release);
                var sample = Math.Clamp(signal * envelope * 0.68, -1, 1);
                writer.Write((short)(sample * short.MaxValue));
            }
        }

        File.Move(temp, path, overwrite: true);
    }
}