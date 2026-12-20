using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CadApp.Rendering;

namespace CadApp.Model;

public enum SnapKind { Endpoint, Midpoint, Center, Quadrant, Intersection }

public readonly record struct SnapPoint(Point Location, SnapKind Kind);

public abstract class Entity
{
    public Layer Layer { get; set; } = null!;

    // null / ByLayer = lấy theo layer
    public Color? ColorOverride { get; set; }
    public LineType LineType { get; set; } = LineType.ByLayer;
    public double? LineWeight { get; set; }

    public Color EffectiveColor => ColorOverride ?? Layer.Color;
    public LineType EffectiveLineType => LineType == LineType.ByLayer ? Layer.LineType : LineType;
    public double EffectiveLineWeight => LineWeight ?? Layer.LineWeight;

    public abstract void Draw(DrawingContext dc, Viewport vp, Pen pen);
    public abstract bool HitTest(Point p, double tol);
    public abstract Rect Bounds();
    public abstract bool IntersectsRect(Rect r);

    /// <summary>Biến đổi đồng dạng (tịnh tiến, xoay, tỉ lệ, đối xứng) bằng ma trận.</summary>
    public abstract void Transform(Matrix m);

    /// <summary>Stretch: chỉ dịch các điểm nằm trong khung.</summary>
    public abstract void Stretch(Rect box, Vector d);

    public abstract IEnumerable<Point> GripPoints();
    public abstract IEnumerable<Prim> Prims();
    public abstract IEnumerable<SnapPoint> SnapPoints();
    protected abstract Entity CloneCore();

    public void Move(Vector d) => Transform(Geo.Translation(d));

    public Entity Clone()
    {
        Entity c = CloneCore();
        c.Layer = Layer;
        c.ColorOverride = ColorOverride;
        c.LineType = LineType;
        c.LineWeight = LineWeight;
        return c;
    }

    // ----- Bút vẽ có cache -----
    private static readonly Dictionary<(Color, double, LineType, bool), Pen> PenCache = new();

    /// <summary>Bút 1 pixel nét liền theo màu (dùng cho hình xem trước).</summary>
    public static Pen PenFor(Color color) => MakePen(color, 1, LineType.Continuous, false);

    /// <summary>Bút theo màu, độ dày, kiểu đường của đối tượng. Nét đứt ngắn khi đang được chọn.</summary>
    public Pen GetPen(bool selected) =>
        MakePen(EffectiveColor, EffectiveLineWeight, EffectiveLineType, selected);

    private static Pen MakePen(Color color, double weightMm, LineType lt, bool selected)
    {
        var key = (color, weightMm, lt, selected);
        if (PenCache.TryGetValue(key, out Pen? pen)) return pen;

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        pen = new Pen(brush, Math.Max(1, weightMm * 4));

        double[]? dashes = selected ? new[] { 4.0, 3.0 }
            : lt switch
            {
                LineType.Dashed => new[] { 6.0, 4.0 },
                LineType.Center => new[] { 12.0, 3.0, 3.0, 3.0 },
                LineType.Hidden => new[] { 3.0, 3.0 },
                _ => null
            };
        if (dashes != null) pen.DashStyle = new DashStyle(dashes, 0);

        pen.Freeze();
        PenCache[key] = pen;
        return pen;
    }
}

// ============================ LINE ============================
public class LineEntity : Entity
{
    public Point A { get; set; }
    public Point B { get; set; }

    public LineEntity(Point a, Point b) { A = a; B = b; }

    public override void Draw(DrawingContext dc, Viewport vp, Pen pen) =>
        dc.DrawLine(pen, vp.WorldToScreen(A), vp.WorldToScreen(B));

    public override bool HitTest(Point p, double tol) => Geo.DistToSegment(p, A, B) <= tol;
    public override Rect Bounds() => new(A, B);
    public override bool IntersectsRect(Rect r) => Geo.SegmentIntersectsRect(A, B, r);

    public override void Transform(Matrix m)
    {
        A = m.Transform(A);
        B = m.Transform(B);
    }

