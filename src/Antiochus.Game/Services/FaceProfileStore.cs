using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Antiochus.Game.Services;

// The optional Samples property keeps old encrypted profiles readable.
// Profiles created by the new flow contain 12 independently captured templates.
public sealed record FaceProfile(
    string Nickname,
    float[] Embedding,
    DateTime EnrolledUtc,
    float[][]? Samples = null)
{
    [JsonIgnore]
    public bool HasReliableSamples => Samples is { Length: >= 12 };

    [JsonIgnore]
    public string ProfileStatus => HasReliableSamples
        ? "זיהוי פעיל"
        : "נדרש רישום מחדש";
}

public sealed class FaceProfileStore
{
    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Antiochus20", "team-profiles.dat");

    public IReadOnlyList<FaceProfile> Load()
    {
        try
        {
            if (!File.Exists(_path))
                return [];

            var protectedBytes = File.ReadAllBytes(_path);
            var json = ProtectedData.Unprotect(
                protectedBytes, null, DataProtectionScope.CurrentUser);

            return JsonSerializer.Deserialize<List<FaceProfile>>(json) ?? [];
        }
        catch (CryptographicException)
        {
            // A profile file protected for another Windows account is never imported.
            return [];
        }
        catch (IOException)
        {
            return [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void Save(IEnumerable<FaceProfile> profiles)
    {
        var folder = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(folder);

        var json = JsonSerializer.SerializeToUtf8Bytes(profiles);
        var protectedBytes = ProtectedData.Protect(
            json, null, DataProtectionScope.CurrentUser);

        var temp = _path + ".tmp";
        File.WriteAllBytes(temp, protectedBytes);
        File.Move(temp, _path, true);
    }

    public void DeleteAll()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }
}
