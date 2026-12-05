using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using Antiochus.Game.Services;

namespace Antiochus.Game;

public partial class ShortcutReadyWindow : Window
{
    public ShortcutReadyWindow()
    {
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (NarrationService.HasHebrewVoice())
        {
            VoiceStatus.Text = "קריינות עברית זמינה. המשחק ישתמש בקול המותקן במחשב.";
            InstallVoiceButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            VoiceStatus.Text = "לא נמצא כרגע קול עברי. Windows כולל קול בשם Asaf — הוסיפו אותו בהגדרות, ואז לחצו שוב על הכפתור כדי לבדוק.";
        }
    }

    private void InstallVoice_Click(object sender, RoutedEventArgs e)
    {
        if (NarrationService.HasHebrewVoice())
        {
            VoiceStatus.Text = "מצוין — הקריינות העברית זמינה. המשחק ישתמש בקול Asaf.";
            InstallVoiceButton.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:easeofaccess-narrator")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "לא ניתן לפתוח את הגדרות קורא הטקסטים. אפשר לפתוח אותן ידנית דרך הגדרות Windows > נגישות > קורא טקסטים.\n\n" + ex.Message,
                "התקנת קול עברי",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
    }

    private void ShowDesktop_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.Enter)
        {
            Close();
            e.Handled = true;
        }
    }
}