    public override void Stretch(Rect box, Vector d)
    {
        if (box.Contains(A)) A += d;
        if (box.Contains(B)) B += d;
    }

    public override IEnumerable<Point> GripPoints()
    {
        yield return A;
        yield return Geo.Mid(A, B);
        yield return B;
    }

    public override IEnumerable<Prim> Prims() { yield return new SegPrim(A, B); }

    public override IEnumerable<SnapPoint> SnapPoints()
    {
        yield return new SnapPoint(A, SnapKind.Endpoint);
        yield return new SnapPoint(Geo.Mid(A, B), SnapKind.Midpoint);
        yield return new SnapPoint(B, SnapKind.Endpoint);
    }

    protected override Entity CloneCore() => new LineEntity(A, B);
}

// ============================ POLYLINE ============================
/// <summary>Polyline; Rectangle cũng là Polyline đóng 4 đỉnh.</summary>
public class PolylineEntity : Entity
{
    public List<Point> Points { get; }
    public bool Closed { get; set; }

    public PolylineEntity(List<Point> points, bool closed = false)
    {
        Points = points;
        Closed = closed;
    }

    private IEnumerable<(Point a, Point b)> Segments()
    {
        for (int i = 0; i < Points.Count - 1; i++)
            yield return (Points[i], Points[i + 1]);
        if (Closed && Points.Count > 2)
            yield return (Points[^1], Points[0]);
    }

    public override void Draw(DrawingContext dc, Viewport vp, Pen pen)
    {
        if (Points.Count < 2) return;

        var sg = new StreamGeometry();
        using (StreamGeometryContext c = sg.Open())
        {
            c.BeginFigure(vp.WorldToScreen(Points[0]), false, Closed);
            c.PolyLineTo(Points.Skip(1).Select(p => vp.WorldToScreen(p)).ToList(), true, false);
        }
        sg.Freeze();
        dc.DrawGeometry(null, pen, sg);
    }

    public override bool HitTest(Point p, double tol) =>
        Segments().Any(s => Geo.DistToSegment(p, s.a, s.b) <= tol);

    public override Rect Bounds()
    {
        double minX = Points.Min(p => p.X), maxX = Points.Max(p => p.X);
        double minY = Points.Min(p => p.Y), maxY = Points.Max(p => p.Y);
        return new Rect(new Point(minX, minY), new Point(maxX, maxY));
    }

    public override bool IntersectsRect(Rect r) =>
        Segments().Any(s => Geo.SegmentIntersectsRect(s.a, s.b, r));

    public override void Transform(Matrix m)
    {
        for (int i = 0; i < Points.Count; i++) Points[i] = m.Transform(Points[i]);
    }

    public override void Stretch(Rect box, Vector d)
    {
        for (int i = 0; i < Points.Count; i++)
            if (box.Contains(Points[i])) Points[i] += d;
    }

    public override IEnumerable<Point> GripPoints() => Points;

    public override IEnumerable<Prim> Prims() => Segments().Select(s => (Prim)new SegPrim(s.a, s.b));

    public override IEnumerable<SnapPoint> SnapPoints()
    {
        foreach (Point p in Points) yield return new SnapPoint(p, SnapKind.Endpoint);
        foreach (var s in Segments()) yield return new SnapPoint(Geo.Mid(s.a, s.b), SnapKind.Midpoint);
    }

    protected override Entity CloneCore() => new PolylineEntity(Points.ToList(), Closed);
}

// ============================ CIRCLE ============================
public class CircleEntity : Entity
{
    public Point Center { get; set; }
    public double Radius { get; set; }

    public CircleEntity(Point center, double radius) { Center = center; Radius = radius; }

    public override void Draw(DrawingContext dc, Viewport vp, Pen pen)
    {
        double rs = Radius * vp.Scale;
        if (rs > 1e6) return;
        dc.DrawEllipse(null, pen, vp.WorldToScreen(Center), rs, rs);
    }

    public override bool HitTest(Point p, double tol) =>
        Math.Abs(Geo.Dist(Center, p) - Radius) <= tol;

