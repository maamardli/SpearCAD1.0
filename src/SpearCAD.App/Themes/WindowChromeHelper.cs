using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace SpearCAD.App.Themes;

/// <summary>
/// Applies SpearCAD's geometric vector window icon and Windows 10/11 immersive dark title bar
/// to <see cref="Window"/> instances safely without crashing on older OS builds.
/// </summary>
public static class WindowChromeHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    private static ImageSource? _cachedIcon;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyDarkChromeAndIcon(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        window.Icon = GetOrCreateAppIcon();
        window.SourceInitialized += (_, _) => TryEnableDarkTitleBar(window);

        if (window.IsLoaded)
        {
            TryEnableDarkTitleBar(window);
        }
    }

    private static void TryEnableDarkTitleBar(Window window)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            int useDark = 1;
            int hr = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
            if (hr != 0)
            {
                _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref useDark, sizeof(int));
            }
        }
        catch
        {
            // Ignore on unsupported Windows versions or headless test hosts.
        }
    }

    private static ImageSource GetOrCreateAppIcon()
    {
        if (_cachedIcon is not null)
        {
            return _cachedIcon;
        }

        var group = new DrawingGroup();

        var bgBrush = new SolidColorBrush(Color.FromRgb(0x11, 0x13, 0x18));
        bgBrush.Freeze();
        var borderBrush = new SolidColorBrush(Color.FromRgb(0x2C, 0x33, 0x40));
        borderBrush.Freeze();
        var accentBrush = new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8));
        accentBrush.Freeze();
        var accentFillBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x38, 0xBD, 0xF8));
        accentFillBrush.Freeze();

        var borderPen = new Pen(borderBrush, 1.5);
        borderPen.Freeze();
        var logoPen = new Pen(accentBrush, 2.2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        logoPen.Freeze();

        group.Children.Add(new GeometryDrawing(
            bgBrush,
            borderPen,
            new RectangleGeometry(new Rect(1, 1, 30, 30), 6, 6)));

        Geometry nib = Geometry.Parse("M 16,4 L 25.5,20.5 L 16,28 L 6.5,20.5 Z M 16,4 L 16,28 M 10.5,18.5 L 21.5,18.5");
        nib.Freeze();
        group.Children.Add(new GeometryDrawing(accentFillBrush, logoPen, nib));

        var image = new DrawingImage(group);
        image.Freeze();
        _cachedIcon = image;
        return image;
    }
}
