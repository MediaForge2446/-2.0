using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Antiochus.Game.Services;

public sealed record FaceProfile(
    string Nickname,
    float[] Embedding,
    DateTime EnrolledUtc,
    float[][]? Samples = null,
    string? PinSalt = null,
    string? PinHash = null)
{
    [JsonIgnore]
    public bool HasFaceTemplates =>
        Embedding is { Length: 128 } &&
        Samples is { Length: >= 12 } &&
        Samples.All(sample => sample is { Length: 128 });

    [JsonIgnore]
    public bool HasPin =>
        !string.IsNullOrWhiteSpace(PinSalt) &&
        !string.IsNullOrWhiteSpace(PinHash);

    [JsonIgnore]
    public bool IsReady => HasFaceTemplates;

    [JsonIgnore]
    public string ProfileStatus => HasFaceTemplates
        ? (HasPin ? "זיהוי פנים פעיל · קוד גיבוי זמין" : "זיהוי פנים פעיל · קוד גיבוי לא הוגדר")
        : "נדרש רישום פנים מחדש";
}

public static class FaceProfilePin
{
    private const int Iterations = 180_000;
    private const int SaltLength = 16;
    private const int HashLength = 32;

    public static (string Salt, string Hash) Create(string pin)
    {
        if (!IsValid(pin))
            throw new ArgumentException("הקוד האישי חייב להכיל בדיוק 6 ספרות.", nameof(pin));

        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            pin, salt, Iterations, HashAlgorithmName.SHA256, HashLength);

        return (Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public static bool Verify(string pin, FaceProfile profile)
    {
        if (!IsValid(pin) || !profile.HasPin)
            return false;

        try
        {
            var salt = Convert.FromBase64String(profile.PinSalt!);
            var expected = Convert.FromBase64String(profile.PinHash!);
            if (salt.Length != SaltLength || expected.Length != HashLength)
                return false;

            var actual = Rfc2898DeriveBytes.Pbkdf2(
                pin, salt, Iterations, HashAlgorithmName.SHA256, HashLength);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static string CreateRecoveryCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static bool IsValid(string? pin) =>
        pin is { Length: 6 } && pin.All(character => character is >= '0' and <= '9');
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

            var loaded = JsonSerializer.Deserialize<List<FaceProfile>>(json);
            return loaded?.Where(profile => profile is not null).ToList() ?? [];
        }
        catch (Exception ex) when (
            ex is CryptographicException or IOException or JsonException or
            UnauthorizedAccessException or System.Security.SecurityException)
        {
            // A profile file protected for another Windows account is never imported.
            // Log the actual reason instead of allowing the authentication window
            // to fail while loading the saved team.
            CrashDiagnostics.Write("Face profile store load", ex);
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
