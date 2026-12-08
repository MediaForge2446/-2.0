using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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
        var iconPath = CreateHanukkahIcon();

        // Normal play: full two-minute intro, then team registration.
        var normalPath = Path.Combine(desktopPath, "משחק חנוכה.lnk");
        CreateShortcutFile(
            executablePath,
            iconPath,
            Path.Combine(desktopPath, "Antiochus20-Game-Shortcut.tmp.lnk"),
            normalPath,
            "--launch-game",
            "משחק חנוכה — מבצע האור האחרון");

        // Test mode: opens the team camera screen directly, skipping the intro.
        var testPath = Path.Combine(desktopPath, "בדיקת משחק חנוכה.lnk");
        CreateShortcutFile(
            executablePath,
            iconPath,
            Path.Combine(desktopPath, "Antiochus20-Game-Test-Shortcut.tmp.lnk"),
            testPath,
            "--launch-game --test-mode --open-team",
            "בדיקת משחק חנוכה — פתיחה ישירה לאימות הצוות");

        return normalPath;
    }

    private static void CreateShortcutFile(
        string executablePath,
        string iconPath,
        string temporaryShortcutPath,
        string shortcutPath,
        string arguments,
        string description)
    {
        if (File.Exists(temporaryShortcutPath))
            File.Delete(temporaryShortcutPath);

        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("שירות קיצורי הדרך של Windows אינו זמין.");

        object shellObject = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("לא ניתן להפעיל את שירות קיצורי הדרך של Windows.");

        object? shortcutObject = null;
        try
        {
            dynamic shell = shellObject;
            shortcutObject = shell.CreateShortcut(temporaryShortcutPath);
            dynamic shortcut = shortcutObject;

            shortcut.TargetPath = executablePath;
            shortcut.Arguments = arguments;
            shortcut.WorkingDirectory = Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory;
            shortcut.Description = description;
            shortcut.IconLocation = $"{iconPath},0";
            shortcut.WindowStyle = 1;
            shortcut.Save();

            if (!File.Exists(temporaryShortcutPath))
                throw new IOException("Windows did not create the temporary shortcut file.");

            // Save as ASCII first, then rename through Unicode-aware .NET file APIs.
            File.Move(temporaryShortcutPath, shortcutPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryShortcutPath))
                    File.Delete(temporaryShortcutPath);
            }
            catch { }

            if (shortcutObject is not null && Marshal.IsComObject(shortcutObject))
                Marshal.FinalReleaseComObject(shortcutObject);

            if (Marshal.IsComObject(shellObject))
                Marshal.FinalReleaseComObject(shellObject);
        }
    }

    private static string CreateHanukkahIcon()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Antiochus20",
            "Assets");
        Directory.CreateDirectory(folder);

        var iconPath = Path.Combine(folder, "hanukkah-game.ico");
        var tempPath = iconPath + ".tmp";

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var bounds = new Rect(4, 4, 248, 248);
            var background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1),
                GradientStops =
                [
                    new GradientStop(Color.FromRgb(17, 36, 63), 0),
                    new GradientStop(Color.FromRgb(5, 12, 28), 0.55),
                    new GradientStop(Color.FromRgb(20, 29, 51), 1)
                ]
            };
            background.Freeze();

            var framePen = new Pen(new SolidColorBrush(Color.FromRgb(194, 143, 67)), 3);
            framePen.Freeze();
            dc.DrawRoundedRectangle(background, framePen, bounds, 47, 47);

            var glow = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.43),
                GradientOrigin = new Point(0.5, 0.43),
                RadiusX = 0.48,
                RadiusY = 0.48,
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(95, 239, 173, 79), 0),
                    new GradientStop(Color.FromArgb(22, 153, 119, 65), 0.55),
                    new GradientStop(Color.FromArgb(0, 20, 25, 39), 1)
                ]
            };
            glow.Freeze();
            dc.DrawEllipse(glow, null, new Point(128, 115), 103, 103);

            var gold = new Pen(new SolidColorBrush(Color.FromRgb(242, 190, 103)), 8)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            gold.Freeze();

            var candle = new Pen(new SolidColorBrush(Color.FromRgb(255, 228, 176)), 6)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            candle.Freeze();

            var center = new Point(128, 190);
            dc.DrawLine(gold, center, new Point(128, 65));
            dc.DrawLine(gold, new Point(128, 177), new Point(128, 211));
            dc.DrawLine(gold, new Point(86, 210), new Point(170, 210));
            dc.DrawLine(gold, new Point(86, 210), new Point(98, 220));
            dc.DrawLine(gold, new Point(170, 210), new Point(158, 220));

            for (var i = 0; i < 8; i++)
            {
                var x = 48 + i * (160d / 7);
                var distance = Math.Abs(3.5 - i);
                var connectionY = 120 + distance * 9.5;
                var candleTop = 68 + distance * 7.0;
                var branch = new Point(x, connectionY - 8);
                var trunk = new Point(128, connectionY);
                dc.DrawLine(gold, trunk, branch);
                dc.DrawLine(candle, branch, new Point(x, candleTop + 10));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(52, 255, 191, 100)),
                    null, new Point(x, candleTop + 1), 11, 15);
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 224, 160)),
                    null, new Point(x, candleTop - 1), 5, 8);
            }

            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 255, 190, 100)),
                null, new Point(128, 58), 16, 20);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 235, 184)),
                null, new Point(128, 58), 7, 11);

            var sparkle = new SolidColorBrush(Color.FromRgb(255, 222, 164));
            foreach (var point in new[]
            {
                new Point(48, 94), new Point(209, 98), new Point(71, 157),
                new Point(191, 156), new Point(84, 54), new Point(177, 54)
            })
            {
                dc.DrawLine(new Pen(sparkle, 2), new Point(point.X - 4, point.Y), new Point(point.X + 4, point.Y));
                dc.DrawLine(new Pen(sparkle, 2), new Point(point.X, point.Y - 4), new Point(point.X, point.Y + 4));
            }
        }

        var bitmap = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        var pngEncoder = new PngBitmapEncoder();
        pngEncoder.Frames.Add(BitmapFrame.Create(bitmap));

        using var pngStream = new MemoryStream();
        pngEncoder.Save(pngStream);
        var png = pngStream.ToArray();

        // Windows Vista and newer accept PNG-compressed image data inside an ICO entry.
        using (var iconStream = File.Create(tempPath))
        using (var writer = new BinaryWriter(iconStream))
        {
            writer.Write((short)0);        // ICONDIR reserved
            writer.Write((short)1);        // ICONDIR image type
            writer.Write((short)1);        // one image
            writer.Write((byte)0);         // 256 px width is encoded as zero
            writer.Write((byte)0);         // 256 px height is encoded as zero
            writer.Write((byte)0);         // no palette
            writer.Write((byte)0);         // reserved
            writer.Write((short)1);        // color planes
            writer.Write((short)32);       // bits per pixel
            writer.Write(png.Length);      // image byte count
            writer.Write(22);              // image data offset
            writer.Write(png);
        }

        File.Move(tempPath, iconPath, overwrite: true);
        return iconPath;
    }
}