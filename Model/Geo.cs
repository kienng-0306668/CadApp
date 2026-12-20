using System.Windows;
using System.Windows.Media;

namespace CadApp.Model;

/// <summary>Các hàm hình học dùng chung.</summary>
public static class Geo
{
    public const double Eps = 1e-9;

    public static double Dist(Point a, Point b) => (b - a).Length;

    public static double Angle(Point from, Point to) => Math.Atan2(to.Y - from.Y, to.X - from.X);

    /// <summary>Đưa góc về [0, 2π).</summary>
    public static double Norm(double a)
    {
        double t = 2 * Math.PI;
        a %= t;
        if (a < 0) a += t;
        return a;
    }

    public static Point Mid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    public static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y;

    // ---------- Ma trận biến đổi (góc dương = ngược chiều kim đồng hồ, trục Y hướng lên) ----------

    public static Matrix Translation(Vector d) => new(1, 0, 0, 1, d.X, d.Y);

    public static Matrix RotationAbout(Point c, double rad)
    {
        double cos = Math.Cos(rad), sin = Math.Sin(rad);
        return new Matrix(cos, sin, -sin, cos,
                          c.X - c.X * cos + c.Y * sin,
                          c.Y - c.X * sin - c.Y * cos);
    }

    public static Matrix ScalingAbout(Point c, double s) =>
        new(s, 0, 0, s, c.X * (1 - s), c.Y * (1 - s));

    /// <summary>Đối xứng qua đường thẳng đi qua a và b.</summary>
    public static Matrix MirrorAcross(Point a, Point b)
    {
        double phi = Angle(a, b);
        double c2 = Math.Cos(2 * phi), s2 = Math.Sin(2 * phi);
        return new Matrix(c2, s2, s2, -c2,
                          a.X - (a.X * c2 + a.Y * s2),
                          a.Y - (a.X * s2 - a.Y * c2));
    }

    /// <summary>Hệ số tỉ lệ của phép biến đổi đồng dạng.</summary>
    public static double ScaleOf(Matrix m) => Math.Sqrt(Math.Abs(m.Determinant));

    // ---------- Khoảng cách và giao cắt ----------

    public static double DistToSegment(Point p, Point a, Point b)
    {
        Vector ab = b - a;
        double len2 = ab.LengthSquared;
        if (len2 < 1e-18) return Dist(p, a);
        double t = Math.Clamp(((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2, 0, 1);
        return Dist(p, new Point(a.X + t * ab.X, a.Y + t * ab.Y));
    }

    private static double Cross(Point a, Point b, Point c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static bool OnSegment(Point a, Point b, Point p) =>
        Math.Min(a.X, b.X) <= p.X && p.X <= Math.Max(a.X, b.X) &&
        Math.Min(a.Y, b.Y) <= p.Y && p.Y <= Math.Max(a.Y, b.Y);

    public static bool SegmentsIntersect(Point p1, Point p2, Point p3, Point p4)
    {
        double d1 = Cross(p3, p4, p1), d2 = Cross(p3, p4, p2);
        double d3 = Cross(p1, p2, p3), d4 = Cross(p1, p2, p4);

        if (((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) &&
            ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0)))
            return true;

        return (d1 == 0 && OnSegment(p3, p4, p1)) || (d2 == 0 && OnSegment(p3, p4, p2)) ||
               (d3 == 0 && OnSegment(p1, p2, p3)) || (d4 == 0 && OnSegment(p1, p2, p4));
    }

    public static bool SegmentIntersectsRect(Point a, Point b, Rect r)
    {
        if (r.Contains(a) || r.Contains(b)) return true;

        var tl = new Point(r.Left, r.Top);
        var tr = new Point(r.Right, r.Top);
        var br = new Point(r.Right, r.Bottom);
        var bl = new Point(r.Left, r.Bottom);

        return SegmentsIntersect(a, b, tl, tr) || SegmentsIntersect(a, b, tr, br) ||
               SegmentsIntersect(a, b, br, bl) || SegmentsIntersect(a, b, bl, tl);
    }

    /// <summary>Đường tròn đi qua 3 điểm. Trả false nếu 3 điểm thẳng hàng.</summary>
    public static bool Circumcircle(Point a, Point b, Point c, out Point center, out double radius)
    {
        center = default;
        radius = 0;

        double d = 2 * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
        if (Math.Abs(d) < 1e-12) return false;

        double a2 = a.X * a.X + a.Y * a.Y;
        double b2 = b.X * b.X + b.Y * b.Y;
        double c2 = c.X * c.X + c.Y * c.Y;

        double ux = (a2 * (b.Y - c.Y) + b2 * (c.Y - a.Y) + c2 * (a.Y - b.Y)) / d;
        double uy = (a2 * (c.X - b.X) + b2 * (a.X - c.X) + c2 * (b.X - a.X)) / d;

        center = new Point(ux, uy);
        radius = Dist(center, a);
        return true;
    }
}
