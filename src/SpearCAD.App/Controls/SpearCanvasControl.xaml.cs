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
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpearCAD.App.Controls;

/// <summary>
/// Interactive 2D CAD drafting viewport backed by SkiaSharp (<see cref="SkiaSharp.Views.WPF.SKElement"/>).
/// Integrates 6px selection, Window/Crossing marquees, Grip editing, OSNAP (F3), Ortho (F8),
/// Grid Snap (F7), and Floating Dynamic Dimension Input.
/// </summary>
public partial class SpearCanvasControl : UserControl, IDisposable
{
    private const double ZoomFactorPerWheelNotch = 1.15;
    private const double HitToleranceScreenDips = 6.0;
    private const double SnapApertureScreenDips = 12.0;

    private static readonly SolidColorBrush DarkCanvasBgBrush = new(Color.FromRgb(0x1A, 0x1D, 0x24));
    private static readonly SolidColorBrush LightCanvasBgBrush = new(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush DarkOverlayBgBrush = new(Color.FromArgb(0xEE, 0x18, 0x1B, 0x22));
    private static readonly SolidColorBrush LightOverlayBgBrush = new(Color.FromArgb(0xF5, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush DarkOverlayFgBrush = new(Color.FromRgb(0xE2, 0xE8, 0xF0));
    private static readonly SolidColorBrush LightOverlayFgBrush = new(Color.FromRgb(0x0F, 0x17, 0x2A));
    private static readonly SolidColorBrush PassiveBorderBrush = new(Color.FromRgb(0x47, 0x55, 0x69));
    private static readonly SolidColorBrush ActiveTypingBorderBrush = new(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush LightPassiveBorderBrush = new(Color.FromRgb(0x94, 0xA3, 0xB8));
    private static readonly SolidColorBrush LightActiveTypingBorderBrush = new(Color.FromRgb(0x02, 0x84, 0xC7));

    private readonly ViewportCamera _camera = new();
    private CadCanvasRenderer? _renderer;
    private bool _isDisposed;
    private bool _redrawRequestedInMove;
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

    static SpearCanvasControl()
    {
        DarkCanvasBgBrush.Freeze();
        LightCanvasBgBrush.Freeze();
        DarkOverlayBgBrush.Freeze();
        LightOverlayBgBrush.Freeze();
        DarkOverlayFgBrush.Freeze();
        LightOverlayFgBrush.Freeze();
        PassiveBorderBrush.Freeze();
        ActiveTypingBorderBrush.Freeze();
        LightPassiveBorderBrush.Freeze();
        LightActiveTypingBorderBrush.Freeze();
    }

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
    }

    public void RequestRedraw()
    {
        if (_isDisposed)
        {
            return;
        }

        _redrawRequestedInMove = true;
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
        _isDisposed ? Math.Max(0.05, textHeightWorld) * 0.5 : GetRenderer().MeasureWorldWidth(text, textHeightWorld);

    public void Dispose() => DisposeRenderer();

    public void DisposeRenderer()
    {
        _isDisposed = true;
        _renderer?.Dispose();
        _renderer = null;
    }

    private CadCanvasRenderer GetRenderer() => _renderer ??= new CadCanvasRenderer();

    private static void OnVisualStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SpearCanvasControl control)
        {
            if (e.Property == IsLightCanvasProperty)
            {
                control.Background = control.IsLightCanvas ? LightCanvasBgBrush : DarkCanvasBgBrush;
            }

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
        if (_isDisposed)
        {
            return;
        }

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
        _cursorScreen = screenPos;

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

        if (_isTypingDimension &&
            ActiveTool.GetDynamicInputInfo()?.Mode is
                DynamicInputMode.OffsetDistance or
                DynamicInputMode.HatchSpacing or
                DynamicInputMode.FilletRadius or
                DynamicInputMode.ChamferDistance)
        {
            TryCommitTypedDimension();
        }

        Point2D worldPoint = ResolveInputPoint(screenPos);
        ActiveTool.OnMouseDown(worldPoint, toolButton.Value, CreateToolContext());
        ClearDynamicInput();

        if (toolButton == ToolMouseButton.Left && ActiveTool.NeedsMouseCapture)
        {
            CaptureMouse();
        }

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

        _redrawRequestedInMove = false;
        if (Document is not null && ActiveTool is not null)
        {
            ActiveTool.OnMouseMove(worldPoint, CreateToolContext());
        }

        if (!_redrawRequestedInMove)
        {
            RequestRedraw();
        }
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

    public bool HandleViewportKeyDown(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (key == Key.Escape)
        {
            // Stage 1: clear typed dynamic input buffer only.
            if (_isTypingDimension)
            {
                ClearDynamicInput();
                RequestRedraw();
                return true;
            }

            // Stage 2: cancel in-progress tool operation while staying in the tool.
            if (Document is not null && ActiveTool is not null && ActiveTool.HasActiveOperation)
            {
                ActiveTool.Cancel(CreateToolContext());
                _activeSnap = null;
                RequestRedraw();
                return true;
            }

            // Stage 3/4: hand off to MainViewModel (exit tool to Select, or clear selection).
            _activeSnap = null;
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

        bool hasCtrlOrAlt = (modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) != 0;
        bool hasShift = (modifiers & ModifierKeys.Shift) != 0;

        if (hasCtrlOrAlt)
        {
            return false;
        }

        if (key == Key.Space && !hasShift)
        {
            _isSpaceHeld = true;
            Cursor = Cursors.Hand;
            return true;
        }

        if (key == Key.Z && !hasShift)
        {
            ZoomExtents();
            return true;
        }

        if (key is Key.Add or Key.OemPlus)
        {
            ZoomIn();
            return true;
        }

        if (key is Key.Subtract or Key.OemMinus && !hasShift)
        {
            ZoomOut();
            return true;
        }

        if (key == Key.Delete && !hasShift && SelectedEntities.Count > 0)
        {
            DeleteSelectedRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (!hasShift && Document is not null && ActiveTool is not null && ActiveTool.OnKeyDown(key, CreateToolContext()))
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

    public void ReleaseHeldSpace()
    {
        if (_isSpaceHeld || _isPanning)
        {
            _isSpaceHeld = false;
            StopPanning();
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
            if (DynamicInputParser.IsCharacterAllowed(ch, info.Mode, _dimensionBuffer))
            {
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
            ActiveTool.SnapExcludedEntity,
            ActiveTool.DraftSnapPoints);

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

        if (DynamicInputParser.TryParse(_dimensionBuffer, info.Mode, out double primary, out double? secondary))
        {
            ActiveTool.TryCommitNumericInput(primary, secondary, CreateToolContext());
        }

        ClearDynamicInput();
        RequestRedraw();
    }

    private void UpdateDynamicInputOverlay()
    {
        DynamicInputInfo? info = ActiveTool?.GetDynamicInputInfo();
        if (info is null || _cursorScreen is not Point2D cursor)
        {
            DynamicInputOverlay.Visibility = Visibility.Collapsed;
            return;
        }

        DynamicInputOverlay.Background = IsLightCanvas ? LightOverlayBgBrush : DarkOverlayBgBrush;
        DynamicInputText.Foreground = IsLightCanvas ? LightOverlayFgBrush : DarkOverlayFgBrush;

        if (_isTypingDimension)
        {
            DynamicInputOverlay.BorderBrush = IsLightCanvas ? LightActiveTypingBorderBrush : ActiveTypingBorderBrush;
            DynamicInputText.Text = info.Mode switch
            {
                DynamicInputMode.WidthAndHeight => $"W×H: {_dimensionBuffer}_ m",
                DynamicInputMode.Angle => $"∠: {_dimensionBuffer}_°",
                DynamicInputMode.OffsetDistance => $"d: {_dimensionBuffer}_ m",
                DynamicInputMode.HatchSpacing => $"s: {_dimensionBuffer}_ m",
                DynamicInputMode.FilletRadius => $"R: {_dimensionBuffer}_ m",
                DynamicInputMode.ChamferDistance => $"D: {_dimensionBuffer}_ m",
                DynamicInputMode.ScaleFactor => $"×: {_dimensionBuffer}_",
                DynamicInputMode.CircleRadius => $"R: {_dimensionBuffer}_ m",
                DynamicInputMode.CircleDiameter => $"Ø: {_dimensionBuffer}_ m",
                _ => $"L: {_dimensionBuffer}_ m"
            };
        }
        else
        {
            DynamicInputOverlay.BorderBrush = IsLightCanvas ? LightPassiveBorderBrush : PassiveBorderBrush;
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
                DynamicInputMode.FilletRadius => string.Format(
                    CultureInfo.InvariantCulture, "R = {0:F2} m", info.PrimaryValue),
                DynamicInputMode.ChamferDistance => string.Format(
                    CultureInfo.InvariantCulture, "D = {0:F2} × {1:F2} m", info.PrimaryValue, info.SecondaryValue ?? info.PrimaryValue),
                DynamicInputMode.ScaleFactor => string.Format(
                    CultureInfo.InvariantCulture, "× {0:F2}", info.PrimaryValue),
                DynamicInputMode.CircleRadius => string.Format(
                    CultureInfo.InvariantCulture, "R = {0:F2} m", info.PrimaryValue),
                DynamicInputMode.CircleDiameter => string.Format(
                    CultureInfo.InvariantCulture, "Ø = {0:F2} m", info.PrimaryValue),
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
        ConfirmMirrorEraseSource = () =>
        {
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }

            return ConfirmMirrorEraseSource?.Invoke();
        },
        PromptTextInput = initial =>
        {
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }

            return PromptTextInput?.Invoke(initial);
        },
        MeasureTextWorldWidth = MeasureWorldWidth
    };

    private static Point2D ToPoint2D(Point wpfPoint) => new(wpfPoint.X, wpfPoint.Y);
}