    public override Rect Bounds() =>
        new(Center.X - Radius, Center.Y - Radius, 2 * Radius, 2 * Radius);

    public override bool IntersectsRect(Rect r)
    {
        // Đường tròn cắt hình chữ nhật khi bán kính nằm giữa khoảng cách gần nhất và xa nhất từ tâm tới hình chữ nhật.
        var nearest = new Point(Math.Clamp(Center.X, r.Left, r.Right), Math.Clamp(Center.Y, r.Top, r.Bottom));
        double min = Geo.Dist(Center, nearest);
        double max = new[]
        {
            Geo.Dist(Center, new Point(r.Left, r.Top)), Geo.Dist(Center, new Point(r.Right, r.Top)),
            Geo.Dist(Center, new Point(r.Right, r.Bottom)), Geo.Dist(Center, new Point(r.Left, r.Bottom))
        }.Max();
        return min <= Radius && Radius <= max;
    }

    public override void Transform(Matrix m)
    {
        Center = m.Transform(Center);
        Radius *= Geo.ScaleOf(m);
    }

    public override void Stretch(Rect box, Vector d)
    {
        if (box.Contains(Center)) Center += d;
    }

    public override IEnumerable<Point> GripPoints()
    {
        yield return Center;
        yield return new Point(Center.X + Radius, Center.Y);
        yield return new Point(Center.X, Center.Y + Radius);
        yield return new Point(Center.X - Radius, Center.Y);
        yield return new Point(Center.X, Center.Y - Radius);
    }

    public override IEnumerable<Prim> Prims() { yield return new ArcPrim(Center, Radius, 0, 2 * Math.PI); }

    public override IEnumerable<SnapPoint> SnapPoints()
    {
        yield return new SnapPoint(Center, SnapKind.Center);
        yield return new SnapPoint(new Point(Center.X + Radius, Center.Y), SnapKind.Quadrant);
        yield return new SnapPoint(new Point(Center.X, Center.Y + Radius), SnapKind.Quadrant);
        yield return new SnapPoint(new Point(Center.X - Radius, Center.Y), SnapKind.Quadrant);
        yield return new SnapPoint(new Point(Center.X, Center.Y - Radius), SnapKind.Quadrant);
    }

    protected override Entity CloneCore() => new CircleEntity(Center, Radius);
}

// ============================ ARC ============================
/// <summary>Cung tròn: đi NGƯỢC chiều kim đồng hồ từ StartAngle đến EndAngle (radian).</summary>
public class ArcEntity : Entity
{
    public Point Center { get; set; }
    public double Radius { get; set; }
    public double StartAngle { get; set; }
    public double EndAngle { get; set; }

    public ArcEntity(Point center, double radius, double startAngle, double endAngle)
    {
        Center = center;
        Radius = radius;
        StartAngle = startAngle;
        EndAngle = endAngle;
    }

    public double Sweep => EndAngle - StartAngle;

    public Point PointAt(double angle) =>
        new(Center.X + Radius * Math.Cos(angle), Center.Y + Radius * Math.Sin(angle));

    private bool AngleInSweep(double angle) =>
        Geo.Norm(angle - StartAngle) <= Sweep + 1e-9;

    /// <summary>Cung đi qua 3 điểm theo thứ tự start - điểm giữa - end.</summary>
    public static ArcEntity? FromThreePoints(Point p1, Point p2, Point p3)
    {
        if (!Geo.Circumcircle(p1, p2, p3, out Point c, out double r)) return null;

        double cross = (p2.X - p1.X) * (p3.Y - p1.Y) - (p2.Y - p1.Y) * (p3.X - p1.X);
        double a1 = Geo.Angle(c, p1), a3 = Geo.Angle(c, p3);

        // Nếu đi p1 -> p2 -> p3 theo chiều kim đồng hồ thì cung (ngược chiều) chạy từ p3 tới p1.
        double s = cross > 0 ? a1 : a3;
        double e = cross > 0 ? a3 : a1;

        s = Geo.Norm(s);
        e = Geo.Norm(e);
        if (e <= s) e += 2 * Math.PI;
        return new ArcEntity(c, r, s, e);
    }

