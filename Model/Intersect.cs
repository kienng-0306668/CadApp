using System.Windows;

namespace CadApp.Model;

/// <summary>Hình nguyên thủy dùng để tính giao điểm: đoạn thẳng hoặc cung tròn (cả đường tròn khi Sweep = 2π).</summary>
public abstract record Prim;
public sealed record SegPrim(Point A, Point B) : Prim;
public sealed record ArcPrim(Point C, double R, double Start, double Sweep) : Prim;

public static class Intersect
{
    private const double E = 1e-9;

    public static List<Point> Points(Prim a, Prim b)
    {
        switch (a)
        {
            case SegPrim sa when b is SegPrim sb: return SegSeg(sa, sb);
            case SegPrim sc when b is ArcPrim ad: return SegArc(sc, ad);
            case ArcPrim ae when b is SegPrim sd: return SegArc(sd, ae);
            case ArcPrim af when b is ArcPrim ag: return ArcArc(af, ag);
            default: return new List<Point>();
        }
    }

    public static bool InArc(ArcPrim c, Point p)
    {
        if (c.Sweep >= 2 * Math.PI - 1e-9) return true;
        double u = Geo.Norm(Geo.Angle(c.C, p) - c.Start);
        return u <= c.Sweep + 1e-7 || u >= 2 * Math.PI - 1e-7;
    }

    private static List<Point> SegSeg(SegPrim p, SegPrim q)
    {
        var res = new List<Point>();
        Vector r = p.B - p.A, s = q.B - q.A;
        if (r.Length < E || s.Length < E) return res;

        double denom = r.X * s.Y - r.Y * s.X;
        if (Math.Abs(denom) < 1e-12 * r.Length * s.Length) return res;    // song song

        Vector qp = q.A - p.A;
        double t = (qp.X * s.Y - qp.Y * s.X) / denom;
        double u = (qp.X * r.Y - qp.Y * r.X) / denom;
        if (t >= -E && t <= 1 + E && u >= -E && u <= 1 + E)
            res.Add(p.A + r * Math.Clamp(t, 0, 1));
        return res;
    }

    private static List<Point> SegArc(SegPrim s, ArcPrim c)
    {
        var res = new List<Point>();
        Vector d = s.B - s.A, f = s.A - c.C;
        double a = d.LengthSquared;
        if (a < 1e-18) return res;

        double b = 2 * (f.X * d.X + f.Y * d.Y);
        double cc = f.LengthSquared - c.R * c.R;
        double disc = b * b - 4 * a * cc;
        if (disc < 0)
        {
            if (disc > -1e-9 * Math.Max(1, b * b)) disc = 0;
            else return res;
        }

        double sq = Math.Sqrt(disc);
        foreach (double t in new[] { (-b - sq) / (2 * a), (-b + sq) / (2 * a) }.Distinct())
        {
            if (t < -E || t > 1 + E) continue;
            Point p = s.A + d * Math.Clamp(t, 0, 1);
            if (InArc(c, p)) res.Add(p);
        }
        return res;
    }

    private static List<Point> ArcArc(ArcPrim c1, ArcPrim c2)
    {
        var res = new List<Point>();
        double d = Geo.Dist(c1.C, c2.C);
        if (d < E) return res;                                           // đồng tâm
        if (d > c1.R + c2.R + E || d < Math.Abs(c1.R - c2.R) - E) return res;

        double a = (c1.R * c1.R - c2.R * c2.R + d * d) / (2 * d);
        double h = Math.Sqrt(Math.Max(0, c1.R * c1.R - a * a));
        Vector dir = (c2.C - c1.C) / d;
        Point mid = c1.C + dir * a;
        var perp = new Vector(-dir.Y, dir.X);

        foreach (Point p in new[] { mid + perp * h, mid - perp * h })
            if (InArc(c1, p) && InArc(c2, p) && !res.Any(q => Geo.Dist(p, q) < 1e-7))
                res.Add(p);
        return res;
    }
}
