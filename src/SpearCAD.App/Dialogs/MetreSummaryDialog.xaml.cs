using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using SpearCAD.App.Localization;
using SpearCAD.App.Themes;
using SpearCAD.Core.Analysis;

namespace SpearCAD.App.Dialogs;

public sealed class MetreDisplayRow
{
    public required string LayerName { get; init; }
    public required Brush SwatchBrush { get; init; }
    public required string EntityCountText { get; init; }
    public required string LengthText { get; init; }
    public required string ClosedAreaText { get; init; }
    public required string HatchedAreaText { get; init; }
}

public partial class MetreSummaryDialog : Window
{
    private readonly QuantityTakeoffReport _report;
    private readonly string _suggestedBaseName;

    public LocalizationService Loc { get; }
    public IReadOnlyList<MetreDisplayRow> DisplayRows { get; }
    public bool HasRows => DisplayRows.Count > 0;
    public string TotalEntitiesText { get; }
    public string TotalLengthText { get; }
    public string TotalClosedAreaText { get; }
    public string TotalHatchedAreaText { get; }

    public MetreSummaryDialog(
        LocalizationService localization,
        QuantityTakeoffReport report,
        string suggestedBaseName = "SpearCAD_Metre")
    {
        Loc = localization;
        _report = report;
        _suggestedBaseName = suggestedBaseName;

        DisplayRows = report.Rows.Select(r =>
        {
            var brush = new SolidColorBrush(Color.FromArgb(r.LayerColor.A, r.LayerColor.R, r.LayerColor.G, r.LayerColor.B));
            brush.Freeze();
            return new MetreDisplayRow
            {
                LayerName = r.LayerName,
                SwatchBrush = brush,
                EntityCountText = r.EntityCount.ToString(CultureInfo.InvariantCulture),
                LengthText = string.Format(CultureInfo.InvariantCulture, "{0:F2} m", r.TotalLengthMeters),
                ClosedAreaText = string.Format(CultureInfo.InvariantCulture, "{0:F2} m²", r.ClosedAreaSquareMeters),
                HatchedAreaText = string.Format(CultureInfo.InvariantCulture, "{0:F2} m²", r.HatchedAreaSquareMeters)
            };
        }).ToList();

        TotalEntitiesText = report.TotalEntities.ToString(CultureInfo.InvariantCulture);
        TotalLengthText = string.Format(CultureInfo.InvariantCulture, "{0:F2} m", report.GrandTotalLengthMeters);
        TotalClosedAreaText = string.Format(CultureInfo.InvariantCulture, "{0:F2} m²", report.GrandTotalClosedAreaSquareMeters);
        TotalHatchedAreaText = string.Format(CultureInfo.InvariantCulture, "{0:F2} m²", report.GrandTotalHatchedAreaSquareMeters);

        InitializeComponent();
        DataContext = this;
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        var sb = new StringBuilder();
        sb.Append(Loc["Dialog_Metre_ColLayer"]).Append('\t')
          .Append(Loc["Dialog_Metre_ColCount"]).Append('\t')
          .Append(Loc["Dialog_Metre_ColLength"]).Append('\t')
          .Append(Loc["Dialog_Metre_ColClosedArea"]).Append('\t')
          .Append(Loc["Dialog_Metre_ColHatchedArea"]).AppendLine();

        foreach (LayerQuantityRow r in _report.Rows)
        {
            sb.Append(r.LayerName).Append('\t')
              .Append(r.EntityCount.ToString(CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.TotalLengthMeters.ToString("F2", CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.ClosedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).Append('\t')
              .Append(r.HatchedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).AppendLine();
        }

        sb.Append(Loc["Dialog_Metre_Total"]).Append('\t')
          .Append(_report.TotalEntities.ToString(CultureInfo.InvariantCulture)).Append('\t')
          .Append(_report.GrandTotalLengthMeters.ToString("F2", CultureInfo.InvariantCulture)).Append('\t')
          .Append(_report.GrandTotalClosedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).Append('\t')
          .Append(_report.GrandTotalHatchedAreaSquareMeters.ToString("F2", CultureInfo.InvariantCulture)).AppendLine();

        Clipboard.SetText(sb.ToString());
        FeedbackText.Text = Loc["Dialog_Metre_Copied"];
    }

    private void OnExportCsvClick(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = Loc["File_CsvFilter"],
            DefaultExt = ".csv",
            FileName = $"{_suggestedBaseName}_Metre.csv",
            AddExtension = true
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var headers = new QuantityCsvHeaders(
                Layer: Loc["Dialog_Metre_ColLayer"],
                Entities: Loc["Dialog_Metre_ColCount"],
                LinearLengthM: Loc["Dialog_Metre_ColLength"],
                ClosedAreaM2: Loc["Dialog_Metre_ColClosedArea"],
                HatchedAreaM2: Loc["Dialog_Metre_ColHatchedArea"],
                TotalRowLabel: Loc["Dialog_Metre_Total"]);

            QuantityTakeoffEngine.SaveCsvToFile(_report, dialog.FileName, headers);
            FeedbackText.Text = Loc.Format("Dialog_Metre_CsvSaved", Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                Loc.Format("Error_ExportFailed", ex.Message),
                Loc["Error_DialogTitle"],
                MessageBoxButton.OK,
                MessageBoxImage.Error,
                MessageBoxResult.OK,
                Loc.CurrentLanguage == "ar"
                    ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign
                    : MessageBoxOptions.None);
        }
    }
}