    /// <summary>Cung theo tâm - điểm đầu - điểm cuối (ngược chiều kim đồng hồ, như AutoCAD).</summary>
    public static ArcEntity? FromCenterStartEnd(Point center, Point start, Point end)
    {
        double r = Geo.Dist(center, start);
        if (r < Geo.Eps) return null;

        double s = Geo.Norm(Geo.Angle(center, start));
        double e = Geo.Norm(Geo.Angle(center, end));
        if (e <= s) e += 2 * Math.PI;
        return new ArcEntity(center, r, s, e);
    }

    public override void Draw(DrawingContext dc, Viewport vp, Pen pen)
    {
        double rs = Radius * vp.Scale;
        if (rs < 0.5 || rs > 1e6) return;

        if (Sweep >= 2 * Math.PI - 1e-6)
        {
            dc.DrawEllipse(null, pen, vp.WorldToScreen(Center), rs, rs);
            return;
        }

        var sg = new StreamGeometry();
        using (StreamGeometryContext c = sg.Open())
        {
            c.BeginFigure(vp.WorldToScreen(PointAt(StartAngle)), false, false);
            c.ArcTo(vp.WorldToScreen(PointAt(EndAngle)), new Size(rs, rs), 0,
                    Sweep > Math.PI, SweepDirection.Counterclockwise, true, false);
        }
        sg.Freeze();
        dc.DrawGeometry(null, pen, sg);
    }

    public override bool HitTest(Point p, double tol)
    {
        if (Geo.Dist(p, PointAt(StartAngle)) <= tol || Geo.Dist(p, PointAt(EndAngle)) <= tol)
            return true;
        if (Math.Abs(Geo.Dist(Center, p) - Radius) > tol) return false;
        return AngleInSweep(Geo.Angle(Center, p));
    }

    public override Rect Bounds()
    {
        var pts = new List<Point> { PointAt(StartAngle), PointAt(EndAngle) };
        for (int k = 0; k < 4; k++)
        {
            double a = k * Math.PI / 2;
            if (AngleInSweep(a)) pts.Add(PointAt(a));
        }
        return new Rect(new Point(pts.Min(p => p.X), pts.Min(p => p.Y)),
                        new Point(pts.Max(p => p.X), pts.Max(p => p.Y)));
    }

    public override bool IntersectsRect(Rect r)
    {
        int n = Math.Max(8, (int)(Sweep / (Math.PI / 90)));
        Point prev = PointAt(StartAngle);
        for (int i = 1; i <= n; i++)
        {
            Point next = PointAt(StartAngle + Sweep * i / n);
            if (Geo.SegmentIntersectsRect(prev, next, r)) return true;
            prev = next;
        }
        return false;
    }

    public override void Transform(Matrix m)
    {
        Point c = m.Transform(Center);
        Point ps = m.Transform(PointAt(StartAngle));
        Point pe = m.Transform(PointAt(EndAngle));
        double r = Radius * Geo.ScaleOf(m);

        if (m.Determinant < 0) (ps, pe) = (pe, ps);   // đối xứng đảo chiều cung

        double s = Geo.Norm(Geo.Angle(c, ps));
        double e = Geo.Norm(Geo.Angle(c, pe));
        if (e <= s) e += 2 * Math.PI;

        Center = c;
        Radius = r;
        StartAngle = s;
        EndAngle = e;
    }

    public override void Stretch(Rect box, Vector d)
    {
        if (box.Contains(Center)) Center += d;
    }

    public override IEnumerable<Point> GripPoints()
    {
        yield return PointAt(StartAngle);
        yield return PointAt(StartAngle + Sweep / 2);
        yield return PointAt(EndAngle);
    }

    public override IEnumerable<Prim> Prims() { yield return new ArcPrim(Center, Radius, StartAngle, Sweep); }

