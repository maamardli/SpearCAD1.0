using System.Globalization;
using System.Windows;
using SpearCAD.App.Localization;
using SpearCAD.App.Tools;

namespace SpearCAD.App.Dialogs;

public partial class TextInputDialog : Window
{
    public LocalizationService Loc { get; }
    public TextDialogInput? ResultInput { get; private set; }

    public TextInputDialog(LocalizationService localization, TextDialogInput? initial = null)
    {
        Loc = localization;
        InitializeComponent();
        DataContext = this;

        ContentBox.Text = initial?.Content ?? string.Empty;
        HeightBox.Text = (initial?.TextHeight ?? 0.30).ToString("0.00", CultureInfo.InvariantCulture);
        AngleBox.Text = (initial?.RotationDegrees ?? 0.0).ToString("0.#", CultureInfo.InvariantCulture);

        Loaded += (_, _) =>
        {
            ContentBox.Focus();
            ContentBox.SelectAll();
        };
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        string content = ContentBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(content))
        {
            ContentBox.Focus();
            return;
        }

        string hRaw = HeightBox.Text.Trim().Replace(',', '.');
        double height = double.TryParse(hRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedH) && parsedH >= 0.05
            ? parsedH
            : 0.30;

        string aRaw = AngleBox.Text.Trim().Replace(',', '.');
        double angle = double.TryParse(aRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedA) && double.IsFinite(parsedA)
            ? parsedA
            : 0.0;

        ResultInput = new TextDialogInput(content, height, angle);
        DialogResult = true;
    }
}
