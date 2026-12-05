using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Antiochus.Game.Services;

public static class ShortcutService
{
    public static string CreateDesktopShortcut()
    {
        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            throw new InvalidOperationException("לא ניתן לזהות את קובץ ההפעלה של המשחק.");

        var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktopPath))
            desktopPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");

        Directory.CreateDirectory(desktopPath);
        var shortcutPath = Path.Combine(desktopPath, "משחק חנוכה.lnk");

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("שירות קיצורי הדרך של Windows אינו זמין.");

        object shellObject = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("לא ניתן להפעיל את שירות קיצורי הדרך של Windows.");

        object? shortcutObject = null;
        try
        {
            dynamic shell = shellObject;
            shortcutObject = shell.CreateShortcut(shortcutPath);
            dynamic shortcut = shortcutObject;

            shortcut.TargetPath = executablePath;
            shortcut.Arguments = "--launch-game";
            shortcut.WorkingDirectory = Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory;
            shortcut.Description = "משחק חנוכה — מבצע האור האחרון";
            shortcut.IconLocation = $"{executablePath},0";
            shortcut.WindowStyle = 1;
            shortcut.Save();

            return shortcutPath;
        }
        finally
        {
            if (shortcutObject is not null && Marshal.IsComObject(shortcutObject))
                Marshal.FinalReleaseComObject(shortcutObject);

            if (Marshal.IsComObject(shellObject))
                Marshal.FinalReleaseComObject(shellObject);
        }
    }
}