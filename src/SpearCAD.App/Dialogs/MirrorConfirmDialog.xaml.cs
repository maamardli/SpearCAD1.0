using SpearCAD.App.Localization;
using SpearCAD.App.Themes;
using System.Windows;
using System.Windows.Input;

namespace SpearCAD.App.Dialogs;

public partial class MirrorConfirmDialog : Window
{
    public LocalizationService Loc { get; }

    /// <summary>
    /// Null if cancelled, false if source entities should be kept, true if source entities should be erased.
    /// </summary>
    public bool? EraseSource { get; private set; }

    public MirrorConfirmDialog(LocalizationService localization)
    {
        Loc = localization;
        InitializeComponent();
        DataContext = this;
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);
    }

    private void OnKeepClick(object sender, RoutedEventArgs e)
    {
        EraseSource = false;
        DialogResult = true;
    }

    private void OnEraseClick(object sender, RoutedEventArgs e)
    {
        EraseSource = true;
        DialogResult = true;
    }

    private void OnDialogKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Y or Key.O)
        {
            EraseSource = true;
            DialogResult = true;
            e.Handled = true;
        }
        else if (e.Key == Key.N)
        {
            EraseSource = false;
            DialogResult = true;
            e.Handled = true;
        }
    }
}
