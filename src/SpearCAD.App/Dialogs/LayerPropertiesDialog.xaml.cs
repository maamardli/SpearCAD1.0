using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SpearCAD.App.Localization;
using SpearCAD.App.Themes;
using SpearCAD.Core.Layers;

namespace SpearCAD.App.Dialogs;

public sealed record LayerDialogResult(
    string Name,
    CadColor Color,
    double LineWeight,
    LineType LineType,
    bool IsAdaptiveColor);

public partial class LayerPropertiesDialog : Window
{
    private static readonly (CadColor Color, string Label)[] SwatchPalette =
    [
        (CadColor.FromRgb(255, 255, 255), "White (#FFFFFF)"),
        (CadColor.FromRgb(56, 189, 248),  "Cyan-Blue (#38BDF8)"),
        (CadColor.FromRgb(245, 158, 11),  "Amber (#F59E0B)"),
        (CadColor.FromRgb(34, 197, 94),   "Green (#22C55E)"),
        (CadColor.FromRgb(232, 121, 249), "Magenta (#E879F9)"),
        (CadColor.FromRgb(239, 68, 68),   "Red (#EF4444)"),
        (CadColor.FromRgb(167, 139, 250), "Violet (#A78BFA)"),
        (CadColor.FromRgb(45, 212, 191),  "Teal (#2DD4BF)"),
        (CadColor.FromRgb(251, 146, 60),  "Orange (#FB923C)"),
        (CadColor.FromRgb(250, 204, 21),  "Yellow (#FACC15)"),
        (CadColor.FromRgb(148, 163, 184), "Slate (#94A3B8)"),
        (CadColor.FromRgb(17, 24, 39),    "Dark Ink (#111827)")
    ];

    private static readonly double[] StandardLineWeights = [0.15, 0.20, 0.25, 0.35, 0.50];

    private readonly IReadOnlyCollection<string> _existingLayerNames;
    private readonly string? _originalLayerName;
    private readonly bool _isDefaultLayer;
    private readonly List<(CadColor Color, Border Border)> _swatchBorders = [];
    private CadColor _selectedColor;

    public LocalizationService Loc { get; }
    public string DialogTitle { get; }
    public LayerDialogResult? Result { get; private set; }

    public LayerPropertiesDialog(
        LocalizationService localization,
        IReadOnlyCollection<string> existingLayerNames,
        CadLayer? existingLayer = null)
    {
        Loc = localization;
        _existingLayerNames = existingLayerNames;
        _originalLayerName = existingLayer?.Name;
        _isDefaultLayer = existingLayer is not null &&
                          string.Equals(existingLayer.Name, CadLayer.DefaultLayerName, StringComparison.OrdinalIgnoreCase);

        DialogTitle = Loc[existingLayer is null ? "Dialog_Layer_TitleNew" : "Dialog_Layer_TitleEdit"];

        InitializeComponent();
        DataContext = this;
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);

        NameBox.Text = existingLayer?.Name ?? SuggestNewLayerName(existingLayerNames, Loc["Layer_DefaultPrefix"]);
        if (_isDefaultLayer)
        {
            NameBox.IsReadOnly = true;
            NameBox.Opacity = 0.7;
            NameBox.ToolTip = Loc["Tip_DefaultLayerProtected"];
        }

        _selectedColor = existingLayer?.Color ?? SwatchPalette[1].Color;
        AdaptiveColorBox.IsChecked = existingLayer?.IsAdaptiveColor == true;

        BuildColorSwatches();
        SelectSwatchVisual(_selectedColor);

        LineType initialLineType = existingLayer?.LineType ?? LineType.Continuous;
        ContinuousRadio.IsChecked = initialLineType == LineType.Continuous;
        DashedRadio.IsChecked = initialLineType == LineType.Dashed;
        CenterRadio.IsChecked = initialLineType == LineType.Center;

        PopulateLineWeights(existingLayer?.LineWeight ?? 0.25);

