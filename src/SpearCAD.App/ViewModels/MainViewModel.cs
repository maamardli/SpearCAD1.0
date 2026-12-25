using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpearCAD.App.Commands;
using SpearCAD.App.Dialogs;
using SpearCAD.App.Export;
using SpearCAD.App.Localization;
using SpearCAD.App.Services;
using SpearCAD.App.Tools;
using SpearCAD.Core.Analysis;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Modify;
using SpearCAD.Core.Samples;
using SpearCAD.Core.Serialization;

namespace SpearCAD.App.ViewModels;

public enum UnsavedChangesChoice
{
    Save,
    Discard,
    Cancel
}

/// <summary>
/// Main MVVM ViewModel coordinating the active <see cref="CadDocument"/>, <see cref="CommandHistoryManager"/>,
/// layers, drawing/modify/annotation tools, multi-entity selection, drafting aids (F3/F7/F8),
/// file operations, and trilingual localization.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private static readonly CadColor[] ExtraLayerPalette =
    [
        CadColor.FromRgb(167, 139, 250),
        CadColor.FromRgb(45, 212, 191),
        CadColor.FromRgb(251, 146, 60),
        CadColor.FromRgb(248, 113, 113)
    ];

    private readonly Dictionary<string, IDrawingTool> _tools;
    private readonly OffsetTool _offsetTool;
    private readonly DimensionTool _dimensionTool;
    private readonly HatchTool _hatchTool;
    private readonly ArcTool _arcTool;
    private readonly CircleTool _circleTool;
    private readonly PolylineTool _polylineTool;
    private readonly FilletTool _filletTool;
    private readonly ChamferTool _chamferTool;
    private readonly ScaleTool _scaleTool;
    private readonly StretchTool _stretchTool;
    private readonly ArrayTool _arrayTool;
    private bool _showingLockedWarning;
    private bool _isStatusBannerError;
    private string? _sampleTitleKey;
    private string? _statusBannerMessage;
    private string _offsetDistanceText = "0.20";
    private string _hatchSpacingText = "0.15";
    private string _hatchAngleText = "0";
    private string _filletRadiusText = "0.20";
    private string _chamferDist1Text = "0.20";
    private string _chamferDist2Text = "0.20";
    private string _arrayRowsText = "2";
    private string _arrayColsText = "3";
    private string _arrayRowSpacingText = "1.00";
    private string _arrayColSpacingText = "1.00";
    private string _arrayPolarCountText = "6";
    private string _arrayPolarAngleText = "360";
    private bool _updatingOffsetText;
    private bool _updatingHatchText;
    private bool _updatingHatchAngleText;
    private bool _updatingFilletText;
    private bool _updatingChamferText;
    private bool _updatingArrayText;

    [ObservableProperty]
    private CadDocument _document;

    [ObservableProperty]
    private IDrawingTool _activeTool;

    [ObservableProperty]
    private string _activeToolId = "Select";

    [ObservableProperty]
    private IReadOnlyList<CadEntity> _selectedEntities = Array.Empty<CadEntity>();

    [ObservableProperty]
    private bool _isGridSnapEnabled;

    [ObservableProperty]
    private bool _isOrthoEnabled;

    [ObservableProperty]
    private bool _isObjectSnapEnabled = true;

    [ObservableProperty]
    private string _cursorCoordinatesText = "X: 0.00 m, Y: 0.00 m";

    [ObservableProperty]
    private string _zoomStatusText = "60 px/m";

    [ObservableProperty]
    private string? _currentFilePath;

    [ObservableProperty]
    private int _renderVersion;

    [ObservableProperty]
    private bool _isLightCanvas;

    [ObservableProperty]
    private bool _isCommandBarVisible = true;

    [ObservableProperty]
    private bool _isInspectorVisible = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportPngCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportSvgCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportPdfCommand))]
    [NotifyCanExecuteChangedFor(nameof(ExportDxfCommand))]
    private bool _isExporting;

    private bool CanExport => !IsExporting;

    [ObservableProperty]
    private bool _isCommandHistoryExpanded;

    [ObservableProperty]
    private string _commandInputText = string.Empty;

    [ObservableProperty]
    private string _commandHistoryLine1 = string.Empty;

    [ObservableProperty]
    private string _commandHistoryLine2 = string.Empty;

    public string? LastSubmittedCommand { get; private set; }
    public string CommandHistoryToggleGlyph => IsCommandHistoryExpanded ? "▼" : "▲";

    public CommandHistoryManager History { get; } = new();
    public LocalizationService Loc { get; } = new();
    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];

    public Func<string?>? PromptOpenFile { get; set; }
    public Func<string?>? PromptImportDxfFile { get; set; }
    public Func<string, string?>? PromptSaveFile { get; set; }
    public Func<bool, ExportOptions?>? PromptExportOptions { get; set; }
    public Func<string, PdfExportOptions?>? PromptPdfExportOptions { get; set; }
    public Func<string, string, string, string?>? PromptExportFile { get; set; }
    public Action<QuantityTakeoffReport>? ShowMetreSummaryDialog { get; set; }
    public Action? ShowHelpDialog { get; set; }
    public Func<TextDialogInput?, TextDialogInput?>? PromptTextInput { get; set; }
    public Func<CadLayer?, IReadOnlyCollection<string>, LayerDialogResult?>? PromptLayerProperties { get; set; }
    public Func<string, int, bool>? PromptConfirmDeleteLayer { get; set; }
    public Func<UnsavedChangesChoice>? PromptConfirmUnsavedChanges { get; set; }
    public Func<string, double, double>? MeasureTextWorldWidth { get; set; }
    public Action<string, string>? ShowErrorMessage { get; set; }
    public Action? RequestCloseWindow { get; set; }
    public event EventHandler? ClearCanvasTransientInputRequested;
    public event EventHandler? ZoomExtentsRequested;
    public event EventHandler? ZoomInRequested;
    public event EventHandler? ZoomOutRequested;
    public event EventHandler? ResetViewRequested;

    public MainViewModel()
    {
        _offsetTool = new OffsetTool();
        _offsetTool.DistanceChanged += (_, _) =>
        {
            if (!_updatingOffsetText)
            {
                _offsetDistanceText = _offsetTool.Distance.ToString("0.00", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(OffsetDistanceText));
                BumpRenderVersion();
            }
        };

        _dimensionTool = new DimensionTool();
        _dimensionTool.ModeChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsDimAligned));
            OnPropertyChanged(nameof(IsDimHorizontal));
            OnPropertyChanged(nameof(IsDimVertical));
        };
        _dimensionTool.OptionsChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsDimChainMode));
            OnPropertyChanged(nameof(ShowDimUnitSuffix));
            OnPropertyChanged(nameof(ActiveToolPrompt));
        };

        _hatchTool = new HatchTool();
        _hatchTool.OptionsChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsHatchSolid));
            OnPropertyChanged(nameof(IsHatchDiag45));
            OnPropertyChanged(nameof(IsHatchGrid));
            OnPropertyChanged(nameof(SelectedHatchPattern));
            OnPropertyChanged(nameof(IsHatchSpacingEnabled));
            if (!_updatingHatchText)
            {
                _hatchSpacingText = _hatchTool.Spacing.ToString("0.00", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(HatchSpacingText));
            }
            if (!_updatingHatchAngleText)
            {
                _hatchAngleText = _hatchTool.AngleDegrees.ToString("0.#", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(HatchAngleText));
            }
            BumpRenderVersion();
        };

        _filletTool = new FilletTool();
        _filletTool.OptionsChanged += (_, _) =>
        {
            if (!_updatingFilletText)
            {
                _filletRadiusText = _filletTool.Radius.ToString("0.00", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(FilletRadiusText));
            }
            BumpRenderVersion();
        };

        _chamferTool = new ChamferTool();
        _chamferTool.OptionsChanged += (_, _) =>
        {
            if (!_updatingChamferText)
            {
                _chamferDist1Text = _chamferTool.Distance1.ToString("0.00", CultureInfo.InvariantCulture);
                _chamferDist2Text = _chamferTool.Distance2.ToString("0.00", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(ChamferDist1Text));
                OnPropertyChanged(nameof(ChamferDist2Text));
            }
            BumpRenderVersion();
        };

        _scaleTool = new ScaleTool();
        _stretchTool = new StretchTool();

        _arrayTool = new ArrayTool();
        _arrayTool.OptionsChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsArrayRectangular));
            OnPropertyChanged(nameof(IsArrayPolar));
            OnPropertyChanged(nameof(ArrayRotateItems));
            OnPropertyChanged(nameof(ActiveToolPrompt));
            if (!_updatingArrayText)
            {
                _arrayRowsText = _arrayTool.Rows.ToString(CultureInfo.InvariantCulture);
                _arrayColsText = _arrayTool.Columns.ToString(CultureInfo.InvariantCulture);
                _arrayRowSpacingText = _arrayTool.RowSpacing.ToString("0.00", CultureInfo.InvariantCulture);
                _arrayColSpacingText = _arrayTool.ColumnSpacing.ToString("0.00", CultureInfo.InvariantCulture);
                _arrayPolarCountText = _arrayTool.PolarCount.ToString(CultureInfo.InvariantCulture);
                _arrayPolarAngleText = _arrayTool.PolarTotalAngle.ToString("0.#", CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(ArrayRowsText));
                OnPropertyChanged(nameof(ArrayColsText));
                OnPropertyChanged(nameof(ArrayRowSpacingText));
                OnPropertyChanged(nameof(ArrayColSpacingText));
                OnPropertyChanged(nameof(ArrayPolarCountText));
                OnPropertyChanged(nameof(ArrayPolarAngleText));
            }
            BumpRenderVersion();
        };

        _arcTool = new ArcTool();
        _arcTool.OptionsChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsArcCenterMode));
            OnPropertyChanged(nameof(IsArcThreePointMode));
            OnPropertyChanged(nameof(IsArcClockwise));
            OnPropertyChanged(nameof(ActiveToolPrompt));
        };

        _circleTool = new CircleTool();
        _circleTool.OptionsChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsCircleRadiusMode));
            OnPropertyChanged(nameof(IsCircleDiameterMode));
            OnPropertyChanged(nameof(ActiveToolPrompt));
            BumpRenderVersion();
        };

        _polylineTool = new PolylineTool();
        _polylineTool.StateChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CanClosePolyline));
            OnPropertyChanged(nameof(CanFinishPolyline));
            OnPropertyChanged(nameof(CanUndoPolylineVertex));
            CloseActivePolylineCommand.NotifyCanExecuteChanged();
            FinishActivePolylineCommand.NotifyCanExecuteChanged();
            UndoActivePolylineVertexCommand.NotifyCanExecuteChanged();
        };

        _tools = new Dictionary<string, IDrawingTool>(StringComparer.OrdinalIgnoreCase)
        {
            ["Select"] = new SelectTool(),
            ["Pan"] = new PanTool(),
            ["Line"] = new LineTool(),
            ["Rectangle"] = new RectangleTool(),
            ["Polyline"] = _polylineTool,
            ["Circle"] = _circleTool,
            ["Arc"] = _arcTool,
            ["Move"] = new MoveTool(),
            ["Copy"] = new CopyTool(),
            ["Rotate"] = new RotateTool(),
            ["Mirror"] = new MirrorTool(),
            ["Offset"] = _offsetTool,
            ["Trim"] = new TrimTool(),
            ["Extend"] = new ExtendTool(),
            ["Fillet"] = _filletTool,
            ["Chamfer"] = _chamferTool,
            ["Scale"] = _scaleTool,
            ["Stretch"] = _stretchTool,
            ["Array"] = _arrayTool,
            ["Dimension"] = _dimensionTool,
            ["Text"] = new TextTool(),
            ["Hatch"] = _hatchTool
        };

        History.HistoryChanged += (_, _) => SyncAfterHistoryChange();

        _document = CadDocument.CreateDefault();
        _activeTool = _tools["Select"];
        RebuildHatchPatternChoices();
        RebuildLayers();
    }

    public bool IsDirty => History.IsDirty;

    public string WindowTitle
    {
        get
        {
            string fileName = !string.IsNullOrWhiteSpace(CurrentFilePath)
                ? Path.GetFileName(CurrentFilePath)
                : !string.IsNullOrWhiteSpace(_sampleTitleKey)
                    ? Loc[_sampleTitleKey]
                    : Loc["File_Untitled"];
            string dirtyMark = IsDirty ? "*" : string.Empty;
            return $"{Loc["App_Title"]} — {dirtyMark}{fileName}";
        }
    }

    public string ActiveLayerName
    {
        get => Document.ActiveLayerName;
        set
        {
            if (string.IsNullOrWhiteSpace(value) ||
                string.Equals(Document.ActiveLayerName, value, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            SelectLayerByName(value);
        }
    }

    public string CanvasThemeToggleLabel => IsLightCanvas ? Loc["Action_DarkCanvas"] : Loc["Action_LightCanvas"];
    public int DocumentEntitiesCount => Document.Entities.Count;

    public bool CanUndo => History.CanUndo;
    public bool CanRedo => History.CanRedo;

    public bool CanGroupSelected
    {
        get
        {
            List<CadEntity> editable = SelectedEntities
                .Where(IsEntityEditable)
                .ToList();
            if (editable.Count < 2)
            {
                return false;
            }

            Guid? firstGroup = editable[0].GroupId;
            return !firstGroup.HasValue || editable.Any(e => e.GroupId != firstGroup);
        }
    }

    public bool CanUngroupSelected =>
        SelectedEntities.Any(e => e.GroupId.HasValue && IsEntityEditable(e));

    private bool IsEntityEditable(CadEntity entity)
    {
        CadLayer layer = Document.GetEffectiveLayer(entity);
        return layer.IsVisible && !layer.IsLocked;
    }

    public bool HasSelectedEntity => SelectedEntities.Count > 0;
    public bool IsSingleSelection => SelectedEntities.Count == 1;
    public bool IsMultiSelection => SelectedEntities.Count > 1;
    public bool IsSelectedTextEntity => SelectedEntity is TextEntity;
    public CadEntity? SelectedEntity => SelectedEntities.Count == 1 ? SelectedEntities[0] : null;

    public string MultiSelectionText => Loc.Format("Prop_MultipleSelected", SelectedEntities.Count);

    public bool IsStatusAlert => _showingLockedWarning || _isStatusBannerError;

    public string ActiveToolPrompt =>
        _showingLockedWarning
            ? Loc["Prop_LockedWarning"]
            : !string.IsNullOrWhiteSpace(_statusBannerMessage)
                ? _statusBannerMessage
                : Loc[ActiveTool.StatusPromptKey];

    public string SelectedEntityTypeText => SelectedEntity switch
    {
        LineEntity => Loc["Tool_Line"],
        RectangleEntity => Loc["Tool_Rectangle"],
        PolylineEntity => Loc["Tool_Polyline"],
        CircleEntity => Loc["Tool_Circle"],
        ArcEntity => Loc["Tool_Arc"],
        DimensionEntity => Loc["Tool_Dimension"],
        TextEntity => Loc["Tool_Text"],
        HatchEntity => Loc["Tool_Hatch"],
        _ => string.Empty
    };

    public string? SelectedEntityLayerName
    {
        get
        {
            if (SelectedEntities.Count == 0)
            {
                return null;
            }

            string first = SelectedEntities[0].LayerName;
            return SelectedEntities.All(e => string.Equals(e.LayerName, first, StringComparison.OrdinalIgnoreCase))
                ? first
                : null;
        }
        set
        {
            if (SelectedEntities.Count == 0 || string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            CadLayer? targetLayer = Document.GetLayer(value);
            if (targetLayer is null || targetLayer.IsLocked)
            {
                OnLockedLayerBlocked();
                OnPropertyChanged();
                return;
            }

            bool anyBlocked = false;
            var toUpdate = new List<CadEntity>();
            foreach (CadEntity entity in SelectedEntities)
            {
                CadLayer currentLayer = Document.GetEffectiveLayer(entity);
                if (!currentLayer.IsVisible || currentLayer.IsLocked)
                {
                    anyBlocked = true;
                    continue;
                }

                if (!string.Equals(entity.LayerName, targetLayer.Name, StringComparison.OrdinalIgnoreCase))
                {
                    toUpdate.Add(entity);
                }
            }

            if (anyBlocked)
            {
                OnLockedLayerBlocked();
            }

            if (toUpdate.Count > 0)
            {
                ExecuteCommand(new ChangeEntityLayerCommand(toUpdate, targetLayer.Name, "Change Layer"));
            }

            OnPropertyChanged();
        }
    }

    public string SelectedEntityDimensionsText => SelectedEntity switch
    {
        LineEntity line => string.Format(
            CultureInfo.InvariantCulture,
            "L = {0:F2} m\n({1:F2}, {2:F2}) → ({3:F2}, {4:F2})",
            line.Length, line.Start.X, line.Start.Y, line.End.X, line.End.Y),

        RectangleEntity rect => string.Format(
            CultureInfo.InvariantCulture,
            "W = {0:F2} m × H = {1:F2} m\n{2}: ({3:F2}, {4:F2})\n{5}: {6:F2} m²\n{7}: ({8:F2}, {9:F2})",
            rect.Width,
            rect.Height,
            Loc["Prop_Corner"],
            rect.Corner.X,
            rect.Corner.Y,
            Loc["Prop_Area"],
            rect.Area,
            Loc["Prop_Centroid"],
            rect.Centroid.X,
            rect.Centroid.Y),

        PolylineEntity poly => poly.IsClosed && poly.Centroid is Point2D polyCentroid
            ? string.Format(
                CultureInfo.InvariantCulture,
                "{0}: {1} ({2})\n{3} = {4:F2} m\n{5}: {6:F2} m²\n{7}: ({8:F2}, {9:F2})",
                Loc["Prop_Vertices"],
                poly.Vertices.Count,
                Loc["Prop_Closed"],
                Loc["Prop_TotalLength"],
                poly.TotalLength,
                Loc["Prop_Area"],
                poly.Area,
                Loc["Prop_Centroid"],
                polyCentroid.X,
                polyCentroid.Y)
            : string.Format(
                CultureInfo.InvariantCulture,
                "{0}: {1} ({2})\n{3} = {4:F2} m",
                Loc["Prop_Vertices"],
                poly.Vertices.Count,
                Loc[poly.IsClosed ? "Prop_Closed" : "Prop_Open"],
                Loc["Prop_TotalLength"],
                poly.TotalLength),

        CircleEntity circle => string.Format(
            CultureInfo.InvariantCulture,
            "R = {0:F2} m (Ø {1:F2} m)\n{2}: ({3:F2}, {4:F2})\n{5}: {6:F2} m²\n{7}: ({8:F2}, {9:F2})",
            circle.Radius,
            circle.Diameter,
            Loc["Prop_Center"],
            circle.Center.X,
            circle.Center.Y,
            Loc["Prop_Area"],
            circle.Area,
            Loc["Prop_Centroid"],
            circle.Centroid.X,
            circle.Centroid.Y),

        HatchEntity hatch => hatch.Pattern == HatchPattern.Solid
            ? string.Format(
                CultureInfo.InvariantCulture,
                "{0}: {1}\n{2}: {3:F2} m²\n{4}: ({5:F2}, {6:F2})",
                Loc["Prop_Pattern"],
                LocalizeHatchPattern(hatch.Pattern),
                Loc["Prop_Area"],
                hatch.Area,
                Loc["Prop_Centroid"],
                hatch.Centroid.X,
                hatch.Centroid.Y)
            : string.Format(
                CultureInfo.InvariantCulture,
                "{0}: {1} ({2:F2} m)\n{3}: {4:F2} m²\n{5}: ({6:F2}, {7:F2})",
                Loc["Prop_Pattern"],
                LocalizeHatchPattern(hatch.Pattern),
                hatch.PatternSpacing,
                Loc["Prop_Area"],
                hatch.Area,
                Loc["Prop_Centroid"],
                hatch.Centroid.X,
                hatch.Centroid.Y),

        ArcEntity arc => string.Format(
            CultureInfo.InvariantCulture,
            "R = {0:F2} m, {1} = {2:F1}°\n{3} = {4:F2} m",
            arc.Radius, Loc["Prop_Sweep"], GeometryMath.RadiansToDegrees(arc.SweepAngle), Loc["Prop_ArcLength"], arc.ArcLength),

        DimensionEntity dim => string.Format(
            CultureInfo.InvariantCulture,
            "{0} ({1})\nP1: ({2:F2}, {3:F2}) → P2: ({4:F2}, {5:F2})",
            dim.FormattedText, LocalizeDimensionMode(dim.Mode), dim.Point1.X, dim.Point1.Y, dim.Point2.X, dim.Point2.Y),

        TextEntity text => string.Format(
            CultureInfo.InvariantCulture,
            "\"{0}\"\nH = {1:F2} m, ∠ {2:F1}°",
            text.Content, text.TextHeight, GeometryMath.RadiansToDegrees(text.RotationRadians)),

        _ => string.Empty
    };

    private string LocalizeDimensionMode(DimensionMode mode) => mode switch
    {
        DimensionMode.Horizontal => Loc["Opt_DimHorizontal"],
        DimensionMode.Vertical => Loc["Opt_DimVertical"],
        _ => Loc["Opt_DimAligned"]
    };

    public sealed record HatchPatternOption(HatchPattern Pattern, string Label);

    public ObservableCollection<HatchPatternOption> HatchPatternChoices { get; } = [];

    private void RebuildHatchPatternChoices()
    {
        HatchPattern current = _hatchTool.Pattern;
        HatchPatternChoices.Clear();
        foreach (HatchPattern p in Enum.GetValues<HatchPattern>())
        {
            HatchPatternChoices.Add(new HatchPatternOption(p, LocalizeHatchPattern(p)));
        }

        if (_hatchTool.Pattern != current)
        {
            _hatchTool.Pattern = current;
        }
        OnPropertyChanged(nameof(SelectedHatchPattern));
    }

    private string LocalizeHatchPattern(HatchPattern pattern) => pattern switch
    {
        HatchPattern.Diagonal45 => Loc["Opt_HatchDiag45"],
        HatchPattern.CrossGrid => Loc["Opt_HatchGrid"],
        HatchPattern.ReinforcedConcrete => Loc["Opt_HatchReinforcedConcrete"],
        HatchPattern.PlainConcrete => Loc["Opt_HatchPlainConcrete"],
        HatchPattern.Brick => Loc["Opt_HatchBrick"],
        HatchPattern.Earth => Loc["Opt_HatchEarth"],
        HatchPattern.Insulation => Loc["Opt_HatchInsulation"],
        _ => Loc["Opt_HatchSolid"]
    };

    public bool IsSelectTool => ActiveToolId == "Select";
    public bool IsPanTool => ActiveToolId == "Pan";
    public bool IsLineTool => ActiveToolId == "Line";
    public bool IsRectangleTool => ActiveToolId == "Rectangle";
    public bool IsPolylineTool => ActiveToolId == "Polyline";
    public bool IsCircleTool => ActiveToolId == "Circle";
    public bool IsArcTool => ActiveToolId == "Arc";
    public bool IsMoveTool => ActiveToolId == "Move";
    public bool IsCopyTool => ActiveToolId == "Copy";
    public bool IsRotateTool => ActiveToolId == "Rotate";
    public bool IsMirrorTool => ActiveToolId == "Mirror";
    public bool IsOffsetTool => ActiveToolId == "Offset";
    public bool IsTrimTool => ActiveToolId == "Trim";
    public bool IsExtendTool => ActiveToolId == "Extend";
    public bool IsFilletTool => ActiveToolId == "Fillet";
    public bool IsChamferTool => ActiveToolId == "Chamfer";
    public bool IsScaleTool => ActiveToolId == "Scale";
    public bool IsStretchTool => ActiveToolId == "Stretch";
    public bool IsArrayTool => ActiveToolId == "Array";
    public bool IsDimensionTool => ActiveToolId == "Dimension";
    public bool IsTextTool => ActiveToolId == "Text";
    public bool IsHatchTool => ActiveToolId == "Hatch";
    public bool HasContextualOptions =>
        IsOffsetTool || IsDimensionTool || IsHatchTool || IsArcTool ||
        IsCircleTool || IsPolylineTool ||
        IsFilletTool || IsChamferTool || IsArrayTool;

    public bool IsCircleRadiusMode => _circleTool.InputMode == CircleInputMode.Radius;
    public bool IsCircleDiameterMode => _circleTool.InputMode == CircleInputMode.Diameter;
    public bool CanClosePolyline => _polylineTool.VertexCount >= 3;
    public bool CanFinishPolyline => _polylineTool.VertexCount >= 2;
    public bool CanUndoPolylineVertex => _polylineTool.VertexCount >= 1;

    public bool IsArcCenterMode => _arcTool.Mode == ArcCreationMode.CenterStartEnd;
    public bool IsArcThreePointMode => _arcTool.Mode == ArcCreationMode.ThreePoint;

    public bool IsArcClockwise
    {
        get => _arcTool.IsClockwise;
        set
        {
            if (_arcTool.IsClockwise != value)
            {
                _arcTool.IsClockwise = value;
                OnPropertyChanged();
                BumpRenderVersion();
            }
        }
    }

    public bool IsDimChainMode
    {
        get => _dimensionTool.IsChainMode;
        set
        {
            if (_dimensionTool.IsChainMode != value)
            {
                _dimensionTool.IsChainMode = value;
                OnPropertyChanged();
                BumpRenderVersion();
            }
        }
    }

    public bool ShowDimUnitSuffix
    {
        get => _dimensionTool.ShowUnitSuffix;
        set
        {
            if (_dimensionTool.ShowUnitSuffix != value)
            {
                _dimensionTool.ShowUnitSuffix = value;
                OnPropertyChanged();
                BumpRenderVersion();
            }
        }
    }

    public HatchPattern SelectedHatchPattern
    {
        get => _hatchTool.Pattern;
        set
        {
            if (_hatchTool.Pattern != value)
            {
                _hatchTool.Pattern = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsHatchSolid));
                OnPropertyChanged(nameof(IsHatchDiag45));
                OnPropertyChanged(nameof(IsHatchGrid));
                OnPropertyChanged(nameof(IsHatchSpacingEnabled));
                BumpRenderVersion();
            }
        }
    }

    public bool IsHatchSolid => _hatchTool.Pattern == HatchPattern.Solid;
    public bool IsHatchDiag45 => _hatchTool.Pattern == HatchPattern.Diagonal45;
    public bool IsHatchGrid => _hatchTool.Pattern == HatchPattern.CrossGrid;
    public bool IsHatchSpacingEnabled => !IsHatchSolid;

    public string HatchAngleText
    {
        get => _hatchAngleText;
        set
        {
            _hatchAngleText = value;
            OnPropertyChanged();

            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed))
            {
                _updatingHatchAngleText = true;
                try
                {
                    _hatchTool.AngleDegrees = parsed;
                }
                finally
                {
                    _updatingHatchAngleText = false;
                }
                BumpRenderVersion();
            }
        }
    }

    public string FilletRadiusText
    {
        get => _filletRadiusText;
        set
        {
            _filletRadiusText = value;
            OnPropertyChanged();

            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed) &&
                parsed >= 0.0)
            {
                _updatingFilletText = true;
                try
                {
                    _filletTool.Radius = parsed;
                }
                finally
                {
                    _updatingFilletText = false;
                }
                BumpRenderVersion();
            }
        }
    }

    public string ChamferDist1Text
    {
        get => _chamferDist1Text;
        set
        {
            _chamferDist1Text = value;
            OnPropertyChanged();

            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed) &&
                parsed >= 0.0)
            {
                _updatingChamferText = true;
                try
                {
                    _chamferTool.Distance1 = parsed;
                }
                finally
                {
                    _updatingChamferText = false;
                }
                BumpRenderVersion();
            }
        }
    }

    public string ChamferDist2Text
    {
        get => _chamferDist2Text;
        set
        {
            _chamferDist2Text = value;
            OnPropertyChanged();

            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed) &&
                parsed >= 0.0)
            {
                _updatingChamferText = true;
                try
                {
                    _chamferTool.Distance2 = parsed;
                }
                finally
                {
                    _updatingChamferText = false;
                }
                BumpRenderVersion();
            }
        }
    }

    public bool IsArrayRectangular => !_arrayTool.IsPolar;
    public bool IsArrayPolar => _arrayTool.IsPolar;

    public bool ArrayRotateItems
    {
        get => _arrayTool.RotateItems;
        set
        {
            if (_arrayTool.RotateItems != value)
            {
                _arrayTool.RotateItems = value;
                OnPropertyChanged();
                BumpRenderVersion();
            }
        }
    }

    public string ArrayRowsText
    {
        get => _arrayRowsText;
        set
        {
            _arrayRowsText = value;
            OnPropertyChanged();
            if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rows) && rows >= 1)
            {
                _updatingArrayText = true;
                try { _arrayTool.Rows = rows; } finally { _updatingArrayText = false; }
                BumpRenderVersion();
            }
        }
    }

    public string ArrayColsText
    {
        get => _arrayColsText;
        set
        {
            _arrayColsText = value;
            OnPropertyChanged();
            if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int cols) && cols >= 1)
            {
                _updatingArrayText = true;
                try { _arrayTool.Columns = cols; } finally { _updatingArrayText = false; }
                BumpRenderVersion();
            }
        }
    }

    public string ArrayRowSpacingText
    {
        get => _arrayRowSpacingText;
        set
        {
            _arrayRowSpacingText = value;
            OnPropertyChanged();
            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && double.IsFinite(parsed))
            {
                _updatingArrayText = true;
                try { _arrayTool.RowSpacing = parsed; } finally { _updatingArrayText = false; }
                BumpRenderVersion();
            }
        }
    }

    public string ArrayColSpacingText
    {
        get => _arrayColSpacingText;
        set
        {
            _arrayColSpacingText = value;
            OnPropertyChanged();
            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && double.IsFinite(parsed))
            {
                _updatingArrayText = true;
                try { _arrayTool.ColumnSpacing = parsed; } finally { _updatingArrayText = false; }
                BumpRenderVersion();
            }
        }
    }

    public string ArrayPolarCountText
    {
        get => _arrayPolarCountText;
        set
        {
            _arrayPolarCountText = value;
            OnPropertyChanged();
            if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count >= 2)
            {
                _updatingArrayText = true;
                try { _arrayTool.PolarCount = count; } finally { _updatingArrayText = false; }
                BumpRenderVersion();
            }
        }
    }

    public string ArrayPolarAngleText
    {
        get => _arrayPolarAngleText;
        set
        {
            _arrayPolarAngleText = value;
            OnPropertyChanged();
            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed) &&
                Math.Abs(parsed) > 1e-6)
            {
                _updatingArrayText = true;
                try { _arrayTool.PolarTotalAngle = parsed; } finally { _updatingArrayText = false; }
                BumpRenderVersion();
            }
        }
    }

    public string HatchSpacingText
    {
        get => _hatchSpacingText;
        set
        {
            _hatchSpacingText = value;
            OnPropertyChanged();

            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed) &&
                parsed >= 0.01)
            {
                _updatingHatchText = true;
                try
                {
                    _hatchTool.Spacing = parsed;
                }
                finally
                {
                    _updatingHatchText = false;
                }
                BumpRenderVersion();
            }
        }
    }

    public string OffsetDistanceText
    {
        get => _offsetDistanceText;
        set
        {
            _offsetDistanceText = value;
            OnPropertyChanged();

            string normalized = value.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                double.IsFinite(parsed) &&
                parsed > 1e-4)
            {
                _updatingOffsetText = true;
                try
                {
                    _offsetTool.Distance = parsed;
                }
                finally
                {
                    _updatingOffsetText = false;
                }
                BumpRenderVersion();
            }
        }
    }

    public void CommitNumericOptionFormatting()
    {
        _offsetDistanceText = _offsetTool.Distance.ToString("0.00", CultureInfo.InvariantCulture);
        _hatchSpacingText = _hatchTool.Spacing.ToString("0.00", CultureInfo.InvariantCulture);
        _hatchAngleText = _hatchTool.AngleDegrees.ToString("0.#", CultureInfo.InvariantCulture);
        _filletRadiusText = _filletTool.Radius.ToString("0.00", CultureInfo.InvariantCulture);
        _chamferDist1Text = _chamferTool.Distance1.ToString("0.00", CultureInfo.InvariantCulture);
        _chamferDist2Text = _chamferTool.Distance2.ToString("0.00", CultureInfo.InvariantCulture);
        _arrayRowsText = _arrayTool.Rows.ToString(CultureInfo.InvariantCulture);
        _arrayColsText = _arrayTool.Columns.ToString(CultureInfo.InvariantCulture);
        _arrayRowSpacingText = _arrayTool.RowSpacing.ToString("0.00", CultureInfo.InvariantCulture);
        _arrayColSpacingText = _arrayTool.ColumnSpacing.ToString("0.00", CultureInfo.InvariantCulture);
        _arrayPolarCountText = _arrayTool.PolarCount.ToString(CultureInfo.InvariantCulture);
        _arrayPolarAngleText = _arrayTool.PolarTotalAngle.ToString("0.#", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(OffsetDistanceText));
        OnPropertyChanged(nameof(HatchSpacingText));
        OnPropertyChanged(nameof(HatchAngleText));
        OnPropertyChanged(nameof(FilletRadiusText));
        OnPropertyChanged(nameof(ChamferDist1Text));
        OnPropertyChanged(nameof(ChamferDist2Text));
        OnPropertyChanged(nameof(ArrayRowsText));
        OnPropertyChanged(nameof(ArrayColsText));
        OnPropertyChanged(nameof(ArrayRowSpacingText));
        OnPropertyChanged(nameof(ArrayColSpacingText));
        OnPropertyChanged(nameof(ArrayPolarCountText));
        OnPropertyChanged(nameof(ArrayPolarAngleText));
        BumpRenderVersion();
    }

    public bool IsDimAligned => _dimensionTool.Mode == DimensionMode.Aligned;
    public bool IsDimHorizontal => _dimensionTool.Mode == DimensionMode.Horizontal;
    public bool IsDimVertical => _dimensionTool.Mode == DimensionMode.Vertical;

    public bool IsEnglish => Loc.CurrentLanguage == "en";
    public bool IsFrench => Loc.CurrentLanguage == "fr";
    public bool IsArabic => Loc.CurrentLanguage == "ar";

    partial void OnSelectedEntitiesChanged(IReadOnlyList<CadEntity> value)
    {
        _arrayTool.SyncSelection(value);
        NotifySelectionProperties();
    }

    partial void OnCurrentFilePathChanged(string? value)
    {
        OnPropertyChanged(nameof(WindowTitle));
    }

    partial void OnDocumentChanged(CadDocument value)
    {
        RebuildLayers();
        SelectedEntities = Array.Empty<CadEntity>();
        OnPropertyChanged(nameof(ActiveLayerName));
        OnPropertyChanged(nameof(DocumentEntitiesCount));
        BumpRenderVersion();
    }

    partial void OnIsLightCanvasChanged(bool value)
    {
        OnPropertyChanged(nameof(CanvasThemeToggleLabel));
        BumpRenderVersion();
    }

    partial void OnIsCommandHistoryExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(CommandHistoryToggleGlyph));
    }

    public void UpdateSelection(IReadOnlyList<CadEntity> entities)
    {
        SelectedEntities = entities.Count == 0 ? Array.Empty<CadEntity>() : [.. entities];
    }

    public void HandleEscape()
    {
        _showingLockedWarning = false;
        _statusBannerMessage = null;
        _isStatusBannerError = false;

        // Stage 3: exit active drawing/modify tool back to Select while keeping selection.
        if (!IsSelectTool)
        {
            ActiveTool = _tools["Select"];
            ActiveToolId = "Select";
            NotifyToolFlags();
        }
        else
        {
            // Stage 4: already in Select with no active operation — clear selection.
            SelectedEntities = Array.Empty<CadEntity>();
        }

        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        BumpRenderVersion();
    }

    public void UpdateCursorWorldPosition(Point2D worldPoint)
    {
        CursorCoordinatesText = string.Format(
            CultureInfo.InvariantCulture,
            "X: {0:F2} m, Y: {1:F2} m",
            worldPoint.X,
            worldPoint.Y);
    }

    public void UpdateZoomReadout(double pixelsPerMeter)
    {
        ZoomStatusText = string.Format(CultureInfo.InvariantCulture, "{0:F0} px/m", pixelsPerMeter);
    }

    public void OnEntityCommitted()
    {
        _showingLockedWarning = false;
        _statusBannerMessage = null;
        _isStatusBannerError = false;
        OnPropertyChanged(nameof(DocumentEntitiesCount));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        NotifySelectionProperties();
        BumpRenderVersion();
    }

    public void OnEntityModified()
    {
        _statusBannerMessage = null;
        _isStatusBannerError = false;
        OnPropertyChanged(nameof(IsStatusAlert));
        NotifySelectionProperties();
    }

    public void OnToolPromptChanged()
    {
        _showingLockedWarning = false;
        _statusBannerMessage = null;
        _isStatusBannerError = false;
        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
    }

    public void OnLockedLayerBlocked()
    {
        _showingLockedWarning = true;
        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
    }

    public void ExecuteCommand(ICommandAction action)
    {
        History.Execute(action);
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        CancelCurrentTool();
        History.Undo();
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        CancelCurrentTool();
        History.Redo();
    }

    [RelayCommand]
    private void SetOffsetPreset(string metersText)
    {
        string normalized = metersText.Trim().Replace(',', '.');
        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
            double.IsFinite(parsed) &&
            parsed > 1e-4)
        {
            _offsetTool.Distance = parsed;
            _offsetDistanceText = _offsetTool.Distance.ToString("0.00", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(OffsetDistanceText));
            BumpRenderVersion();
        }
    }

    [RelayCommand]
    private void SetDimensionMode(string modeName)
    {
        if (Enum.TryParse(modeName, ignoreCase: true, out DimensionMode mode))
        {
            _dimensionTool.Mode = mode;
            BumpRenderVersion();
        }
    }

    [RelayCommand]
    private void SetArcMode(string modeName)
    {
        if (Enum.TryParse(modeName, ignoreCase: true, out ArcCreationMode mode))
        {
            _arcTool.Mode = mode;
            BumpRenderVersion();
        }
    }

    [RelayCommand]
    private void SetCircleInputMode(string modeName)
    {
        if (Enum.TryParse(modeName, ignoreCase: true, out CircleInputMode mode))
        {
            _circleTool.InputMode = mode;
            OnPropertyChanged(nameof(IsCircleRadiusMode));
            OnPropertyChanged(nameof(IsCircleDiameterMode));
            OnPropertyChanged(nameof(ActiveToolPrompt));
            BumpRenderVersion();
        }
    }

    [RelayCommand(CanExecute = nameof(CanClosePolyline))]
    private void CloseActivePolyline()
    {
        _polylineTool.ClosePolyline(CreateViewModelToolContext());
    }

    [RelayCommand(CanExecute = nameof(CanFinishPolyline))]
    private void FinishActivePolyline()
    {
        _polylineTool.FinishOpenPolyline(CreateViewModelToolContext());
    }

    [RelayCommand(CanExecute = nameof(CanUndoPolylineVertex))]
    private void UndoActivePolylineVertex()
    {
        _polylineTool.UndoLastVertex(CreateViewModelToolContext());
    }

    private ToolContext CreateViewModelToolContext() => new()
    {
        Document = Document,
        GetWorldHitTolerance = () => 0.1,
        GetSelectedEntities = () => SelectedEntities,
        SetSelection = UpdateSelection,
        ToggleSelection = _ => { },
        ClearSelection = () => SelectedEntities = Array.Empty<CadEntity>(),
        IsShiftDown = () => false,
        WorldToScreen = p => p,
        ExecuteCommand = ExecuteCommand,
        CommitEntity = entity =>
        {
            ExecuteCommand(new AddEntitiesCommand(Document, [entity], "Polyline"));
            OnEntityCommitted();
        },
        NotifyEntityModified = OnEntityModified,
        RequestRedraw = BumpRenderVersion,
        NotifyPromptChanged = OnToolPromptChanged,
        NotifyLockedLayerBlocked = OnLockedLayerBlocked
    };

    [RelayCommand]
    private void SetHatchPattern(string patternName)
    {
        if (Enum.TryParse(patternName, ignoreCase: true, out HatchPattern pattern))
        {
            _hatchTool.Pattern = pattern;
            BumpRenderVersion();
        }
    }

    [RelayCommand]
    private void SetFilletRadiusPreset(string metersText)
    {
        string normalized = metersText.Trim().Replace(',', '.');
        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
            double.IsFinite(parsed) &&
            parsed >= 0.0)
        {
            _filletTool.Radius = parsed;
            _filletRadiusText = _filletTool.Radius.ToString("0.00", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(FilletRadiusText));
            BumpRenderVersion();
        }
    }

    [RelayCommand]
    private void SetChamferPreset(string metersText)
    {
        string normalized = metersText.Trim().Replace(',', '.');
        if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
            double.IsFinite(parsed) &&
            parsed >= 0.0)
        {
            _chamferTool.Distance1 = parsed;
            _chamferTool.Distance2 = parsed;
            _chamferDist1Text = parsed.ToString("0.00", CultureInfo.InvariantCulture);
            _chamferDist2Text = parsed.ToString("0.00", CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(ChamferDist1Text));
            OnPropertyChanged(nameof(ChamferDist2Text));
            BumpRenderVersion();
        }
    }

    [RelayCommand]
    private void SetArrayMode(string modeName)
    {
        _arrayTool.IsPolar = string.Equals(modeName, "Polar", StringComparison.OrdinalIgnoreCase);
        _arrayTool.SyncSelection(SelectedEntities);
        OnPropertyChanged(nameof(IsArrayRectangular));
        OnPropertyChanged(nameof(IsArrayPolar));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        BumpRenderVersion();
    }

    [RelayCommand]
    private void ApplyRectangularArray()
    {
        CommitNumericOptionFormatting();
        var ctx = new ToolContext
        {
            Document = Document,
            GetWorldHitTolerance = () => 0.1,
            GetSelectedEntities = () => SelectedEntities,
            SetSelection = UpdateSelection,
            ToggleSelection = _ => { },
            ClearSelection = () => SelectedEntities = Array.Empty<CadEntity>(),
            IsShiftDown = () => false,
            WorldToScreen = p => p,
            ExecuteCommand = ExecuteCommand,
            CommitEntity = _ => { },
            NotifyEntityModified = OnEntityModified,
            RequestRedraw = BumpRenderVersion,
            NotifyPromptChanged = OnToolPromptChanged,
            NotifyLockedLayerBlocked = OnLockedLayerBlocked
        };

        if (!_arrayTool.ApplyRectangular(ctx))
        {
            _statusBannerMessage = Loc["Prompt_Array_Rect"];
            _isStatusBannerError = true;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
        }
    }

    [RelayCommand]
    private void ExplodeSelected()
    {
        if (ExplodeJoinEngine.TryExplode(Document, SelectedEntities, out ICommandAction? cmd, out IReadOnlyList<CadEntity> created) &&
            cmd is not null)
        {
            CancelCurrentTool();
            ExecuteCommand(cmd);
            SelectedEntities = created;
            _statusBannerMessage = Loc.Format("Status_ExplodeSuccess", created.Count);
            _isStatusBannerError = false;
        }
        else
        {
            _statusBannerMessage = Loc["Status_ExplodeNone"];
            _isStatusBannerError = true;
        }

        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        BumpRenderVersion();
    }

    [RelayCommand]
    private void JoinSelected()
    {
        if (ExplodeJoinEngine.TryJoin(
                Document,
                SelectedEntities,
                ExplodeJoinEngine.DefaultJoinTolerance,
                out ICommandAction? cmd,
                out IReadOnlyList<CadEntity> created) && cmd is not null)
        {
            CancelCurrentTool();
            ExecuteCommand(cmd);
            SelectedEntities = created;
            _statusBannerMessage = Loc.Format("Status_JoinSuccess", created.Count);
            _isStatusBannerError = false;
        }
        else
        {
            _statusBannerMessage = Loc["Status_JoinNone"];
            _isStatusBannerError = true;
        }

        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        BumpRenderVersion();
    }

    [RelayCommand(CanExecute = nameof(CanGroupSelected))]
    private void GroupSelected()
    {
        List<CadEntity> editable = SelectedEntities
            .Where(IsEntityEditable)
            .ToList();
        if (editable.Count < 2)
        {
            return;
        }

        ExecuteCommand(new SetEntityGroupCommand(editable, Guid.NewGuid(), "Group"));
        NotifySelectionProperties();
    }

    [RelayCommand(CanExecute = nameof(CanUngroupSelected))]
    private void UngroupSelected()
    {
        List<CadEntity> grouped = SelectedEntities
            .Where(e => e.GroupId.HasValue && IsEntityEditable(e))
            .ToList();
        if (grouped.Count == 0)
        {
            return;
        }

        ExecuteCommand(new SetEntityGroupCommand(grouped, null, "Ungroup"));
        NotifySelectionProperties();
    }

    [RelayCommand]
    private void EditSelectedText()
    {
        if (SelectedEntity is not TextEntity text || PromptTextInput is null)
        {
            return;
        }

        if (Document.GetEffectiveLayer(text).IsLocked)
        {
            OnLockedLayerBlocked();
            return;
        }

        var initial = new TextDialogInput(
            text.Content,
            text.TextHeight,
            GeometryMath.RadiansToDegrees(text.RotationRadians),
            text.Alignment);

        TextDialogInput? updated = PromptTextInput(initial);
        if (updated is null || string.IsNullOrWhiteSpace(updated.Content))
        {
            return;
        }

        CadEntity before = text.Clone();
        var after = (TextEntity)text.Clone();
        after.Content = updated.Content;
        after.TextHeight = updated.TextHeight;
        after.RotationRadians = GeometryMath.DegreesToRadians(updated.RotationDegrees);
        after.Alignment = updated.Alignment;
        after.MeasuredWidthWorld = MeasureTextWorldWidth?.Invoke(updated.Content, updated.TextHeight);

        ExecuteCommand(new UpdateEntitiesCommand([new EntityStateChange(text, before, after)], "Edit Text"));
    }

    [RelayCommand]
    private void SelectTool(string toolId)
    {
        if (!_tools.TryGetValue(toolId, out IDrawingTool? nextTool))
        {
            return;
        }

        CancelCurrentTool();
        _showingLockedWarning = false;
        _statusBannerMessage = null;
        _isStatusBannerError = false;
        ActiveTool = nextTool;
        ActiveToolId = nextTool.ToolId;
        NotifyToolFlags();
        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        BumpRenderVersion();
    }

    [RelayCommand]
    private void ToggleGridSnap() => IsGridSnapEnabled = !IsGridSnapEnabled;

    [RelayCommand]
    private void ToggleOrtho() => IsOrthoEnabled = !IsOrthoEnabled;

    [RelayCommand]
    private void ToggleObjectSnap() => IsObjectSnapEnabled = !IsObjectSnapEnabled;

    [RelayCommand]
    private void ToggleLightCanvas() => IsLightCanvas = !IsLightCanvas;

    [RelayCommand]
    private void ToggleInspector() => IsInspectorVisible = !IsInspectorVisible;

    [RelayCommand]
    private void SelectLayer(LayerItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        SelectLayerByName(item.Name);
    }

    private void SelectLayerByName(string layerName)
    {
        if (Document.GetLayer(layerName) is null)
        {
            return;
        }

        Document.ActiveLayerName = layerName;
        foreach (LayerItemViewModel layerVm in Layers)
        {
            layerVm.IsActive = string.Equals(layerVm.Name, layerName, StringComparison.OrdinalIgnoreCase);
        }

        _showingLockedWarning = false;
        OnPropertyChanged(nameof(ActiveLayerName));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        BumpRenderVersion();
    }

    [RelayCommand]
    private void AddLayer()
    {
        if (PromptLayerProperties is not null)
        {
            IReadOnlyCollection<string> existingNames = Document.Layers.Select(l => l.Name).ToList();
            LayerDialogResult? dialogResult = PromptLayerProperties(null, existingNames);
            if (dialogResult is null)
            {
                return;
            }

            var created = new CadLayer(
                dialogResult.Name,
                dialogResult.Color,
                dialogResult.LineWeight,
                dialogResult.LineType,
                isVisible: true,
                isLocked: false,
                isAdaptiveColor: dialogResult.IsAdaptiveColor);
            ExecuteCommand(new AddLayerCommand(Document, created, $"Add Layer {created.Name}"));
            return;
        }

        string prefix = Loc["Layer_DefaultPrefix"];
        if (string.IsNullOrWhiteSpace(prefix))
        {
            prefix = "Layer";
        }

        int index = Layers.Count;
        string name;
        do
        {
            name = $"{prefix}_{index}";
            index++;
        }
        while (Document.GetLayer(name) is not null);

        CadColor color = ExtraLayerPalette[Math.Max(0, Layers.Count - 1) % ExtraLayerPalette.Length];
        var layer = new CadLayer(name, color, 0.25, LineType.Continuous);
        ExecuteCommand(new AddLayerCommand(Document, layer, $"Add Layer {name}"));
    }

    [RelayCommand]
    private void EditLayer(LayerItemViewModel? item)
    {
        if (item is null || PromptLayerProperties is null)
        {
            return;
        }

        IReadOnlyCollection<string> existingNames = Document.Layers.Select(l => l.Name).ToList();
        LayerDialogResult? dialogResult = PromptLayerProperties(item.Model, existingNames);
        if (dialogResult is null)
        {
            return;
        }

        var updated = new CadLayer(
            dialogResult.Name,
            dialogResult.Color,
            dialogResult.LineWeight,
            dialogResult.LineType,
            isVisible: item.Model.IsVisible,
            isLocked: item.Model.IsLocked,
            isAdaptiveColor: dialogResult.IsAdaptiveColor);

        ExecuteCommand(new UpdateLayerCommand(Document, item.Model, updated, $"Edit Layer {updated.Name}"));
    }

    [RelayCommand]
    private void DeleteLayer(LayerItemViewModel? item)
    {
        if (item is null || !item.CanDelete)
        {
            return;
        }

        if (item.Model.IsLocked)
        {
            _statusBannerMessage = Loc["Error_CannotDeleteLockedLayer"];
            _isStatusBannerError = true;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
            return;
        }

        int entityCount = Document.Entities.Count(e =>
            string.Equals(e.LayerName, item.Name, StringComparison.OrdinalIgnoreCase));

        if (entityCount > 0)
        {
            bool confirmed = PromptConfirmDeleteLayer?.Invoke(item.Name, entityCount) ?? false;
            if (!confirmed)
            {
                return;
            }
        }

        CancelCurrentTool();
        ExecuteCommand(new RemoveLayerCommand(
            Document,
            item.Name,
            reassignEntitiesToDefault: entityCount > 0,
            $"Delete Layer {item.Name}"));
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedEntities.Count == 0)
        {
            return;
        }

        var toDelete = new List<CadEntity>();
        var remaining = new List<CadEntity>();
        bool anyLocked = false;

        foreach (CadEntity entity in SelectedEntities)
        {
            CadLayer layer = Document.GetEffectiveLayer(entity);
            if (!layer.IsVisible)
            {
                continue;
            }

            if (layer.IsLocked)
            {
                anyLocked = true;
                remaining.Add(entity);
            }
            else
            {
                toDelete.Add(entity);
            }
        }

        if (anyLocked)
        {
            OnLockedLayerBlocked();
        }

        if (toDelete.Count > 0)
        {
            CancelCurrentTool();
            SelectedEntities = remaining.Count == 0 ? Array.Empty<CadEntity>() : remaining;
            ExecuteCommand(new RemoveEntitiesCommand(Document, toDelete, "Delete Selected"));
        }
    }

    [RelayCommand]
    private void ZoomExtents() => ZoomExtentsRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ZoomIn() => ZoomInRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ZoomOut() => ZoomOutRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ResetView() => ResetViewRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ToggleCommandHistory() => IsCommandHistoryExpanded = !IsCommandHistoryExpanded;

    [RelayCommand]
    private void ExecuteCommandLine() => ExecuteCommandText(CommandInputText);

    public bool ExecuteCommandText(string? rawInput)
    {
        string trimmed = rawInput?.Trim() ?? string.Empty;
        CommandInputText = string.Empty;

        if (trimmed.Length == 0)
        {
            return false;
        }

        LastSubmittedCommand = trimmed;

        if (!CommandParser.TryParse(trimmed, out ParsedCommand? parsed) || parsed is null)
        {
            string unknownMsg = Loc.Format("Cmd_Unknown", trimmed);
            AppendCommandHistory($"> {trimmed} — {unknownMsg}");
            _statusBannerMessage = unknownMsg;
            _isStatusBannerError = true;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
            return false;
        }

        bool succeeded = true;
        string summary;

        switch (parsed.Kind)
        {
            case ParsedCommandKind.SelectTool when parsed.ToolId is not null:
                SelectTool(parsed.ToolId);
                summary = ActiveToolPrompt;
                break;

            case ParsedCommandKind.ZoomExtents:
                ZoomExtents();
                summary = Loc.Format("Cmd_Executed", Loc["Action_ZoomExtents"]);
                break;

            case ParsedCommandKind.ZoomIn:
                ZoomIn();
                summary = Loc.Format("Cmd_Executed", Loc["Action_ZoomIn"]);
                break;

            case ParsedCommandKind.ZoomOut:
                ZoomOut();
                summary = Loc.Format("Cmd_Executed", Loc["Action_ZoomOut"]);
                break;

            case ParsedCommandKind.Undo:
                if (UndoCommand.CanExecute(null))
                {
                    UndoCommand.Execute(null);
                    summary = Loc.Format("Cmd_Executed", Loc["Action_Undo"]);
                }
                else
                {
                    succeeded = false;
                    summary = Loc.Format("Cmd_CannotExecute", Loc["Action_Undo"]);
                }
                break;

            case ParsedCommandKind.Redo:
                if (RedoCommand.CanExecute(null))
                {
                    RedoCommand.Execute(null);
                    summary = Loc.Format("Cmd_Executed", Loc["Action_Redo"]);
                }
                else
                {
                    succeeded = false;
                    summary = Loc.Format("Cmd_CannotExecute", Loc["Action_Redo"]);
                }
                break;

            case ParsedCommandKind.Delete:
                if (HasSelectedEntity)
                {
                    DeleteSelectedCommand.Execute(null);
                    summary = Loc.Format("Cmd_Executed", Loc["Action_Delete"]);
                }
                else
                {
                    succeeded = false;
                    summary = Loc.Format("Cmd_CannotExecute", Loc["Action_Delete"]);
                }
                break;

            case ParsedCommandKind.Group:
                if (GroupSelectedCommand.CanExecute(null))
                {
                    GroupSelectedCommand.Execute(null);
                    summary = Loc.Format("Cmd_Executed", Loc["Action_Group"]);
                }
                else
                {
                    succeeded = false;
                    summary = Loc.Format("Cmd_CannotExecute", Loc["Action_Group"]);
                }
                break;

            case ParsedCommandKind.Ungroup:
                if (UngroupSelectedCommand.CanExecute(null))
                {
                    UngroupSelectedCommand.Execute(null);
                    summary = Loc.Format("Cmd_Executed", Loc["Action_Ungroup"]);
                }
                else
                {
                    succeeded = false;
                    summary = Loc.Format("Cmd_CannotExecute", Loc["Action_Ungroup"]);
                }
                break;

            case ParsedCommandKind.Explode:
                ExplodeSelected();
                summary = ActiveToolPrompt;
                break;

            case ParsedCommandKind.Join:
                JoinSelected();
                summary = ActiveToolPrompt;
                break;

            case ParsedCommandKind.ShowMetre:
                ShowMetreSummary();
                summary = Loc.Format("Cmd_Executed", Loc["Menu_MetreSummary"]);
                break;

            case ParsedCommandKind.ShowHelp:
                ShowHelp();
                summary = Loc.Format("Cmd_Executed", Loc["Menu_HelpGuide"]);
                break;

            default:
                succeeded = false;
                summary = Loc.Format("Cmd_Unknown", trimmed);
                break;
        }

        string arrow = IsArabic ? "←" : "→";
        AppendCommandHistory($"> {trimmed} {arrow} {summary}");
        if (!succeeded)
        {
            _statusBannerMessage = summary;
            _isStatusBannerError = true;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
        }

        return succeeded;
    }

    private void AppendCommandHistory(string entry)
    {
        CommandHistoryLine1 = CommandHistoryLine2;
        CommandHistoryLine2 = entry;
    }

    public bool ConfirmDiscardUnsavedChanges()
    {
        if (!IsDirty || PromptConfirmUnsavedChanges is null)
        {
            return true;
        }

        UnsavedChangesChoice choice = PromptConfirmUnsavedChanges();
        return choice switch
        {
            UnsavedChangesChoice.Discard => true,
            UnsavedChangesChoice.Save => SaveAndConfirmClean(),
            _ => false
        };
    }

    private bool SaveAndConfirmClean()
    {
        SaveDocument();
        return !IsDirty;
    }

    [RelayCommand]
    private void NewDocument()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        CancelCurrentTool();
        History.Clear();
        _sampleTitleKey = null;
        _statusBannerMessage = null;
        Document = CadDocument.CreateDefault();
        CurrentFilePath = null;
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        ResetViewRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void OpenSampleApartment()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        CancelCurrentTool();
        History.Clear();
        _sampleTitleKey = "File_SampleF2Title";
        _statusBannerMessage = null;
        CurrentFilePath = null;
        Document = SamplePlanGenerator.CreateSmallApartmentF2();
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        ZoomExtentsRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void OpenSample1ASLogement()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        CancelCurrentTool();
        History.Clear();
        _sampleTitleKey = "File_Sample1ASTitle";
        _statusBannerMessage = null;
        CurrentFilePath = null;
        Document = SamplePlanGenerator.Create1ASLogementPlan();
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        ZoomExtentsRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void OpenDocument()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        string? path = PromptOpenFile?.Invoke();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            CadDocument loaded = SpearCadSerializer.LoadFromFile(path);
            CancelCurrentTool();
            History.Clear();
            _sampleTitleKey = null;
            _statusBannerMessage = null;
            Document = loaded;
            CurrentFilePath = path;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            ZoomExtentsRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_OpenFailed", ex);
        }
    }

    [RelayCommand]
    private void SaveDocument()
    {
        if (string.IsNullOrWhiteSpace(CurrentFilePath))
        {
            SaveDocumentAs();
            return;
        }

        try
        {
            SpearCadSerializer.SaveToFile(Document, CurrentFilePath);
            History.MarkClean();
            _statusBannerMessage = null;
            OnPropertyChanged(nameof(ActiveToolPrompt));
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_SaveFailed", ex);
        }
    }

    [RelayCommand]
    private void SaveDocumentAs()
    {
        string suggested = !string.IsNullOrWhiteSpace(CurrentFilePath)
            ? Path.GetFileName(CurrentFilePath)
            : _sampleTitleKey == "File_Sample1ASTitle"
                ? "Logement_1AS.spearcad"
                : _sampleTitleKey == "File_SampleF2Title"
                    ? "Apartment_F2.spearcad"
                    : Loc["File_Untitled"];

        string? path = PromptSaveFile?.Invoke(suggested);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            SpearCadSerializer.SaveToFile(Document, path);
            History.MarkClean();
            _sampleTitleKey = null;
            _statusBannerMessage = null;
            CurrentFilePath = path;
            OnPropertyChanged(nameof(ActiveToolPrompt));
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_SaveFailed", ex);
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportPngAsync() =>
        ExportDocumentAsync(isSvg: false, "File_PngFilter", ".png", CadExportService.ExportToPng);

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportSvgAsync() =>
        ExportDocumentAsync(isSvg: true, "File_SvgFilter", ".svg", CadExportService.ExportToSvg);

    [RelayCommand]
    private void ImportDxf()
    {
        if (!ConfirmDiscardUnsavedChanges())
        {
            return;
        }

        string? path = PromptImportDxfFile?.Invoke();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            DxfImportResult result = DxfSerializer.LoadFromFile(path);
            CancelCurrentTool();
            History.Clear();
            _sampleTitleKey = null;
            CurrentFilePath = null;
            Document = result.Document;
            _statusBannerMessage = result.SkippedEntityCount > 0
                ? Loc.Format("Status_DxfImportWithSkipped", result.ImportedEntityCount, result.SkippedEntityCount)
                : Loc.Format("Status_DxfImportSuccess", result.ImportedEntityCount);
            _isStatusBannerError = false;
            OnPropertyChanged(nameof(WindowTitle));
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
            ZoomExtentsRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_OpenFailed", ex);
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportDxfAsync()
    {
        string? path = PromptExportFile?.Invoke(Loc["File_DxfFilter"], DxfSerializer.FileExtension, SuggestExportBaseName() + DxfSerializer.FileExtension);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        CadDocument snapshot = CloneDocumentForExport(Document);
        IsExporting = true;
        try
        {
            await Task.Run(() => DxfSerializer.SaveToFile(snapshot, path)).ConfigureAwait(true);
            _statusBannerMessage = Loc.Format("Status_ExportSuccess", Path.GetFileName(path));
            _isStatusBannerError = false;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_ExportFailed", ex);
        }
        finally
        {
            IsExporting = false;
        }
    }

    [RelayCommand]
    private void ShowMetreSummary()
    {
        QuantityTakeoffReport report = QuantityTakeoffEngine.Compute(Document);
        ShowMetreSummaryDialog?.Invoke(report);
    }

    [RelayCommand]
    private void ShowHelp() => ShowHelpDialog?.Invoke();

    public string SuggestExportBaseNameForDialogs() => SuggestExportBaseName();

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportPdfAsync()
    {
        string defaultTitle = _sampleTitleKey switch
        {
            "File_Sample1ASTitle" => Loc["Pdf_DefaultDrawingTitle"],
            "File_SampleF2Title" => Loc["File_SampleF2Title"],
            _ => !string.IsNullOrWhiteSpace(CurrentFilePath)
                ? Path.GetFileNameWithoutExtension(CurrentFilePath)
                : Loc["Pdf_DefaultDrawingTitle"]
        };

        PdfExportOptions options;
        if (PromptPdfExportOptions is not null)
        {
            PdfExportOptions? prompted = PromptPdfExportOptions(defaultTitle);
            if (prompted is null)
            {
                return;
            }

            options = prompted;
        }
        else
        {
            options = new PdfExportOptions(DrawingTitle: defaultTitle);
        }

        string? path = PromptExportFile?.Invoke(Loc["File_PdfFilter"], ".pdf", SuggestExportBaseName() + ".pdf");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        CadDocument snapshot = CloneDocumentForExport(Document);
        IsExporting = true;
        try
        {
            await Task.Run(() => CadExportService.ExportToPdf(snapshot, path, options)).ConfigureAwait(true);
            _statusBannerMessage = Loc.Format("Status_ExportSuccess", Path.GetFileName(path));
            _isStatusBannerError = false;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_ExportFailed", ex);
        }
        finally
        {
            IsExporting = false;
        }
    }

    private async Task ExportDocumentAsync(
        bool isSvg,
        string filterKey,
        string extension,
        Action<CadDocument, string, ExportOptions> exporter)
    {
        ExportOptions options;
        if (PromptExportOptions is not null)
        {
            ExportOptions? prompted = PromptExportOptions(isSvg);
            if (prompted is null)
            {
                return;
            }

            options = prompted;
        }
        else
        {
            options = new ExportOptions();
        }

        string? path = PromptExportFile?.Invoke(Loc[filterKey], extension, SuggestExportBaseName() + extension);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        CadDocument snapshot = CloneDocumentForExport(Document);
        IsExporting = true;
        try
        {
            await Task.Run(() => exporter(snapshot, path, options)).ConfigureAwait(true);
            _statusBannerMessage = Loc.Format("Status_ExportSuccess", Path.GetFileName(path));
            _isStatusBannerError = false;
            OnPropertyChanged(nameof(ActiveToolPrompt));
            OnPropertyChanged(nameof(IsStatusAlert));
        }
        catch (Exception ex)
        {
            ReportOperationError("Error_ExportFailed", ex);
        }
        finally
        {
            IsExporting = false;
        }
    }

    private static CadDocument CloneDocumentForExport(CadDocument source)
    {
        var copy = new CadDocument
        {
            FormatVersion = source.FormatVersion,
            Units = source.Units,
            ActiveLayerName = source.ActiveLayerName,
            Layers = source.Layers.Select(l => l.Clone()).ToList(),
            Entities = source.Entities.Select(e => e.Clone()).ToList()
        };
        return copy;
    }

    private void ReportOperationError(string resourceKey, Exception ex)
    {
        string message = Loc.Format(resourceKey, ex.Message);
        _statusBannerMessage = message;
        _isStatusBannerError = true;
        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        ShowErrorMessage?.Invoke(Loc["Error_DialogTitle"], message);
    }

    [RelayCommand]
    private void ExitApplication() => RequestCloseWindow?.Invoke();

    private string SuggestExportBaseName()
    {
        if (!string.IsNullOrWhiteSpace(CurrentFilePath))
        {
            return Path.GetFileNameWithoutExtension(CurrentFilePath);
        }

        return _sampleTitleKey switch
        {
            "File_Sample1ASTitle" => "Logement_1AS",
            "File_SampleF2Title" => "Apartment_F2",
            _ => "SpearCAD_Drawing"
        };
    }

    public void ApplyUserSettings(UserAppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SetLanguage(settings.Language);
        IsLightCanvas = settings.IsLightCanvas;
    }

    [RelayCommand]
    private void SetLanguage(string languageCode)
    {
        Loc.SetLanguage(languageCode);
        _statusBannerMessage = null;
        _isStatusBannerError = false;
        _showingLockedWarning = false;
        RebuildHatchPatternChoices();
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(IsFrench));
        OnPropertyChanged(nameof(IsArabic));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ActiveToolPrompt));
        OnPropertyChanged(nameof(IsStatusAlert));
        OnPropertyChanged(nameof(SelectedEntityTypeText));
        OnPropertyChanged(nameof(SelectedEntityDimensionsText));
        OnPropertyChanged(nameof(MultiSelectionText));
        OnPropertyChanged(nameof(CanvasThemeToggleLabel));
    }

    private void CancelCurrentTool()
    {
        ClearCanvasTransientInputRequested?.Invoke(this, EventArgs.Empty);
        ActiveTool.Cancel(new ToolContext
        {
            Document = Document,
            GetWorldHitTolerance = () => 0.1,
            GetSelectedEntities = () => SelectedEntities,
            SetSelection = UpdateSelection,
            ToggleSelection = _ => { },
            ClearSelection = () => SelectedEntities = Array.Empty<CadEntity>(),
            IsShiftDown = () => false,
            WorldToScreen = p => p,
            ExecuteCommand = _ => { },
            CommitEntity = _ => { },
            NotifyEntityModified = () => { },
            RequestRedraw = BumpRenderVersion,
            NotifyPromptChanged = () => OnPropertyChanged(nameof(ActiveToolPrompt)),
            NotifyLockedLayerBlocked = () => { }
        });
        OnPropertyChanged(nameof(ActiveToolPrompt));
    }

    private void OnLayerFlagToggled(CadLayer layer, LayerFlagKind kind, bool oldValue, bool newValue)
    {
        CancelCurrentTool();
        ExecuteCommand(new ToggleLayerFlagCommand(layer, kind, oldValue, newValue, $"Toggle {layer.Name} {kind}"));
    }

    private void SyncAfterHistoryChange()
    {
        SyncLayersInPlaceOrRebuild();

        if (SelectedEntities.Count > 0)
        {
            var presentIds = new HashSet<Guid>(Document.Entities.Select(e => e.Id));
            List<CadEntity> surviving = SelectedEntities
                .Where(e => presentIds.Contains(e.Id) && Document.GetEffectiveLayer(e).IsVisible)
                .ToList();
            if (surviving.Count != SelectedEntities.Count)
            {
                SelectedEntities = surviving.Count == 0 ? Array.Empty<CadEntity>() : surviving;
            }
        }

        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(ActiveLayerName));
        OnPropertyChanged(nameof(DocumentEntitiesCount));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        NotifySelectionProperties();
        BumpRenderVersion();
    }

    private void SyncLayersInPlaceOrRebuild()
    {
        if (Layers.Count != Document.Layers.Count)
        {
            RebuildLayers();
            return;
        }

        for (int i = 0; i < Layers.Count; i++)
        {
            if (!ReferenceEquals(Layers[i].Model, Document.Layers[i]))
            {
                RebuildLayers();
                return;
            }
        }

        for (int i = 0; i < Layers.Count; i++)
        {
            LayerItemViewModel vm = Layers[i];
            vm.IsActive = string.Equals(vm.Name, Document.ActiveLayerName, StringComparison.OrdinalIgnoreCase);
            vm.SyncFromModel();
        }
    }

    private void RebuildLayers()
    {
        Layers.Clear();
        foreach (CadLayer layer in Document.Layers)
        {
            var vm = new LayerItemViewModel(layer, OnLayerFlagToggled)
            {
                IsActive = string.Equals(layer.Name, Document.ActiveLayerName, StringComparison.OrdinalIgnoreCase)
            };
            Layers.Add(vm);
        }
    }

    private void BumpRenderVersion() => RenderVersion++;

    private void NotifyToolFlags()
    {
        OnPropertyChanged(nameof(IsSelectTool));
        OnPropertyChanged(nameof(IsPanTool));
        OnPropertyChanged(nameof(IsLineTool));
        OnPropertyChanged(nameof(IsRectangleTool));
        OnPropertyChanged(nameof(IsPolylineTool));
        OnPropertyChanged(nameof(IsCircleTool));
        OnPropertyChanged(nameof(IsArcTool));
        OnPropertyChanged(nameof(IsMoveTool));
        OnPropertyChanged(nameof(IsCopyTool));
        OnPropertyChanged(nameof(IsRotateTool));
        OnPropertyChanged(nameof(IsMirrorTool));
        OnPropertyChanged(nameof(IsOffsetTool));
        OnPropertyChanged(nameof(IsTrimTool));
        OnPropertyChanged(nameof(IsExtendTool));
        OnPropertyChanged(nameof(IsFilletTool));
        OnPropertyChanged(nameof(IsChamferTool));
        OnPropertyChanged(nameof(IsScaleTool));
        OnPropertyChanged(nameof(IsStretchTool));
        OnPropertyChanged(nameof(IsArrayTool));
        OnPropertyChanged(nameof(IsDimensionTool));
        OnPropertyChanged(nameof(IsTextTool));
        OnPropertyChanged(nameof(IsHatchTool));
        OnPropertyChanged(nameof(HasContextualOptions));
    }

    private void NotifySelectionProperties()
    {
        OnPropertyChanged(nameof(HasSelectedEntity));
        OnPropertyChanged(nameof(IsSingleSelection));
        OnPropertyChanged(nameof(IsMultiSelection));
        OnPropertyChanged(nameof(IsSelectedTextEntity));
        OnPropertyChanged(nameof(SelectedEntity));
        OnPropertyChanged(nameof(MultiSelectionText));
        OnPropertyChanged(nameof(SelectedEntityTypeText));
        OnPropertyChanged(nameof(SelectedEntityLayerName));
        OnPropertyChanged(nameof(SelectedEntityDimensionsText));
        OnPropertyChanged(nameof(CanGroupSelected));
        OnPropertyChanged(nameof(CanUngroupSelected));
        GroupSelectedCommand.NotifyCanExecuteChanged();
        UngroupSelectedCommand.NotifyCanExecuteChanged();
    }
}