    public override IEnumerable<SnapPoint> SnapPoints()
    {
        yield return new SnapPoint(PointAt(StartAngle), SnapKind.Endpoint);
        yield return new SnapPoint(PointAt(StartAngle + Sweep / 2), SnapKind.Midpoint);
        yield return new SnapPoint(PointAt(EndAngle), SnapKind.Endpoint);
        yield return new SnapPoint(Center, SnapKind.Center);
    }

    protected override Entity CloneCore() => new ArcEntity(Center, Radius, StartAngle, EndAngle);
}

// ============================ TEXT ============================
public class TextEntity : Entity
{
    private static readonly Typeface Face = new("Segoe UI");

    public Point Insert { get; set; }
    public string Text { get; set; }
    public double Height { get; set; }
    public double Rotation { get; set; }    // radian

    public TextEntity(Point insert, string text, double height, double rotation)
    {
        Insert = insert;
        Text = text;
        Height = height;
        Rotation = rotation;
    }

    private static double EmSize(double height) => height / 0.7;    // chiều cao chữ hoa ≈ 0.7 em

    public static double MeasureWidth(string text, double height)
    {
        if (text.Length == 0 || height <= 0) return 0;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                   Face, EmSize(height), Brushes.Black, 1.0);
        return ft.WidthIncludingTrailingWhitespace;
    }

    /// <summary>Vẽ chữ với điểm chèn (góc dưới trái, trên đường cơ sở) theo tọa độ thế giới.</summary>
    public static void DrawTextAt(DrawingContext dc, Viewport vp, Brush brush, string text,
                                  Point insert, double height, double rotation)
    {
        if (text.Length == 0 || height <= 0) return;

        double em = EmSize(height) * vp.Scale;
        Point p = vp.WorldToScreen(insert);

        if (em < 3)                       // quá nhỏ: vẽ một gạch thay cho chữ
        {
            double w = MeasureWidth(text, height) * vp.Scale;
            dc.DrawLine(new Pen(brush, 1), p, new Point(p.X + w * Math.Cos(rotation), p.Y - w * Math.Sin(rotation)));
            return;
        }
        if (em > 2000) return;

        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                   Face, em, brush, 1.0);
        dc.PushTransform(new RotateTransform(-rotation * 180 / Math.PI, p.X, p.Y));
        dc.DrawText(ft, new Point(p.X, p.Y - ft.Baseline));
        dc.Pop();
    }

    /// <summary>Hình chữ nhật bao (trục song song) của khung chữ đã xoay.</summary>
    public static Rect FrameBounds(Point insert, double rot, double w, double h)
    {
        double c = Math.Cos(rot), s = Math.Sin(rot);
        var local = new[] { (0.0, -0.3 * h), (w, -0.3 * h), (w, h), (0.0, h) };
        var pts = local.Select(q => new Point(insert.X + q.Item1 * c - q.Item2 * s,
                                              insert.Y + q.Item1 * s + q.Item2 * c)).ToList();
        return new Rect(new Point(pts.Min(p => p.X), pts.Min(p => p.Y)),
                        new Point(pts.Max(p => p.X), pts.Max(p => p.Y)));
    }

    public static bool FrameHit(Point p, Point insert, double rot, double w, double h, double tol)
    {
        double dx = p.X - insert.X, dy = p.Y - insert.Y;
        double c = Math.Cos(rot), s = Math.Sin(rot);
        double lx = dx * c + dy * s, ly = -dx * s + dy * c;
        return lx >= -tol && lx <= w + tol && ly >= -0.3 * h - tol && ly <= h + tol;
    }

    public override void Draw(DrawingContext dc, Viewport vp, Pen pen) =>
        DrawTextAt(dc, vp, pen.Brush, Text, Insert, Height, Rotation);

    public override bool HitTest(Point p, double tol) =>
        FrameHit(p, Insert, Rotation, MeasureWidth(Text, Height), Height, tol);

    public override Rect Bounds() =>
        FrameBounds(Insert, Rotation, MeasureWidth(Text, Height), Height);

    public override bool IntersectsRect(Rect r) => Bounds().IntersectsWith(r);

    public override void Transform(Matrix m)
    {
        Insert = m.Transform(Insert);
        Height *= Geo.ScaleOf(m);
        if (m.Determinant > 0) Rotation += Math.Atan2(m.M12, m.M11);   // đối xứng giữ chữ không bị lật
    }

    public override void Stretch(Rect box, Vector d)
    {
        if (box.Contains(Insert)) Insert += d;
    }

    public override IEnumerable<Point> GripPoints() { yield return Insert; }
    public override IEnumerable<Prim> Prims() => Enumerable.Empty<Prim>();
    public override IEnumerable<SnapPoint> SnapPoints() { yield return new SnapPoint(Insert, SnapKind.Endpoint); }
    protected override Entity CloneCore() => new TextEntity(Insert, Text, Height, Rotation);
}

