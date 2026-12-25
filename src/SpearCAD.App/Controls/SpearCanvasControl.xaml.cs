using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SpearCAD.App.Localization;
using SpearCAD.App.Rendering;
using SpearCAD.App.Tools;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Snapping;

namespace SpearCAD.App.Controls;

/// <summary>
/// Interactive 2D CAD drafting viewport backed by SkiaSharp (<see cref="SkiaSharp.Views.WPF.SKElement"/>).
/// Integrates 6px selection, Window/Crossing marquees, Grip editing, OSNAP (F3), Ortho (F8),
/// Grid Snap (F7), and Floating Dynamic Dimension Input.
/// </summary>
public partial class SpearCanvasControl : UserControl
{
    private const double ZoomFactorPerWheelNotch = 1.15;
    private const double HitToleranceScreenDips = 6.0;
    private const double SnapApertureScreenDips = 12.0;

    private static readonly SolidColorBrush PassiveBorderBrush = new(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly SolidColorBrush ActiveTypingBorderBrush = new(Color.FromRgb(0x38, 0xBD, 0xF8));

    private readonly ViewportCamera _camera = new();
    private CadCanvasRenderer? _renderer;
    private bool _hasInitializedCamera;
    private bool _isPanning;
    private bool _isSpaceHeld;
    private Point2D _lastPanScreen;
    private Point2D? _cursorScreen;
    private SnapResult? _activeSnap;
    private DateTime _lastMiddleClickUtc = DateTime.MinValue;
    private Point2D _lastMiddleClickScreen;

    private bool _isTypingDimension;
    private string _dimensionBuffer = string.Empty;

    public static readonly DependencyProperty DocumentProperty = DependencyProperty.Register(
        nameof(Document),
        typeof(CadDocument),
        typeof(SpearCanvasControl),
        new PropertyMetadata(null, OnVisualStateChanged));

    public static readonly DependencyProperty ActiveToolProperty = DependencyProperty.Register(
        nameof(ActiveTool),
        typeof(IDrawingTool),
        typeof(SpearCanvasControl),
        new PropertyMetadata(null, OnActiveToolChanged));

    public static readonly DependencyProperty SelectedEntitiesProperty = DependencyProperty.Register(
        nameof(SelectedEntities),
        typeof(IReadOnlyList<CadEntity>),
        typeof(SpearCanvasControl),
        new PropertyMetadata(Array.Empty<CadEntity>(), OnVisualStateChanged));

    public static readonly DependencyProperty IsGridSnapEnabledProperty = DependencyProperty.Register(
        nameof(IsGridSnapEnabled),
        typeof(bool),
        typeof(SpearCanvasControl),
        new PropertyMetadata(false, OnVisualStateChanged));

    public static readonly DependencyProperty IsOrthoEnabledProperty = DependencyProperty.Register(
        nameof(IsOrthoEnabled),
        typeof(bool),
        typeof(SpearCanvasControl),
        new PropertyMetadata(false, OnVisualStateChanged));

    public static readonly DependencyProperty IsObjectSnapEnabledProperty = DependencyProperty.Register(
        nameof(IsObjectSnapEnabled),
        typeof(bool),
        typeof(SpearCanvasControl),
        new PropertyMetadata(true, OnVisualStateChanged));

    public static readonly DependencyProperty LocalizationProperty = DependencyProperty.Register(
        nameof(Localization),
        typeof(LocalizationService),
        typeof(SpearCanvasControl),
        new PropertyMetadata(null));

    public static readonly DependencyProperty RenderVersionProperty = DependencyProperty.Register(
        nameof(RenderVersion),
        typeof(int),
        typeof(SpearCanvasControl),
        new PropertyMetadata(0, OnVisualStateChanged));

    public static readonly DependencyProperty IsLightCanvasProperty = DependencyProperty.Register(
        nameof(IsLightCanvas),
        typeof(bool),
        typeof(SpearCanvasControl),
        new PropertyMetadata(false, OnVisualStateChanged));

    public CadDocument? Document
    {
        get => (CadDocument?)GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    public IDrawingTool? ActiveTool
    {
        get => (IDrawingTool?)GetValue(ActiveToolProperty);
        set => SetValue(ActiveToolProperty, value);
    }

    public IReadOnlyList<CadEntity> SelectedEntities
    {
        get => (IReadOnlyList<CadEntity>)GetValue(SelectedEntitiesProperty);
        set => SetValue(SelectedEntitiesProperty, value);
    }

    public bool IsGridSnapEnabled
    {
        get => (bool)GetValue(IsGridSnapEnabledProperty);
        set => SetValue(IsGridSnapEnabledProperty, value);
    }

    public bool IsOrthoEnabled
    {
        get => (bool)GetValue(IsOrthoEnabledProperty);
        set => SetValue(IsOrthoEnabledProperty, value);
    }

    public bool IsObjectSnapEnabled
    {
        get => (bool)GetValue(IsObjectSnapEnabledProperty);
        set => SetValue(IsObjectSnapEnabledProperty, value);
    }

    public LocalizationService? Localization
    {
        get => (LocalizationService?)GetValue(LocalizationProperty);
        set => SetValue(LocalizationProperty, value);
    }

    public int RenderVersion
    {
        get => (int)GetValue(RenderVersionProperty);
        set => SetValue(RenderVersionProperty, value);
    }

    public bool IsLightCanvas
    {
        get => (bool)GetValue(IsLightCanvasProperty);
        set => SetValue(IsLightCanvasProperty, value);
    }

    public event EventHandler<Point2D>? CursorWorldMoved;
    public event EventHandler<double>? ZoomChanged;
    public event EventHandler<IReadOnlyList<CadEntity>>? SelectionUpdated;
    public event EventHandler<CadEntity>? EntityCommitted;
    public event EventHandler? EntityModified;
    public event EventHandler? ToolPromptChanged;
    public event EventHandler? LockedLayerBlocked;
    public event EventHandler? DeleteSelectedRequested;
    public event EventHandler? EscapeRequested;

    public Action<ICommandAction>? ExecuteCommandHandler { get; set; }
    public Func<bool?>? ConfirmMirrorEraseSource { get; set; }
    public Func<TextDialogInput?, TextDialogInput?>? PromptTextInput { get; set; }

    public SpearCanvasControl()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        SizeChanged += OnControlSizeChanged;
        MouseDown += OnCanvasMouseDown;
        MouseMove += OnCanvasMouseMove;
        MouseUp += OnCanvasMouseUp;
        MouseWheel += OnCanvasMouseWheel;
        MouseLeave += OnCanvasMouseLeave;
        KeyDown += OnCanvasKeyDown;
        KeyUp += OnCanvasKeyUp;
        TextInput += OnCanvasTextInput;
    }

    public void RequestRedraw()
    {
        UpdateDynamicInputOverlay();
        SkiaSurface.InvalidateVisual();
    }

    public void ZoomExtents()
    {
        if (Document is null)
        {
            return;
        }

        _camera.ZoomToExtents(Document.GetExtents(), ActualWidth, ActualHeight);
        ZoomChanged?.Invoke(this, _camera.Zoom);
        RequestRedraw();
    }

    public void ZoomIn()
    {
        Point2D center = new(Math.Max(1.0, ActualWidth) * 0.5, Math.Max(1.0, ActualHeight) * 0.5);
        _camera.ZoomAt(center, 1.25);
        ZoomChanged?.Invoke(this, _camera.Zoom);
        RequestRedraw();
    }

    public void ZoomOut()
    {
        Point2D center = new(Math.Max(1.0, ActualWidth) * 0.5, Math.Max(1.0, ActualHeight) * 0.5);
        _camera.ZoomAt(center, 1.0 / 1.25);
        ZoomChanged?.Invoke(this, _camera.Zoom);
        RequestRedraw();
    }

    public void ResetView()
    {
        _camera.ResetToDefaultView(ActualWidth, ActualHeight);
        ZoomChanged?.Invoke(this, _camera.Zoom);
        RequestRedraw();
    }

    public bool IsTypingDimension => _isTypingDimension;

    public void ClearDynamicInput()
    {
        _isTypingDimension = false;
        _dimensionBuffer = string.Empty;
        UpdateDynamicInputOverlay();
    }

    public double MeasureWorldWidth(string text, double textHeightWorld) =>
        GetRenderer().MeasureWorldWidth(text, textHeightWorld);

    public void DisposeRenderer()
    {
        _renderer?.Dispose();
        _renderer = null;
    }

    private CadCanvasRenderer GetRenderer() => _renderer ??= new CadCanvasRenderer();

    private static void OnVisualStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SpearCanvasControl control)
        {
            control.RequestRedraw();
        }
    }

    private static void OnActiveToolChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SpearCanvasControl control)
        {
            control._activeSnap = null;
            control.ClearDynamicInput();
            control.Cursor = control.ActiveTool is PanTool ? Cursors.Hand : Cursors.Cross;
            control.RequestRedraw();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        InitializeCameraIfReady();
        ZoomChanged?.Invoke(this, _camera.Zoom);
        RequestRedraw();
    }

    private void OnControlSizeChanged(object sender, SizeChangedEventArgs e)
    {
        InitializeCameraIfReady();
        RequestRedraw();
    }

    private void InitializeCameraIfReady()
    {
        if (_hasInitializedCamera || ActualWidth <= 10.0 || ActualHeight <= 10.0)
        {
            return;
        }

        _camera.ResetToDefaultView(ActualWidth, ActualHeight);
        _hasInitializedCamera = true;
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        float widthDip = (float)ActualWidth;
        float heightDip = (float)ActualHeight;
        if (widthDip <= 0f || heightDip <= 0f)
        {
            return;
        }

        SKCanvas canvas = e.Surface.Canvas;
        float scaleX = e.Info.Width / widthDip;
        float scaleY = e.Info.Height / heightDip;

        canvas.Save();
        canvas.Scale(scaleX, scaleY);

        CadDocument doc = Document ?? CadDocument.CreateDefault();
        string? snapLabel = _activeSnap is SnapResult snap ? GetSnapLabel(snap.Type) : null;

        GetRenderer().Render(
            canvas,
            widthDip,
            heightDip,
            doc,
            _camera,
            SelectedEntities ?? Array.Empty<CadEntity>(),
            ActiveTool,
            _activeSnap,
            snapLabel,
            _cursorScreen,
            IsLightCanvas);

        canvas.Restore();
    }

    private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        Focus();
        Point2D screenPos = ToPoint2D(e.GetPosition(this));

        if (e.ChangedButton == MouseButton.Middle)
        {
            DateTime now = DateTime.UtcNow;
            bool isDoubleMiddleClick = e.ClickCount >= 2 ||
                ((now - _lastMiddleClickUtc).TotalMilliseconds <= 400.0 &&
                 screenPos.DistanceTo(_lastMiddleClickScreen) <= 6.0);

            _lastMiddleClickUtc = now;
            _lastMiddleClickScreen = screenPos;

            if (isDoubleMiddleClick)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }

            StartPanning(screenPos);
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Left && (_isSpaceHeld || ActiveTool is PanTool))
        {
            StartPanning(screenPos);
            e.Handled = true;
            return;
        }

        if (e.ChangedButton == MouseButton.Right && ActiveTool is PanTool)
        {
            EscapeRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (Document is null || ActiveTool is null)
        {
            return;
        }

        ToolMouseButton? toolButton = e.ChangedButton switch
        {
            MouseButton.Left => ToolMouseButton.Left,
            MouseButton.Right => ToolMouseButton.Right,
            _ => null
        };

        if (toolButton is null)
        {
            return;
        }

        if (toolButton == ToolMouseButton.Left)
        {
            CaptureMouse();
        }

        Point2D worldPoint = ResolveInputPoint(screenPos);
        ActiveTool.OnMouseDown(worldPoint, toolButton.Value, CreateToolContext());
        ClearDynamicInput();
        e.Handled = true;
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        Point2D screenPos = ToPoint2D(e.GetPosition(this));
        _cursorScreen = screenPos;

        if (_isPanning)
        {
            Vector2D delta = screenPos - _lastPanScreen;
            _lastPanScreen = screenPos;
            _camera.PanByScreenDelta(delta);
            _activeSnap = null;
            RequestRedraw();
            CursorWorldMoved?.Invoke(this, _camera.ScreenToWorld.Transform(screenPos));
            return;
        }

        Point2D worldPoint = ResolveInputPoint(screenPos);
        CursorWorldMoved?.Invoke(this, worldPoint);

        if (Document is not null && ActiveTool is not null)
        {
            ActiveTool.OnMouseMove(worldPoint, CreateToolContext());
        }

        RequestRedraw();
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        Point2D screenPos = ToPoint2D(e.GetPosition(this));

        if (_isPanning && (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left))
        {
            StopPanning();
            e.Handled = true;
            return;
        }

        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        if (Document is null || ActiveTool is null)
        {
            return;
        }

        if (e.ChangedButton == MouseButton.Left)
        {
            Point2D worldPoint = ResolveInputPoint(screenPos);
            ActiveTool.OnMouseUp(worldPoint, ToolMouseButton.Left, CreateToolContext());
            RequestRedraw();
            e.Handled = true;
        }
    }

    private void OnCanvasMouseWheel(object sender, MouseWheelEventArgs e)
    {
        Point2D screenPos = ToPoint2D(e.GetPosition(this));
        double factor = e.Delta > 0 ? ZoomFactorPerWheelNotch : 1.0 / ZoomFactorPerWheelNotch;
        _camera.ZoomAt(screenPos, factor);

        ZoomChanged?.Invoke(this, _camera.Zoom);
        CursorWorldMoved?.Invoke(this, _camera.ScreenToWorld.Transform(screenPos));
        RequestRedraw();
        e.Handled = true;
    }

    private void OnCanvasMouseLeave(object sender, MouseEventArgs e)
    {
        _cursorScreen = null;
        _activeSnap = null;
        RequestRedraw();
    }

    public bool HandleViewportKeyDown(Key key)
    {
        if (key == Key.Escape)
        {
            ClearDynamicInput();
            _activeSnap = null;
            if (Document is not null && ActiveTool is not null)
            {
                ActiveTool.Cancel(CreateToolContext());
            }

            EscapeRequested?.Invoke(this, EventArgs.Empty);
            RequestRedraw();
            return true;
        }

        if (_isTypingDimension)
        {
            if (key == Key.Back)
            {
                if (_dimensionBuffer.Length > 0)
                {
                    _dimensionBuffer = _dimensionBuffer[..^1];
                    if (_dimensionBuffer.Length == 0)
                    {
                        _isTypingDimension = false;
                    }
                    UpdateDynamicInputOverlay();
                }
                return true;
            }

            if (key == Key.Enter)
            {
                TryCommitTypedDimension();
                return true;
            }

            if (key == Key.Delete)
            {
                return true;
            }

            return false;
        }

        if (key == Key.Space)
        {
            _isSpaceHeld = true;
            Cursor = Cursors.Hand;
            return true;
        }

        if (key == Key.Z)
        {
            ZoomExtents();
            return true;
        }

        if (key == Key.Delete && SelectedEntities.Count > 0)
        {
            DeleteSelectedRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (Document is not null && ActiveTool is not null && ActiveTool.OnKeyDown(key, CreateToolContext()))
        {
            RequestRedraw();
            return true;
        }

        return false;
    }

    public void HandleViewportKeyUp(Key key)
    {
        if (key == Key.Space && _isSpaceHeld)
        {
            _isSpaceHeld = false;
            if (!_isPanning)
            {
                Cursor = ActiveTool is PanTool ? Cursors.Hand : Cursors.Cross;
            }
        }
    }

    public bool HandleViewportTextInput(string text)
    {
        DynamicInputInfo? info = ActiveTool?.GetDynamicInputInfo();
        if (string.IsNullOrEmpty(text) || Document is null || info is null)
        {
            return false;
        }

        bool acceptedAny = false;
        foreach (char ch in text)
        {
            bool allowMinus = ch == '-' && info.Mode == DynamicInputMode.Angle && _dimensionBuffer.Length == 0;
            if (char.IsDigit(ch) || ch is '.' or ',' or 'x' or 'X' or ';' or ' ' || allowMinus)
            {
                if (!_isTypingDimension && ch == ' ')
                {
                    continue;
                }

                _isTypingDimension = true;
                _dimensionBuffer += ch;
                acceptedAny = true;
            }
        }

        if (acceptedAny)
        {
            if (!IsFocused)
            {
                Focus();
            }

            UpdateDynamicInputOverlay();
        }

        return acceptedAny;
    }

    private void OnCanvasKeyDown(object sender, KeyEventArgs e)
    {
        if (HandleViewportKeyDown(e.Key))
        {
            e.Handled = true;
        }
    }

    private void OnCanvasKeyUp(object sender, KeyEventArgs e)
    {
        HandleViewportKeyUp(e.Key);
    }

    private void OnCanvasTextInput(object sender, TextCompositionEventArgs e)
    {
        if (HandleViewportTextInput(e.Text))
        {
            e.Handled = true;
        }
    }

    private Point2D ResolveInputPoint(Point2D screenPos)
    {
        Point2D rawWorld = _camera.ScreenToWorld.Transform(screenPos);

        // Single-pick, marquee drag, and Trim/Offset entity selection use raw cursor coordinates.
        bool shouldSnap = Document is not null &&
                          ActiveTool is not null &&
                          ActiveTool.UseSnapping &&
                          (ActiveTool is not SelectTool select || select.ActiveGrip is not null);

        if (!shouldSnap)
        {
            _activeSnap = null;
            return rawWorld;
        }

        var options = new SnapOptions
        {
            IsObjectSnapEnabled = IsObjectSnapEnabled,
            IsGridSnapEnabled = IsGridSnapEnabled,
            IsOrthoEnabled = IsOrthoEnabled,
            GridSpacing = _camera.GetActiveGridSpacing(),
            EnabledSnaps = SnapType.AllObjectSnaps
        };

        double apertureWorld = SnapApertureScreenDips / _camera.Zoom;
        SnapResolution resolution = SnapEngine.ResolvePoint(
            Document!,
            rawWorld,
            apertureWorld,
            options,
            ActiveTool!.BasePoint,
            ActiveTool.SnapExcludedEntity);

        _activeSnap = resolution.ObjectSnap;
        return resolution.Point;
    }

    private void TryCommitTypedDimension()
    {
        if (Document is null || ActiveTool is null)
        {
            return;
        }

        DynamicInputInfo? info = ActiveTool.GetDynamicInputInfo();
        if (info is null)
        {
            ClearDynamicInput();
            return;
        }

        if (TryParseDimensionBuffer(_dimensionBuffer, info.Mode, out double primary, out double? secondary))
        {
            ActiveTool.TryCommitNumericInput(primary, secondary, CreateToolContext());
        }

        ClearDynamicInput();
        RequestRedraw();
    }

    private static bool TryParseDimensionBuffer(
        string buffer,
        DynamicInputMode mode,
        out double primary,
        out double? secondary)
    {
        primary = 0.0;
        secondary = null;
        string trimmed = buffer.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return false;
        }

        if (mode == DynamicInputMode.Angle)
        {
            string normalized = trimmed.Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double degrees) &&
                double.IsFinite(degrees))
            {
                primary = degrees;
                return true;
            }

            return false;
        }

        if (mode == DynamicInputMode.WidthAndHeight)
        {
            string[] parts = SplitDimensionParts(trimmed);
            if (parts.Length == 2 &&
                TryParsePositiveNumber(parts[0], out double w) &&
                TryParsePositiveNumber(parts[1], out double h))
            {
                primary = w;
                secondary = h;
                return true;
            }
        }

        if (TryParsePositiveNumber(trimmed, out double single))
        {
            primary = single;
            return true;
        }

        return false;
    }

    private static string[] SplitDimensionParts(string input)
    {
        if (input.IndexOfAny(['x', 'X', ';', ' ']) >= 0)
        {
            return input.Split(['x', 'X', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        // If user typed "4.20,3.50" (dot + comma) or "4,20,3,50" (two commas), split appropriately.
        int commaCount = input.Count(c => c == ',');
        if (commaCount == 1 && input.Contains('.'))
        {
            return input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        if (commaCount == 2)
        {
            int mid = input.IndexOf(',', input.IndexOf(',') + 1);
            if (mid > 0)
            {
                return [input[..mid].Trim(), input[(mid + 1)..].Trim()];
            }
        }

        return [input];
    }

    private static bool TryParsePositiveNumber(string text, out double value)
    {
        string normalized = text.Trim().Replace(',', '.');
        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
               value > 1e-6;
    }

    private void UpdateDynamicInputOverlay()
    {
        DynamicInputInfo? info = ActiveTool?.GetDynamicInputInfo();
        if (info is null || _cursorScreen is not Point2D cursor)
        {
            DynamicInputOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        if (_isTypingDimension)
        {
            DynamicInputOverlay.BorderBrush = ActiveTypingBorderBrush;
            DynamicInputText.Text = info.Mode switch
            {
                DynamicInputMode.WidthAndHeight => $"W×H: {_dimensionBuffer}_ m",
                DynamicInputMode.Angle => $"∠: {_dimensionBuffer}_°",
                DynamicInputMode.OffsetDistance => $"d: {_dimensionBuffer}_ m",
                DynamicInputMode.HatchSpacing => $"s: {_dimensionBuffer}_ m",
                _ => $"L: {_dimensionBuffer}_ m"
            };
        }
        else
        {
            DynamicInputOverlay.BorderBrush = PassiveBorderBrush;
            DynamicInputText.Text = info.Mode switch
            {
                DynamicInputMode.WidthAndHeight => string.Format(
                    CultureInfo.InvariantCulture, "{0:F2} × {1:F2} m", info.PrimaryValue, info.SecondaryValue ?? 0.0),
                DynamicInputMode.Angle => string.Format(
                    CultureInfo.InvariantCulture, "∠ {0:F1}°", info.PrimaryValue),
                DynamicInputMode.OffsetDistance => string.Format(
                    CultureInfo.InvariantCulture, "d = {0:F2} m", info.PrimaryValue),
                DynamicInputMode.HatchSpacing => string.Format(
                    CultureInfo.InvariantCulture, "s = {0:F2} m", info.PrimaryValue),
                _ => string.Format(CultureInfo.InvariantCulture, "{0:F2} m", info.PrimaryValue)
            };
        }

        DynamicInputOverlay.Visibility = Visibility.Visible;
        DynamicInputOverlay.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        double boxW = Math.Max(DynamicInputOverlay.DesiredSize.Width, 64.0);
        double boxH = Math.Max(DynamicInputOverlay.DesiredSize.Height, 24.0);
        double left = Math.Clamp(cursor.X + 18.0, 6.0, Math.Max(6.0, ActualWidth - boxW - 6.0));
        double top = Math.Clamp(cursor.Y + 18.0, 6.0, Math.Max(6.0, ActualHeight - boxH - 6.0));

        Canvas.SetLeft(DynamicInputOverlay, left);
        Canvas.SetTop(DynamicInputOverlay, top);
    }

    private string? GetSnapLabel(SnapType snapType)
    {
        string? key = snapType switch
        {
            SnapType.Endpoint => "Snap_Endpoint",
            SnapType.Midpoint => "Snap_Midpoint",
            SnapType.Center => "Snap_Center",
            SnapType.Quadrant => "Snap_Quadrant",
            SnapType.Intersection => "Snap_Intersection",
            SnapType.Perpendicular => "Snap_Perpendicular",
            _ => null
        };

        if (key is null)
        {
            return null;
        }

        return Localization is not null ? Localization[key] : snapType.ToString();
    }

    private void StartPanning(Point2D screenPos)
    {
        _isPanning = true;
        _lastPanScreen = screenPos;
        Cursor = Cursors.ScrollAll;
        CaptureMouse();
    }

    private void StopPanning()
    {
        _isPanning = false;
        Cursor = (_isSpaceHeld || ActiveTool is PanTool) ? Cursors.Hand : Cursors.Cross;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }
    }

    private ToolContext CreateToolContext() => new()
    {
        Document = Document!,
        GetWorldHitTolerance = () => HitToleranceScreenDips / _camera.Zoom,
        GetSelectedEntities = () => SelectedEntities ?? Array.Empty<CadEntity>(),
        SetSelection = entities => SelectionUpdated?.Invoke(this, entities),
        ToggleSelection = entity =>
        {
            var next = new List<CadEntity>(SelectedEntities ?? Array.Empty<CadEntity>());
            if (!next.Remove(entity))
            {
                next.Add(entity);
            }
            SelectionUpdated?.Invoke(this, next);
        },
        ClearSelection = () => SelectionUpdated?.Invoke(this, Array.Empty<CadEntity>()),
        IsShiftDown = () => (Keyboard.Modifiers & ModifierKeys.Shift) != 0,
        WorldToScreen = worldPt => _camera.WorldToScreen.Transform(worldPt),
        ExecuteCommand = action =>
        {
            if (ExecuteCommandHandler is not null)
            {
                ExecuteCommandHandler(action);
            }
            else
            {
                action.Execute();
            }
        },
        CommitEntity = entity =>
        {
            var addCmd = new AddEntitiesCommand(Document!, [entity], $"Add {entity.GetType().Name}");
            if (ExecuteCommandHandler is not null)
            {
                ExecuteCommandHandler(addCmd);
            }
            else
            {
                addCmd.Execute();
            }

            SelectionUpdated?.Invoke(this, [entity]);
            EntityCommitted?.Invoke(this, entity);
        },
        NotifyEntityModified = () => EntityModified?.Invoke(this, EventArgs.Empty),
        RequestRedraw = RequestRedraw,
        NotifyPromptChanged = () => ToolPromptChanged?.Invoke(this, EventArgs.Empty),
        NotifyLockedLayerBlocked = () => LockedLayerBlocked?.Invoke(this, EventArgs.Empty),
        ConfirmMirrorEraseSource = () => ConfirmMirrorEraseSource?.Invoke(),
        PromptTextInput = initial => PromptTextInput?.Invoke(initial),
        MeasureTextWorldWidth = MeasureWorldWidth
    };

    private static Point2D ToPoint2D(Point wpfPoint) => new(wpfPoint.X, wpfPoint.Y);
}
