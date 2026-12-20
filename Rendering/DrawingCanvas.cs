using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using CadApp.Model;

namespace CadApp.Rendering;

/// <summary>
/// Vùng vẽ chính: nền đen, lưới, trục, đối tượng, hình xem trước, con trỏ chữ thập, pan và zoom.
/// </summary>
public class DrawingCanvas : FrameworkElement
{
    private const double MinGridPixels = 12;
    private const double PickBoxSize = 10;
    private const double ZoomStep = 1.2;
    private const double DragThreshold = 4;     // pixel: vượt ngưỡng này thì coi là kéo chọn

    private static readonly Brush BackgroundBrush = Frozen(Color.FromRgb(0, 0, 0));
    private static readonly Pen MinorGridPen = MakePen(Color.FromRgb(32, 32, 32), 1);
    private static readonly Pen MajorGridPen = MakePen(Color.FromRgb(64, 64, 64), 1);
    private static readonly Pen AxisXPen = MakePen(Color.FromRgb(160, 40, 40), 1);
    private static readonly Pen AxisYPen = MakePen(Color.FromRgb(40, 140, 40), 1);
    private static readonly Pen CrosshairPen = MakePen(Colors.White, 1);
    private static readonly Pen UcsPen = MakePen(Colors.White, 1);

    // Khung chọn: Window (xanh dương, nét liền) và Crossing (xanh lá, nét đứt).
    private static readonly Brush WindowFill = Frozen(Color.FromArgb(46, 30, 110, 220));
    private static readonly Pen WindowPen = MakePen(Color.FromRgb(74, 155, 255), 1);
    private static readonly Brush CrossingFill = Frozen(Color.FromArgb(46, 40, 180, 80));
    private static readonly Pen CrossingPen = MakeDashedPen(Color.FromRgb(92, 211, 122), 1);

    private bool _initialized;
    private bool _showGrid;
    private bool _mouseInside;
    private bool _panning;
    private bool _leftDown;
    private bool _dragging;
    private Point _dragStart;
    private Point _mouseScreen;
    private Point _lastPanPoint;

    public Viewport Viewport { get; } = new();

    /// <summary>Bản vẽ cần hiển thị.</summary>
    public CadDocument? Document { get; set; }

    /// <summary>Vẽ hình xem trước của lệnh đang chạy (do CommandManager cung cấp).</summary>
    public Action<DrawingContext, Viewport>? PreviewRenderer { get; set; }

    /// <summary>Tọa độ thế giới của con trỏ chuột.</summary>
    public Point MouseWorld { get; private set; }

    public event Action<Point>? MouseWorldChanged;
    public event Action<Point, bool>? WorldClicked;            // chuột trái (điểm, có giữ Shift không)
    public event Action<Point, Point, bool>? WorldDragged;     // kéo chuột trái: điểm đầu, điểm cuối, Shift
    public event Action? RightClicked;             // chuột phải

    public bool ShowGrid
    {
        get => _showGrid;
        set { _showGrid = value; InvalidateVisual(); }
    }