// ============================ DIMENSION ============================
/// <summary>
/// Kích thước thẳng. Lưu 4 điểm: P1, P2 (gốc đường gióng) và A, B (hai đầu đường kích thước);
/// giá trị đo = khoảng cách A-B nên mọi phép biến đổi đều cập nhật đúng.
/// </summary>
public class DimensionEntity : Entity
{
    public Point P1 { get; set; }
    public Point P2 { get; set; }
    public Point A { get; set; }
    public Point B { get; set; }
    public double TextHeight { get; set; } = 2.5;
    public double ArrowSize { get; set; } = 2.5;

    public DimensionEntity(Point p1, Point p2, Point a, Point b)
    {
        P1 = p1;
        P2 = p2;
        A = a;
        B = b;
    }

    /// <summary>Tạo kích thước từ 2 điểm đo và vị trí đường kích thước. aligned = song song với P1P2.</summary>
    public static DimensionEntity Create(Point p1, Point p2, Point loc, bool aligned)
    {
        Point a, b;
        if (aligned)
        {
            Vector v = p2 - p1;
            if (v.Length < Geo.Eps) { a = p1; b = p2; }
            else
            {
                v.Normalize();
                var n = new Vector(-v.Y, v.X);
                double off = (loc.X - p1.X) * n.X + (loc.Y - p1.Y) * n.Y;
                a = p1 + n * off;
                b = p2 + n * off;
            }
        }
        else
        {
            double minX = Math.Min(p1.X, p2.X), maxX = Math.Max(p1.X, p2.X);
            double minY = Math.Min(p1.Y, p2.Y), maxY = Math.Max(p1.Y, p2.Y);
            double offX = loc.X < minX ? minX - loc.X : loc.X > maxX ? loc.X - maxX : 0;
            double offY = loc.Y < minY ? minY - loc.Y : loc.Y > maxY ? loc.Y - maxY : 0;

            if (offY >= offX) { a = new Point(p1.X, loc.Y); b = new Point(p2.X, loc.Y); }   // kích thước nằm ngang
            else { a = new Point(loc.X, p1.Y); b = new Point(loc.X, p2.Y); }                // kích thước thẳng đứng
        }
        return new DimensionEntity(p1, p2, a, b);
    }

    private (string text, Point insert, double rot, double w) TextInfo()
    {
        string t = Geo.Dist(A, B).ToString("0.####", CultureInfo.InvariantCulture);
        Vector u = B - A;
        if (u.Length < Geo.Eps) u = new Vector(1, 0); else u.Normalize();
        if (u.X < -1e-9 || (Math.Abs(u.X) <= 1e-9 && u.Y < 0)) u = -u;     // chữ luôn đọc được

        double w = TextEntity.MeasureWidth(t, TextHeight);
        var n = new Vector(-u.Y, u.X);
        Point insert = Geo.Mid(A, B) - u * (w / 2) + n * (TextHeight * 0.5);
        return (t, insert, Math.Atan2(u.Y, u.X), w);
    }

    private void ExtensionLine(DrawingContext dc, Viewport vp, Pen pen, Point origin, Point onDim)
    {
        Vector v = onDim - origin;
        double len = v.Length;
        double gap = ArrowSize * 0.25;
        if (len <= gap) return;
        v /= len;
        dc.DrawLine(pen, vp.WorldToScreen(origin + v * gap),
                         vp.WorldToScreen(onDim + v * (ArrowSize * 0.5)));
    }

