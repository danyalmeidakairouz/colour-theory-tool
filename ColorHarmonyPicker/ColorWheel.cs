using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ColorHarmonyPicker;

/// <summary>
/// Hue ring with a saturation/brightness square in the middle (Photoshop-style, without the inner shade ring).
/// Red sits at 3 o'clock and hue increases counter-clockwise. The ring is laid out as a painter's red-yellow-blue
/// wheel; <see cref="Hue"/> and all colours are still RGB/HSB.
/// </summary>
public sealed class ColorWheel : FrameworkElement
{
    private const double WheelSize = 380;
    private const double Center = WheelSize / 2;
    private const double OuterRadius = 186;
    private const double InnerRadius = 152;
    private const double RingMid = (OuterRadius + InnerRadius) / 2;
    private const double SquareHalf = 100;
    private const double HitSlop = 8;

    private static readonly Rect SquareRect = new(Center - SquareHalf, Center - SquareHalf, SquareHalf * 2, SquareHalf * 2);
    private static readonly Pen DarkPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), 1));
    private static readonly Pen WhitePen = Freeze(new Pen(Brushes.White, 2));
    private static readonly Pen MarkerPen = Freeze(new Pen(Brushes.White, 1.5));
    private static readonly Pen PathPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), 1.5));
    private static readonly Pen PathShadowPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), 3.5));

    private enum DragMode { None, Hue, Square }

    private WriteableBitmap? _ring;
    private WriteableBitmap? _square;
    private double _squareHue = double.NaN;
    private double _dpiScale;
    private DragMode _drag;
    private IReadOnlyList<Hsv> _markers = Array.Empty<Hsv>();
    private IReadOnlyList<Hsv> _squarePath = Array.Empty<Hsv>();
    private Hsv? _lightMarker;

    public double Hue { get; private set; }
    public double Saturation { get; private set; }
    public double Brightness { get; private set; }

    /// <summary>Raised only for user interaction, never for <see cref="SetColor"/>.</summary>
    public event EventHandler? ColorChanged;

    public ColorWheel()
    {
        Cursor = Cursors.Cross;
        Focusable = false;
    }

    /// <summary>Extra harmony colors shown as dots on the ring.</summary>
    public IReadOnlyList<Hsv> Markers
    {
        get => _markers;
        set { _markers = value ?? Array.Empty<Hsv>(); InvalidateVisual(); }
    }

    /// <summary>Colors plotted (and joined by a line) inside the square at their own saturation/brightness.</summary>
    public IReadOnlyList<Hsv> SquarePath
    {
        get => _squarePath;
        set { _squarePath = value ?? Array.Empty<Hsv>(); InvalidateVisual(); }
    }

    /// <summary>Optional light colour, drawn as a diamond on the ring.</summary>
    public Hsv? LightMarker
    {
        get => _lightMarker;
        set { _lightMarker = value; InvalidateVisual(); }
    }

    private static Point SquarePoint(Hsv c) => new(
        SquareRect.Left + Math.Clamp(c.S, 0, 1) * SquareRect.Width,
        SquareRect.Top + (1 - Math.Clamp(c.V, 0, 1)) * SquareRect.Height);

    public void SetColor(Hsv color)
    {
        Hue = Hsv.WrapHue(color.H);
        Saturation = Math.Clamp(color.S, 0, 1);
        Brightness = Math.Clamp(color.V, 0, 1);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(WheelSize, WheelSize);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        _ring = null;
        _square = null;
        InvalidateVisual();
        base.OnDpiChanged(oldDpi, newDpi);
    }

    protected override void OnRender(DrawingContext dc)
    {
        EnsureBitmaps();

        dc.DrawImage(_ring, new Rect(0, 0, WheelSize, WheelSize));
        dc.DrawImage(_square, SquareRect);
        dc.DrawRectangle(null, DarkPen, SquareRect);

        // Harmony markers (skip ones sitting on the base hue, the handle shows that).
        foreach (var marker in _markers)
        {
            double diff = Math.Abs(Hsv.WrapHue(marker.H - Hue + 180) - 180);
            if (diff < 1) continue;
            var p = PointOnRing(marker.H, RingMid);
            var fill = new SolidColorBrush(marker.ToColor());
            dc.DrawEllipse(null, DarkPen, p, 8, 8);
            dc.DrawEllipse(fill, MarkerPen, p, 6.5, 6.5);
        }

        // Light colour marker (diamond on the ring).
        if (_lightMarker is { } light)
        {
            var p = PointOnRing(light.H, RingMid);
            var diamond = new StreamGeometry();
            using (var g = diamond.Open())
            {
                g.BeginFigure(new Point(p.X, p.Y - 10), true, true);
                g.LineTo(new Point(p.X + 10, p.Y), true, false);
                g.LineTo(new Point(p.X, p.Y + 10), true, false);
                g.LineTo(new Point(p.X - 10, p.Y), true, false);
            }
            diamond.Freeze();
            dc.DrawGeometry(new SolidColorBrush(light.ToColor()), WhitePen, diamond);
        }

        // Shading path through the S/B square (each step plotted at its own saturation/brightness).
        if (_squarePath.Count > 1)
        {
            var line = new StreamGeometry();
            using (var g = line.Open())
            {
                g.BeginFigure(SquarePoint(_squarePath[0]), false, false);
                for (int i = 1; i < _squarePath.Count; i++)
                    g.LineTo(SquarePoint(_squarePath[i]), true, true);
            }
            line.Freeze();
            dc.DrawGeometry(null, PathShadowPen, line);
            dc.DrawGeometry(null, PathPen, line);
            foreach (var step in _squarePath)
            {
                var p = SquarePoint(step);
                dc.DrawEllipse(null, DarkPen, p, 5.5, 5.5);
                dc.DrawEllipse(new SolidColorBrush(step.ToColor()), MarkerPen, p, 4.5, 4.5);
            }
        }

        // Hue handle.
        var hueHandle = PointOnRing(Hue, RingMid);
        double handleRadius = (OuterRadius - InnerRadius) / 2 - 1;
        dc.DrawEllipse(new SolidColorBrush(new Hsv(Hue, 1, 1).ToColor()), WhitePen, hueHandle, handleRadius, handleRadius);
        dc.DrawEllipse(null, DarkPen, hueHandle, handleRadius + 1.5, handleRadius + 1.5);

        // Saturation / brightness handle.
        var svHandle = new Point(SquareRect.Left + Saturation * SquareRect.Width,
                                 SquareRect.Top + (1 - Brightness) * SquareRect.Height);
        dc.DrawEllipse(null, DarkPen, svHandle, 7.5, 7.5);
        dc.DrawEllipse(null, WhitePen, svHandle, 6, 6);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        var squareHit = SquareRect;
        squareHit.Inflate(HitSlop / 2, HitSlop / 2);
        double distance = (p - new Point(Center, Center)).Length;

        if (squareHit.Contains(p)) _drag = DragMode.Square;
        else if (distance >= InnerRadius - HitSlop / 2 && distance <= OuterRadius + HitSlop) _drag = DragMode.Hue;
        else return;

        CaptureMouse();
        UpdateFromPoint(p);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag != DragMode.None && e.LeftButton == MouseButtonState.Pressed)
            UpdateFromPoint(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_drag == DragMode.None) return;
        _drag = DragMode.None;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        _drag = DragMode.None;
        base.OnLostMouseCapture(e);
    }

    private void UpdateFromPoint(Point p)
    {
        if (_drag == DragMode.Hue)
        {
            Hue = Ryb.ToRgbHue(Math.Atan2(Center - p.Y, p.X - Center) * 180 / Math.PI);
        }
        else if (_drag == DragMode.Square)
        {
            Saturation = Math.Clamp((p.X - SquareRect.Left) / SquareRect.Width, 0, 1);
            Brightness = Math.Clamp(1 - (p.Y - SquareRect.Top) / SquareRect.Height, 0, 1);
        }
        InvalidateVisual();
        ColorChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Where an RGB/HSB hue sits on the RYB ring.</summary>
    private Point PointOnRing(double hue, double radius)
    {
        double rad = Ryb.FromRgbHue(hue) * Math.PI / 180;
        return new Point(Center + radius * Math.Cos(rad), Center - radius * Math.Sin(rad));
    }

    private void EnsureBitmaps()
    {
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (dpi != _dpiScale)
        {
            _dpiScale = dpi;
            _ring = null;
            _square = null;
        }

        _ring ??= RenderRing(_dpiScale);
        if (_square == null || _squareHue != Hue)
        {
            _square = RenderSquare(Hue, _dpiScale, _square);
            _squareHue = Hue;
        }
    }

    private static WriteableBitmap RenderRing(double scale)
    {
        int n = (int)Math.Ceiling(WheelSize * scale);
        var pixels = new int[n * n];
        for (int y = 0; y < n; y++)
        {
            double dy = (y + 0.5) / scale - Center;
            for (int x = 0; x < n; x++)
            {
                double dx = (x + 0.5) / scale - Center;
                double d = Math.Sqrt(dx * dx + dy * dy);
                // Anti-aliased edges, measured in device pixels.
                double alpha = Math.Clamp(Math.Min(OuterRadius - d, d - InnerRadius) * scale + 0.5, 0, 1);
                if (alpha <= 0) continue;

                double hue = Ryb.ToRgbHue(Math.Atan2(-dy, dx) * 180 / Math.PI);
                var c = new Hsv(hue, 1, 1).ToColor();
                int a = (int)Math.Round(alpha * 255);
                // Pbgra32 expects premultiplied alpha.
                pixels[y * n + x] = (a << 24) | ((c.R * a / 255) << 16) | ((c.G * a / 255) << 8) | (c.B * a / 255);
            }
        }

        var bmp = new WriteableBitmap(n, n, 96 * scale, 96 * scale, PixelFormats.Pbgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, n, n), pixels, n * 4, 0);
        bmp.Freeze();
        return bmp;
    }

    private static WriteableBitmap RenderSquare(double hue, double scale, WriteableBitmap? reuse)
    {
        int n = (int)Math.Ceiling(SquareHalf * 2 * scale);
        var bmp = reuse is { IsFrozen: false } && reuse.PixelWidth == n
            ? reuse
            : new WriteableBitmap(n, n, 96 * scale, 96 * scale, PixelFormats.Bgr32, null);

        // Pure hue at full S/V; every pixel is a linear blend: V * (white→hue by S).
        var pure = new Hsv(hue, 1, 1).ToColor();
        var pixels = new int[n * n];
        double max = n - 1;
        for (int y = 0; y < n; y++)
        {
            double v = 1 - y / max;
            for (int x = 0; x < n; x++)
            {
                double s = x / max;
                int r = (int)Math.Round(v * (255 - s * (255 - pure.R)));
                int g = (int)Math.Round(v * (255 - s * (255 - pure.G)));
                int b = (int)Math.Round(v * (255 - s * (255 - pure.B)));
                pixels[y * n + x] = (r << 16) | (g << 8) | b;
            }
        }
        bmp.WritePixels(new Int32Rect(0, 0, n, n), pixels, n * 4, 0);
        return bmp;
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
