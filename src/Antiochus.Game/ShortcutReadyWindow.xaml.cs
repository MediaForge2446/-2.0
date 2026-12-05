using System.Windows;
using System.Windows.Input;

namespace Antiochus.Game;

public partial class ShortcutReadyWindow : Window
{
    public ShortcutReadyWindow()
    {
        InitializeComponent();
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