        Loaded += (_, _) =>
        {
            if (!_isDefaultLayer)
            {
                NameBox.Focus();
                NameBox.SelectAll();
            }
        };
    }

    private void BuildColorSwatches()
    {
        foreach ((CadColor color, string label) in SwatchPalette)
        {
            var innerBrush = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            innerBrush.Freeze();

            var inner = new Border
            {
                Background = innerBrush,
                CornerRadius = new CornerRadius(3),
                Height = 24,
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(0.5)
            };

            var outer = new Border
            {
                Padding = new Thickness(2),
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                Child = inner
            };

            var button = new Button
            {
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                ToolTip = label,
                Content = outer,
                Focusable = true
            };
            button.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, label);

            var template = new ControlTemplate(typeof(Button));
            template.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
            button.Template = template;

            CadColor captured = color;
            button.Click += (_, _) =>
            {
                _selectedColor = captured;
                AdaptiveColorBox.IsChecked = false;
                SelectSwatchVisual(captured);
            };
            button.GotKeyboardFocus += (_, _) => SelectSwatchVisual(captured);
            button.LostKeyboardFocus += (_, _) => SelectSwatchVisual(_selectedColor);

            _swatchBorders.Add((color, outer));
            ColorGrid.Children.Add(button);
        }
    }

    private void SelectSwatchVisual(CadColor color)
    {
        Brush accent = (Brush)FindResource("AccentBlueBrush");
        foreach ((CadColor swatchColor, Border border) in _swatchBorders)
        {
            border.BorderBrush = swatchColor == color ? accent : Brushes.Transparent;
        }
    }

    private void PopulateLineWeights(double initialWeight)
    {
        var weights = new List<double>(StandardLineWeights);
        if (!weights.Any(w => Math.Abs(w - initialWeight) < 1e-4))
        {
            weights.Add(initialWeight);
            weights.Sort();
        }

        int selectedIndex = 0;
        for (int i = 0; i < weights.Count; i++)
        {
            double w = weights[i];
            var item = new ComboBoxItem
            {
                Content = string.Format(CultureInfo.InvariantCulture, "{0:F2} mm", w),
                Tag = w
            };
            LineWeightCombo.Items.Add(item);

            if (Math.Abs(w - initialWeight) < 1e-4)
            {
                selectedIndex = i;
            }
        }

        LineWeightCombo.SelectedIndex = selectedIndex;
    }

    private static string SuggestNewLayerName(IReadOnlyCollection<string> existingNames, string prefix)
    {
        string safePrefix = string.IsNullOrWhiteSpace(prefix) ? "Layer" : prefix.Trim();
        int index = existingNames.Count;
        string candidate;
        do
        {
            candidate = $"{safePrefix}_{index}";
            index++;
        }
        while (existingNames.Any(n => string.Equals(n, candidate, StringComparison.OrdinalIgnoreCase)));

        return candidate;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        string trimmedName = _isDefaultLayer ? CadLayer.DefaultLayerName : NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            ShowValidationError(Loc["Error_LayerNameEmpty"]);
            return;
        }

        bool isDuplicate = _existingLayerNames.Any(n =>
            !string.Equals(n, _originalLayerName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(n, trimmedName, StringComparison.OrdinalIgnoreCase));
        if (isDuplicate)
        {
            ShowValidationError(Loc["Error_LayerNameDuplicate"]);
            return;
        }

        LineType lineType = CenterRadio.IsChecked == true
            ? LineType.Center
            : DashedRadio.IsChecked == true
                ? LineType.Dashed
                : LineType.Continuous;

        double lineWeight = LineWeightCombo.SelectedItem is ComboBoxItem { Tag: double w } ? w : 0.25;
        bool isAdaptive = AdaptiveColorBox.IsChecked == true;

        Result = new LayerDialogResult(trimmedName, _selectedColor, lineWeight, lineType, isAdaptive);
        DialogResult = true;
    }

    private void ShowValidationError(string message)
    {
        ValidationErrorText.Text = message;
        ValidationErrorText.Visibility = Visibility.Visible;
    }
}
