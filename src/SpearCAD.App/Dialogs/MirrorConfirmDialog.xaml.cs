using System.Windows;
using System.Windows.Input;
using SpearCAD.App.Localization;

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
        if (e.Key == Key.Y)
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