    private static void Arrow(DrawingContext dc, Viewport vp, Brush brush, Point tip, Vector dir, double size)
    {
        var n = new Vector(-dir.Y, dir.X);
        Point b1 = tip + dir * size + n * (size / 6);
        Point b2 = tip + dir * size - n * (size / 6);

        var sg = new StreamGeometry();
        using (StreamGeometryContext c = sg.Open())
        {
            c.BeginFigure(vp.WorldToScreen(tip), true, true);
            c.PolyLineTo(new[] { vp.WorldToScreen(b1), vp.WorldToScreen(b2) }, true, false);
        }
        sg.Freeze();
        dc.DrawGeometry(brush, null, sg);
    }

    public override void Draw(DrawingContext dc, Viewport vp, Pen pen)
    {
        if (Geo.Dist(A, B) < Geo.Eps) return;

        Vector u = B - A;
        u.Normalize();

        ExtensionLine(dc, vp, pen, P1, A);
        ExtensionLine(dc, vp, pen, P2, B);
        dc.DrawLine(pen, vp.WorldToScreen(A), vp.WorldToScreen(B));
        Arrow(dc, vp, pen.Brush, A, u, ArrowSize);
        Arrow(dc, vp, pen.Brush, B, -u, ArrowSize);

        var (text, insert, rot, _) = TextInfo();
        TextEntity.DrawTextAt(dc, vp, pen.Brush, text, insert, TextHeight, rot);
    }

    public override bool HitTest(Point p, double tol)
    {
        if (Geo.DistToSegment(p, A, B) <= tol || Geo.DistToSegment(p, P1, A) <= tol ||
            Geo.DistToSegment(p, P2, B) <= tol)
            return true;
        var (_, insert, rot, w) = TextInfo();
        return TextEntity.FrameHit(p, insert, rot, w, TextHeight, tol);
    }

    public override Rect Bounds()
    {
        var (_, insert, rot, w) = TextInfo();
        Rect text = TextEntity.FrameBounds(insert, rot, w, TextHeight);
        var pts = new[] { P1, P2, A, B };
        double minX = Math.Min(text.Left, pts.Min(p => p.X)), maxX = Math.Max(text.Right, pts.Max(p => p.X));
        double minY = Math.Min(text.Top, pts.Min(p => p.Y)), maxY = Math.Max(text.Bottom, pts.Max(p => p.Y));
        return new Rect(new Point(minX, minY), new Point(maxX, maxY));
    }

    public override bool IntersectsRect(Rect r) =>
        Geo.SegmentIntersectsRect(A, B, r) || Geo.SegmentIntersectsRect(P1, A, r) ||
        Geo.SegmentIntersectsRect(P2, B, r) || Bounds().IntersectsWith(r);

    public override void Transform(Matrix m)
    {
        P1 = m.Transform(P1);
        P2 = m.Transform(P2);
        A = m.Transform(A);
        B = m.Transform(B);
        double s = Geo.ScaleOf(m);
        TextHeight *= s;
        ArrowSize *= s;
    }

    public override void Stretch(Rect box, Vector d)
    {
        if (box.Contains(P1)) P1 += d;
        if (box.Contains(P2)) P2 += d;
        if (box.Contains(A)) A += d;
        if (box.Contains(B)) B += d;
    }

    public override IEnumerable<Point> GripPoints()
    {
        yield return P1;
        yield return P2;
        yield return A;
        yield return B;
    }

    public override IEnumerable<Prim> Prims() => Enumerable.Empty<Prim>();

    public override IEnumerable<SnapPoint> SnapPoints()
    {
        foreach (Point p in new[] { P1, P2, A, B }) yield return new SnapPoint(p, SnapKind.Endpoint);
    }

    protected override Entity CloneCore() =>
        new DimensionEntity(P1, P2, A, B) { TextHeight = TextHeight, ArrowSize = ArrowSize };
}
