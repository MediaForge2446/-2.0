using System.IO;

namespace Antiochus.Game.Services;

/// <summary>
/// Writes diagnostic exceptions without recording camera frames, face vectors,
/// profile PINs, or other biometric material.
/// </summary>
public static class CrashDiagnostics
{
    private static readonly object Sync = new();

    public static string LogFilePath
    {
        get
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Antiochus20", "logs");
            return Path.Combine(folder, "game-diagnostics.log");
        }
    }

    public static void Write(string source, Exception exception)
    {
        try
        {
            var entry = $"""
                [{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {source}
                {exception}
                
                """;

            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);
                File.AppendAllText(LogFilePath, entry);
            }
        }
        catch
        {
            // Diagnostics must never cause a second failure in the game.
        }
    }

    public static void WriteMessage(string source, string message)
    {
        try
        {
            var entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {source}: {message}{Environment.NewLine}";
            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);
                File.AppendAllText(LogFilePath, entry);
            }
        }
        catch
        {
            // Diagnostics must never cause a second failure in the game.
        }
    }
}
