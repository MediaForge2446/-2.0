using System.IO;
using System.Text;
using System.Windows.Media;

namespace Antiochus.Game.Services;

public sealed class SoundService : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "Antiochus20Audio_MixV4");
    private readonly List<PlayerEntry> _players = [];
    private readonly object _gate = new();
    private readonly Task _prepareTask;
    private bool _disposed;

    private sealed record PlayerEntry(string Cue, MediaPlayer Player, bool Loop);

    private static readonly (string Name, int DurationMs)[] Effects =
    [
        ("whoosh", 1900), ("static", 2100), ("siren", 2800),
        ("impact", 1900), ("crash", 2600), ("explosion", 4400),
        ("reveal", 5200), ("glitch", 720), ("pulse", 950),
        ("restore", 5600), ("restoreTick", 650), ("heartbeat", 900),
        ("success", 4800), ("final", 4700), ("confirm", 850),
        ("riser", 2700), ("turbine", 3400)
    ];

    // Mixkit Free SFX assets are downloaded into the published package by GitHub Actions.
    // If a file is absent, the generated local WAV remains the safe offline fallback.
    private static readonly IReadOnlyDictionary<string, string> PremiumAssets =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ambience"] = "mixkit-scifi-computer-ambience.mp3",
            ["whoosh"] = "mixkit-whoosh-big.mp3",
            ["static"] = "mixkit-glitch-static.mp3",
            ["impact"] = "mixkit-impact-deep-whoosh.mp3",
            ["crash"] = "mixkit-impact-epic-trailer.mp3",
            ["explosion"] = "mixkit-impact-movie-intro.mp3",
            ["reveal"] = "mixkit-riser-drama.mp3",
            ["glitch"] = "mixkit-glitch-virtual.mp3",
            ["pulse"] = "mixkit-sweep-digital.mp3",
            ["restore"] = "mixkit-power-up-electronic.mp3",
            ["restoreTick"] = "mixkit-ui-confirm-bleep.mp3",
            ["heartbeat"] = "mixkit-heartbeat-single.mp3",
            ["success"] = "mixkit-shimmer-sparkle.mp3",
            ["final"] = "mixkit-ui-success.mp3",
            ["confirm"] = "mixkit-ui-confirm-tone.mp3",
            ["riser"] = "mixkit-riser-synth.mp3",
            ["turbine"] = "mixkit-power-up-static.mp3"
        };

    public SoundService()
    {
        Directory.CreateDirectory(_folder);
        _prepareTask = Task.Run(PrepareAudioFiles);
    }

    private void PrepareAudioFiles()
    {
        foreach (var effect in Effects)
        {
            var path = Path.Combine(_folder, effect.Name + ".wav");
            if (!File.Exists(path))
                CreateEffect(path, effect.Name, effect.DurationMs);
        }

        var ambiencePath = Path.Combine(_folder, "ambience.wav");
        if (!File.Exists(ambiencePath))
            CreateAmbience(ambiencePath);
    }

    public async Task PlayAsync(string cue, double volume = 0.7, bool loop = false)
    {
        try
        {
            await _prepareTask;
            if (_disposed)
                return;

            var path = ResolvePlaybackPath(cue);
            if (path is null || !File.Exists(path))
                return;

            var player = new MediaPlayer
            {
                Volume = Math.Clamp(volume, 0, 1)
            };

            player.MediaOpened += (_, _) =>
            {
                try { player.Play(); }
                catch { Release(player); }
            };

            player.MediaEnded += (_, _) =>
            {
                if (loop && !_disposed)
                {
                    try
                    {
                        player.Position = TimeSpan.Zero;
                        player.Play();
                    }
                    catch { Release(player); }
                }
                else
                {
                    Release(player);
                }
            };

            player.MediaFailed += (_, _) => Release(player);

            lock (_gate)
                _players.Add(new PlayerEntry(cue, player, loop));

            player.Open(new Uri(path, UriKind.Absolute));
        }
        catch
        {
            // Audio is optional. Visual storytelling and captions continue without it.
        }
    }

    private string? ResolvePlaybackPath(string cue)
    {
        if (PremiumAssets.TryGetValue(cue, out var assetName))
        {
            var premiumPath = Path.Combine(
                AppContext.BaseDirectory, "Assets", "Sfx", assetName);

            if (File.Exists(premiumPath))
                return premiumPath;
        }

        // Generated WAV cues make the game fully playable without a network connection
        // and keep the app resilient if a third-party asset is unavailable.
        var fallbackPath = Path.Combine(_folder, cue + ".wav");
        return File.Exists(fallbackPath) ? fallbackPath : null;
    }

    public void SetVolume(string cue, double volume)
    {
        lock (_gate)
        {
            foreach (var entry in _players.Where(entry => entry.Cue == cue))
            {
                try { entry.Player.Volume = Math.Clamp(volume, 0, 1); }
                catch { }
            }
        }
    }

    public void Stop(string cue)
    {
        List<MediaPlayer> toStop;
        lock (_gate)
        {
            toStop = _players
                .Where(entry => entry.Cue == cue)
                .Select(entry => entry.Player)
                .ToList();
            _players.RemoveAll(entry => entry.Cue == cue);
        }

        foreach (var player in toStop)
        {
            try { player.Stop(); player.Close(); }
            catch { }
        }
    }

    private void Release(MediaPlayer player)
    {
        lock (_gate)
            _players.RemoveAll(entry => ReferenceEquals(entry.Player, player));

        try { player.Stop(); player.Close(); }
        catch { }
    }

    public void StopAll()
    {
        List<MediaPlayer> toStop;
        lock (_gate)
        {
            toStop = _players.Select(entry => entry.Player).ToList();
            _players.Clear();
        }

        foreach (var player in toStop)
        {
            try { player.Stop(); player.Close(); }
            catch { }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        StopAll();
    }

    private static void CreateEffect(string path, string cue, int milliseconds)
    {
        const int sampleRate = 44100;
        var sampleCount = sampleRate * milliseconds / 1000;
        var random = new Random(StringComparer.Ordinal.GetHashCode(cue));
        var temp = path + ".tmp";
        var lowNoise = 0d;
        var midNoise = 0d;
        var highNoise = 0d;

        using (var stream = File.Create(temp))
        using (var writer = new BinaryWriter(stream, Encoding.ASCII))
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
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(sampleCount * 2);

            for (var i = 0; i < sampleCount; i++)
            {
                var t = i / (double)sampleRate;
                var p = i / (double)sampleCount;
                var white = random.NextDouble() * 2 - 1;
                lowNoise += (white - lowNoise) * 0.012;
                midNoise += (white - midNoise) * 0.12;
                highNoise += (white - highNoise) * 0.55;

                var sub = Math.Sin(2 * Math.PI * 42 * t + Math.Sin(t * 2.7) * 0.5);
                var metallic = Math.Sin(2 * Math.PI * (180 + 520 * p) * t);
                double signal;

                switch (cue)
                {
                    case "whoosh":
                    {
                        var swell = Math.Pow(Math.Sin(Math.PI * p), 1.15);
                        var sweep = 130 + 680 * p;
                        signal = highNoise * 0.65 * swell
                               + midNoise * 0.38 * swell
                               + lowNoise * 0.18 * swell
                               + Math.Sin(2 * Math.PI * sweep * t) * 0.16 * swell;
                        break;
                    }
                    case "static":
                        signal = white * 0.42
                               + Math.Sign(Math.Sin(t * 93)) * 0.08
                               + highNoise * 0.28
                               + (random.NextDouble() > 0.985 ? (random.NextDouble() * 2 - 1) * 0.75 : 0);
                        break;
                    case "siren":
                    {
                        var sweep = 520 + 360 * Math.Sin(2 * Math.PI * 0.78 * t);
                        signal = Math.Sin(2 * Math.PI * sweep * t) * 0.56
                               + Math.Sin(2 * Math.PI * sweep * 0.5 * t) * 0.24
                               + highNoise * 0.09;
                        break;
                    }
                    case "impact":
                    case "crash":
                    case "explosion":
                    {
                        var decay = cue == "explosion" ? 1.35 : cue == "crash" ? 2.2 : 3.6;
                        var tail = Math.Exp(-t * decay);
                        var transient = Math.Exp(-t * 14);
                        var bassFrequency = cue == "explosion" ? 30 : cue == "crash" ? 37 : 48;
                        signal = Math.Sin(2 * Math.PI * bassFrequency * t + Math.Sin(t * 8) * 0.85) * 0.66 * tail
                               + lowNoise * 1.05 * Math.Exp(-t * 2.1)
                               + midNoise * 0.34 * transient
                               + highNoise * 0.66 * transient
                               + metallic * 0.17 * transient;
                        if (cue == "explosion")
                            signal += Math.Sin(2 * Math.PI * 23 * t) * 0.45 * Math.Exp(-t * 0.72);
                        break;
                    }
                    case "reveal":
                    {
                        var swell = Math.Min(1, p * 3.7) * Math.Min(1, (1 - p) * 2.8);
                        var chord = Math.Sin(2 * Math.PI * 48 * t)
                                  + Math.Sin(2 * Math.PI * 64 * t) * 0.62
                                  + Math.Sin(2 * Math.PI * 96 * t) * 0.34;
                        signal = chord * 0.30 * swell + lowNoise * 0.25 * swell
                               + Math.Sin(2 * Math.PI * (140 + 210 * p) * t) * 0.12 * swell;
                        break;
                    }
                    case "glitch":
                    {
                        var pulse = Math.Sin(2 * Math.PI * (190 + (i % 1700) * 0.38) * t);
                        var stutter = (i / 800) % 2 == 0 ? 1 : 0.16;
                        signal = (pulse * 0.38 + highNoise * 0.7 + white * 0.18) * stutter;
                        break;
                    }
                    case "pulse":
                        signal = Math.Sin(2 * Math.PI * 95 * t) * 0.32
                               + Math.Sin(2 * Math.PI * 190 * t) * 0.15
                               + lowNoise * 0.10;
                        break;
                    case "restore":
                    {
                        var rise = 46 + 62 * p;
                        var swell = Math.Min(1, p * 5) * Math.Min(1, (1 - p) * 2.6);
                        var chord = Math.Sin(2 * Math.PI * rise * t)
                                  + Math.Sin(2 * Math.PI * rise * 1.5 * t) * 0.58
                                  + Math.Sin(2 * Math.PI * rise * 2.0 * t) * 0.28;
                        signal = chord * 0.34 * swell
                               + lowNoise * 0.14 * swell
                               + Math.Sin(2 * Math.PI * (260 + 420 * p) * t) * 0.10 * swell;
                        break;
                    }
                    case "restoreTick":
                    {
                        var decay = Math.Exp(-t * 6.5);
                        signal = Math.Sin(2 * Math.PI * 880 * t) * 0.30 * decay
                               + Math.Sin(2 * Math.PI * 1320 * t) * 0.22 * decay
                               + Math.Sin(2 * Math.PI * 55 * t) * 0.12 * decay;
                        break;
                    }
                    case "heartbeat":
                    {
                        var phase = t % 0.86;
                        var first = Math.Exp(-Math.Pow((phase - 0.09) / 0.065, 2));
                        var second = Math.Exp(-Math.Pow((phase - 0.30) / 0.08, 2));
                        var pulse = first * 0.88 + second * 0.56;
                        signal = Math.Sin(2 * Math.PI * 48 * t) * 0.45 * pulse
                               + lowNoise * 0.22 * pulse;
                        break;
                    }
                    case "success":
                    {
                        var note = p < 0.22 ? 392 : p < 0.44 ? 494 : p < 0.68 ? 587 : 784;
                        var swell = Math.Min(1, p * 4) * Math.Min(1, (1 - p) * 3);
                        signal = Math.Sin(2 * Math.PI * note * t) * 0.43
                               + Math.Sin(2 * Math.PI * note * 1.5 * t) * 0.20
                               + Math.Sin(2 * Math.PI * note * 2 * t) * 0.12
                               + Math.Sin(2 * Math.PI * 49 * t) * 0.14 * swell;
                        break;
                    }
                    case "final":
                    {
                        var note = p < 0.25 ? 392 : p < 0.5 ? 494 : p < 0.75 ? 587 : 784;
                        signal = Math.Sin(2 * Math.PI * note * t) * 0.42
                               + Math.Sin(2 * Math.PI * note * 2 * t) * 0.15
                               + Math.Sin(2 * Math.PI * 49 * t) * 0.18;
                        break;
                    }
                    case "confirm":
                        signal = Math.Sin(2 * Math.PI * 740 * t) * 0.38
                               + Math.Sin(2 * Math.PI * 1110 * t) * 0.16;
                        break;
                    default:
                        signal = sub * 0.26 + highNoise * 0.12;
                        break;
                }

                var attack = Math.Min(1, t / 0.02);
                var release = Math.Min(1, (milliseconds / 1000d - t) / 0.20);
                var envelope = Math.Max(0, attack) * Math.Max(0, release);
                var sample = Math.Clamp(signal * envelope * 0.72, -1, 1);
                writer.Write((short)(sample * short.MaxValue));
            }
        }

        File.Move(temp, path, overwrite: true);
    }

    private static void CreateAmbience(string path)
    {
        const int sampleRate = 22050;
        const int seconds = 20;
        const short channels = 2;
        var frameCount = sampleRate * seconds;
        var random = new Random(20261205);
        var lowNoise = 0d;
        var temp = path + ".tmp";

        using (var stream = File.Create(temp))
        using (var writer = new BinaryWriter(stream, Encoding.ASCII))
        {
            writer.Write(Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + frameCount * channels * 2);
            writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write(channels);
            writer.Write(sampleRate);
            writer.Write(sampleRate * channels * 2);
            writer.Write((short)(channels * 2));
            writer.Write((short)16);
            writer.Write(Encoding.ASCII.GetBytes("data"));
            writer.Write(frameCount * channels * 2);

            for (var i = 0; i < frameCount; i++)
            {
                var t = i / (double)sampleRate;
                var white = random.NextDouble() * 2 - 1;
                lowNoise += (white - lowNoise) * 0.008;

                var drone = Math.Sin(2 * Math.PI * 38 * t) * 0.15
                          + Math.Sin(2 * Math.PI * 55 * t + Math.Sin(2 * Math.PI * 0.1 * t) * 0.45) * 0.095
                          + Math.Sin(2 * Math.PI * 82.4 * t) * 0.045
                          + Math.Sin(2 * Math.PI * 110 * t) * 0.022;
                var atmosphere = drone + lowNoise * 0.045
                               + Math.Sin(2 * Math.PI * 0.17 * t) * 0.025;
                var pan = Math.Sin(2 * Math.PI * 0.07 * t) * 0.12;
                var left = Math.Clamp(atmosphere * (0.82 - pan), -1, 1);
                var right = Math.Clamp(atmosphere * (0.82 + pan), -1, 1);

                writer.Write((short)(left * short.MaxValue));
                writer.Write((short)(right * short.MaxValue));
            }
        }

        File.Move(temp, path, overwrite: true);
    }
}