    public DrawingCanvas()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = Cursors.None;   // ẩn con trỏ hệ thống, dùng chữ thập tự vẽ
    }

    // ---------- Vẽ ----------

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));

        if (_showGrid) DrawGrid(dc, w, h);
        DrawAxes(dc, w, h);
        DrawEntities(dc);
        PreviewRenderer?.Invoke(dc, Viewport);
        if (_dragging) DrawSelectionBox(dc);

        DrawUcsIcon(dc, h);
        if (_mouseInside) DrawCrosshair(dc, w, h);
    }

    private void DrawEntities(DrawingContext dc)
    {
        if (Document == null) return;
        foreach (Entity e in Document.Entities)
        {
            if (!e.Layer.Visible) continue;
            e.Draw(dc, Viewport, e.GetPen(Document.Selection.Contains(e)));   // nét đứt khi được chọn
        }
    }

    private void DrawSelectionBox(DrawingContext dc)
    {
        bool crossing = _mouseScreen.X < _dragStart.X;
        dc.DrawRectangle(crossing ? CrossingFill : WindowFill,
                         crossing ? CrossingPen : WindowPen,
                         new Rect(_dragStart, _mouseScreen));
    }

    private void DrawGrid(DrawingContext dc, double w, double h)
    {
        double minor = Math.Pow(10, Math.Ceiling(Math.Log10(MinGridPixels / Viewport.Scale)));

        Point tl = Viewport.ScreenToWorld(new Point(0, 0));
        Point br = Viewport.ScreenToWorld(new Point(w, h));

        long ix0 = (long)Math.Floor(tl.X / minor), ix1 = (long)Math.Ceiling(br.X / minor);
        long iy0 = (long)Math.Floor(br.Y / minor), iy1 = (long)Math.Ceiling(tl.Y / minor);

        for (int pass = 0; pass < 2; pass++)   // lượt 0: lưới nhỏ, lượt 1: lưới lớn (đè lên)
        {
            bool major = pass == 1;
            Pen pen = major ? MajorGridPen : MinorGridPen;

            for (long i = ix0; i <= ix1; i++)
            {
                if ((i % 10 == 0) != major) continue;
                double sx = Viewport.WorldToScreen(new Point(i * minor, 0)).X;
                dc.DrawLine(pen, new Point(sx, 0), new Point(sx, h));
            }
            for (long j = iy0; j <= iy1; j++)
            {
                if ((j % 10 == 0) != major) continue;
                double sy = Viewport.WorldToScreen(new Point(0, j * minor)).Y;
                dc.DrawLine(pen, new Point(0, sy), new Point(w, sy));
            }
        }
    }

    private void DrawAxes(DrawingContext dc, double w, double h)
    {
        Point o = Viewport.WorldToScreen(new Point(0, 0));
        if (o.Y >= 0 && o.Y <= h) dc.DrawLine(AxisXPen, new Point(0, o.Y), new Point(w, o.Y));
        if (o.X >= 0 && o.X <= w) dc.DrawLine(AxisYPen, new Point(o.X, 0), new Point(o.X, h));
    }

    private void DrawUcsIcon(DrawingContext dc, double h)
    {
        // Biểu tượng UCS kiểu AutoCAD 2026: chữ L trắng, ô vuông nhỏ ở gốc.
        var o = new Point(50, h - 110);
        dc.DrawLine(UcsPen, o, new Point(o.X + 50, o.Y));
        dc.DrawLine(UcsPen, o, new Point(o.X, o.Y - 50));
        dc.DrawRectangle(null, UcsPen, new Rect(o.X - 4, o.Y - 4, 8, 8));
        DrawLabel(dc, "X", new Point(o.X + 56, o.Y - 9), Colors.White);
        DrawLabel(dc, "Y", new Point(o.X - 4, o.Y - 72), Colors.White);
    }

    private void DrawLabel(DrawingContext dc, string text, Point at, Color color)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 11, new SolidColorBrush(color),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, at);
    }

    private void DrawCrosshair(DrawingContext dc, double w, double h)
    {
        dc.DrawLine(CrosshairPen, new Point(0, _mouseScreen.Y), new Point(w, _mouseScreen.Y));
        dc.DrawLine(CrosshairPen, new Point(_mouseScreen.X, 0), new Point(_mouseScreen.X, h));
        double r = PickBoxSize / 2;
        dc.DrawRectangle(BackgroundBrush, CrosshairPen,
            new Rect(_mouseScreen.X - r, _mouseScreen.Y - r, PickBoxSize, PickBoxSize));
    }

    // ---------- Kích thước ----------

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (!_initialized && ActualWidth > 0 && ActualHeight > 0)
        {
            Viewport.Reset(ActualWidth, ActualHeight);
            _initialized = true;
        }
        InvalidateVisual();
    }

    // ---------- Chuột ----------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _mouseScreen = e.GetPosition(this);
        _mouseInside = true;

        if (_panning)
        {
            Viewport.Pan(_mouseScreen.X - _lastPanPoint.X, _mouseScreen.Y - _lastPanPoint.Y);
            _lastPanPoint = _mouseScreen;
        }

        if (_leftDown && !_dragging && (_mouseScreen - _dragStart).Length > DragThreshold)
            _dragging = true;

        MouseWorld = Viewport.ScreenToWorld(_mouseScreen);
        MouseWorldChanged?.Invoke(MouseWorld);
        InvalidateVisual();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _mouseInside = true;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _mouseInside = false;
        InvalidateVisual();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        Point screen = e.GetPosition(this);

        switch (e.ChangedButton)
        {
            case MouseButton.Middle:
                _panning = true;
                _lastPanPoint = screen;
                CaptureMouse();
                e.Handled = true;
                break;

            case MouseButton.Left:
                // Chưa gửi click ngay: đợi nhả chuột để phân biệt click và kéo chọn.
                _leftDown = true;
                _dragging = false;
                _dragStart = screen;
                CaptureMouse();
                e.Handled = true;
                break;

            case MouseButton.Right:
                RightClicked?.Invoke();
                e.Handled = true;
                break;
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton == MouseButton.Middle && _panning)
        {
            _panning = false;
            if (!_leftDown) ReleaseMouseCapture();
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Left && _leftDown)
        {
            bool wasDrag = _dragging;
            _leftDown = false;
            _dragging = false;
            if (!_panning) ReleaseMouseCapture();

            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            Point end = e.GetPosition(this);
            if (wasDrag)
                WorldDragged?.Invoke(Viewport.ScreenToWorld(_dragStart), Viewport.ScreenToWorld(end), shift);
            else
                WorldClicked?.Invoke(Viewport.ScreenToWorld(_dragStart), shift);

            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Point p = e.GetPosition(this);
        Viewport.ZoomAt(p, e.Delta > 0 ? ZoomStep : 1 / ZoomStep);

        _mouseScreen = p;
        MouseWorld = Viewport.ScreenToWorld(p);
        MouseWorldChanged?.Invoke(MouseWorld);
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>Đưa gốc tọa độ về giữa màn hình, zoom mặc định.</summary>
    public void ResetView()
    {
        Viewport.Reset(ActualWidth, ActualHeight);
        InvalidateVisual();
    }

    // ---------- Tiện ích ----------

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen MakeDashedPen(Color c, double thickness)
    {
        var pen = new Pen(Frozen(c), thickness) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) };
        pen.Freeze();
        return pen;
    }

    private static Pen MakePen(Color c, double thickness)
    {
        var pen = new Pen(Frozen(c), thickness);
        pen.Freeze();
        return pen;
    }
}
