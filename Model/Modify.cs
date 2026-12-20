using System.Windows;

namespace CadApp.Model;

/// <summary>Các phép sửa hình học: cắt (Trim), kéo dài (Extend), bo góc (Fillet).</summary>
public static class Modify
{
    public sealed record EdgePrim(Entity Owner, Prim Shape);

    public static List<EdgePrim> BuildEdges(IEnumerable<Entity> entities) =>
        entities.SelectMany(e => e.Prims().Select(p => new EdgePrim(e, p))).ToList();

    private const double Tiny = 1e-9;

    // ======================= TRIM =======================

    /// <summary>Cắt phần của target nằm cạnh điểm click, giữa hai giao điểm gần nhất với các cạnh cắt. Trả về thông báo lỗi hoặc null.</summary>
    public static string? Trim(CadDocument doc, Entity target, Point click, List<EdgePrim> edges)
    {
        List<Entity>? pieces = target switch
        {
            LineEntity l => TrimLine(l, click, edges),
            ArcEntity a => TrimArc(a, click, edges),
            CircleEntity c => TrimCircle(c, click, edges),
            PolylineEntity p => TrimPolyline(p, click, edges),
            _ => null
        };
        if (pieces == null) return "Object does not intersect an edge.";

        doc.Remove(target);
        foreach (Entity piece in pieces) doc.AddLike(piece, target);
        return null;
    }

    /// <summary>Tìm đoạn [lo, hi] chứa tp, giới hạn bởi các giao điểm. False nếu không có cạnh nào cắt.</summary>
    private static bool Interval(List<double> ts, double tp, double min, double max, out double lo, out double hi)
    {
        lo = min;
        hi = max;
        foreach (double t in ts)
        {
            if (t < tp - Tiny) lo = Math.Max(lo, t);
            else if (t > tp + Tiny) hi = Math.Min(hi, t);
        }
        return !(lo <= min + Tiny && hi >= max - Tiny);
    }

    private static List<Entity>? TrimLine(LineEntity l, Point click, List<EdgePrim> edges)
    {
        Vector d = l.B - l.A;
        double len2 = d.LengthSquared;
        if (len2 < Tiny) return null;

        var me = new SegPrim(l.A, l.B);
        var ts = new List<double>();
        foreach (EdgePrim e in edges)
        {
            if (e.Owner == l) continue;
            foreach (Point p in Intersect.Points(me, e.Shape))
                ts.Add(Math.Clamp(Geo.Dot(p - l.A, d) / len2, 0, 1));
        }

        double tp = Math.Clamp(Geo.Dot(click - l.A, d) / len2, 0, 1);
        if (!Interval(ts, tp, 0, 1, out double lo, out double hi)) return null;

        var res = new List<Entity>();
        if (lo > Tiny) res.Add(new LineEntity(l.A, l.A + d * lo));
        if (hi < 1 - Tiny) res.Add(new LineEntity(l.A + d * hi, l.B));
        return res;
    }

    private static List<Entity>? TrimArc(ArcEntity a, Point click, List<EdgePrim> edges)
    {
        double sweep = a.Sweep;
        var me = new ArcPrim(a.Center, a.Radius, a.StartAngle, sweep);
        var ts = new List<double>();

        foreach (EdgePrim e in edges)
        {
            if (e.Owner == a) continue;
            foreach (Point p in Intersect.Points(me, e.Shape))
            {
                double u = Geo.Norm(Geo.Angle(a.Center, p) - a.StartAngle);
                if (u > sweep + 1e-7)
                {
                    if (u > 2 * Math.PI - 1e-7) u = 0; else continue;
                }
                ts.Add(Math.Min(u, sweep));
            }
        }

        double tp = Geo.Norm(Geo.Angle(a.Center, click) - a.StartAngle);
        if (tp > sweep) tp = (tp - sweep < 2 * Math.PI - tp) ? sweep : 0;

        if (!Interval(ts, tp, 0, sweep, out double lo, out double hi)) return null;

        var res = new List<Entity>();
        if (lo > Tiny) res.Add(new ArcEntity(a.Center, a.Radius, a.StartAngle, a.StartAngle + lo));
        if (hi < sweep - Tiny) res.Add(new ArcEntity(a.Center, a.Radius, a.StartAngle + hi, a.EndAngle));
        return res;
    }

    private static List<Entity>? TrimCircle(CircleEntity c, Point click, List<EdgePrim> edges)
    {
        var me = new ArcPrim(c.Center, c.Radius, 0, 2 * Math.PI);
        var angs = new List<double>();

        foreach (EdgePrim e in edges)
        {
            if (e.Owner == c) continue;
            foreach (Point p in Intersect.Points(me, e.Shape))
            {
                double a = Geo.Norm(Geo.Angle(c.Center, p));
                if (!angs.Any(x => Math.Abs(x - a) < 1e-7)) angs.Add(a);
            }
        }
        if (angs.Count < 2) return null;

        double phi = Geo.Norm(Geo.Angle(c.Center, click));
        double prev = 0, next = 0, bestBack = double.MaxValue, bestFwd = double.MaxValue;
        foreach (double a in angs)
        {
            double back = Geo.Norm(phi - a), fwd = Geo.Norm(a - phi);
            if (back > Tiny && back < bestBack) { bestBack = back; prev = a; }
            if (fwd > Tiny && fwd < bestFwd) { bestFwd = fwd; next = a; }
        }

        double end = prev;
        if (end <= next) end += 2 * Math.PI;
        return new List<Entity> { new ArcEntity(c.Center, c.Radius, next, end) };
    }

    private static List<Entity>? TrimPolyline(PolylineEntity pl, Point click, List<EdgePrim> edges)
    {
        List<Point> pts = pl.Points;
        int n = pts.Count;
        if (n < 2) return null;

        bool closed = pl.Closed && n > 2;
        int segCount = closed ? n : n - 1;

        int k = -1;
        double best = double.MaxValue;
        for (int i = 0; i < segCount; i++)
        {
            double d = Geo.DistToSegment(click, pts[i], pts[(i + 1) % n]);
            if (d < best) { best = d; k = i; }
        }

        Point a = pts[k], b = pts[(k + 1) % n];
        Vector v = b - a;
        double len2 = v.LengthSquared;
        if (len2 < Tiny) return null;

        var me = new SegPrim(a, b);
        var ts = new List<double>();
        foreach (EdgePrim e in edges)
        {
            if (e.Owner == pl && e.Shape.Equals(me)) continue;
            foreach (Point p in Intersect.Points(me, e.Shape))
                ts.Add(Math.Clamp(Geo.Dot(p - a, v) / len2, 0, 1));
        }

        double tp = Math.Clamp(Geo.Dot(click - a, v) / len2, 0, 1);
        if (!Interval(ts, tp, 0, 1, out double lo, out double hi)) return null;

        Point cut1 = a + v * lo, cut2 = a + v * hi;
        var res = new List<Entity>();

        if (closed)
        {
            // Polyline kín bị cắt thành một polyline hở đi vòng từ cut2 quanh về cut1.
            var list = new List<Point>();
            if (hi < 1 - Tiny) list.Add(cut2);
            for (int i = 1; i <= n; i++) list.Add(pts[(k + i) % n]);
            if (lo > Tiny) list.Add(cut1);
            if (list.Count >= 2) res.Add(new PolylineEntity(list, false));
        }
        else
        {
            var first = new List<Point>();
            for (int i = 0; i <= k; i++) first.Add(pts[i]);
            if (lo > Tiny) first.Add(cut1);

            var second = new List<Point>();
            if (hi < 1 - Tiny) second.Add(cut2);
            for (int i = k + 1; i < n; i++) second.Add(pts[i]);

            if (first.Count >= 2) res.Add(new PolylineEntity(first, false));
            if (second.Count >= 2) res.Add(new PolylineEntity(second, false));
        }
        return res;
    }

    // ======================= EXTEND =======================

    /// <summary>Kéo dài đầu gần điểm click của target tới cạnh biên gần nhất. Trả về thông báo lỗi hoặc null.</summary>
    public static string? Extend(Entity target, Point click, List<EdgePrim> edges) =>
        target switch
        {
            LineEntity l => ExtendLine(l, click, edges),
            ArcEntity a => ExtendArc(a, click, edges),
            PolylineEntity p => ExtendPolyline(p, click, edges),
            CircleEntity => "A circle cannot be extended.",
            _ => "This object cannot be extended."
        };

    private static Point? NearestAlongRay(Point origin, Vector dir, List<EdgePrim> edges, Entity target)
    {
        var ray = new SegPrim(origin, origin + dir * 1e6);
        double bestS = double.MaxValue;
        Point? best = null;

        foreach (EdgePrim e in edges)
        {
            if (e.Owner == target) continue;
            foreach (Point p in Intersect.Points(ray, e.Shape))
            {
                double s = Geo.Dot(p - origin, dir);
                if (s > 1e-7 && s < bestS) { bestS = s; best = p; }
            }
        }
        return best;
    }

    private static string? ExtendLine(LineEntity l, Point click, List<EdgePrim> edges)
    {
        Vector d = l.B - l.A;
        double len = d.Length;
        if (len < Tiny) return "Zero-length line.";

        Vector u = d / len;
        bool atStart = Geo.Dot(click - l.A, u) / len < 0.5;
        Point end = atStart ? l.A : l.B;
        Vector dir = atStart ? -u : u;

        Point? hit = NearestAlongRay(end, dir, edges, l);
        if (hit == null) return "No boundary edge found in that direction.";

        if (atStart) l.A = hit.Value; else l.B = hit.Value;
        return null;
    }

    private static string? ExtendPolyline(PolylineEntity pl, Point click, List<EdgePrim> edges)
    {
        if (pl.Closed) return "A closed polyline cannot be extended.";
        List<Point> pts = pl.Points;
        if (pts.Count < 2) return "Invalid polyline.";

        bool atStart = Geo.Dist(click, pts[0]) < Geo.Dist(click, pts[^1]);
        Point end = atStart ? pts[0] : pts[^1];
        Point inner = atStart ? pts[1] : pts[^2];

        Vector dir = end - inner;
        if (dir.Length < Tiny) return "Zero-length segment.";
        dir.Normalize();

        Point? hit = NearestAlongRay(end, dir, edges, pl);
        if (hit == null) return "No boundary edge found in that direction.";

        pts[atStart ? 0 : pts.Count - 1] = hit.Value;
        return null;
    }

    private static string? ExtendArc(ArcEntity a, Point click, List<EdgePrim> edges)
    {
        double sweep = a.Sweep;
        bool atEnd = Geo.Dist(click, a.PointAt(a.EndAngle)) <= Geo.Dist(click, a.PointAt(a.StartAngle));

        var circle = new ArcPrim(a.Center, a.Radius, 0, 2 * Math.PI);
        double bestDelta = double.MaxValue;

        foreach (EdgePrim e in edges)
        {
            if (e.Owner == a) continue;
            foreach (Point p in Intersect.Points(circle, e.Shape))
            {
                double theta = Geo.Angle(a.Center, p);
                double delta = atEnd ? Geo.Norm(theta - a.EndAngle) : Geo.Norm(a.StartAngle - theta);
                if (delta > 1e-7 && delta < 2 * Math.PI - sweep - 1e-7 && delta < bestDelta)
                    bestDelta = delta;
            }
        }
        if (bestDelta == double.MaxValue) return "No boundary edge found in that direction.";

        if (atEnd) a.EndAngle += bestDelta; else a.StartAngle -= bestDelta;
        return null;
    }

    // ======================= FILLET =======================

    /// <summary>Bo góc giữa hai đường thẳng. Phần giữ lại của mỗi đường là phía chứa điểm pick.</summary>
    public static string? FilletLines(CadDocument doc, LineEntity l1, Point click1,
                                      LineEntity l2, Point click2, double radius, bool trim)
    {
        if (ReferenceEquals(l1, l2)) return "Select two different lines.";

        Vector r = l1.B - l1.A, s = l2.B - l2.A;
        double denom = r.X * s.Y - r.Y * s.X;
        if (r.Length < Tiny || s.Length < Tiny || Math.Abs(denom) < 1e-12 * r.Length * s.Length)
            return "The lines are parallel; cannot fillet.";

        Vector qp = l2.A - l1.A;
        double t = (qp.X * s.Y - qp.Y * s.X) / denom;
        Point x = l1.A + r * t;                       // giao điểm của hai đường kéo dài

        Vector u1 = DirFrom(x, l1, click1), u2 = DirFrom(x, l2, click2);
        double theta = Math.Acos(Math.Clamp(Geo.Dot(u1, u2), -1, 1));
        if (theta < 1e-6 || Math.PI - theta < 1e-6) return "The lines are collinear; cannot fillet.";

        double tan = radius / Math.Tan(theta / 2);    // khoảng cách từ giao điểm tới tiếp điểm
        double far1 = Math.Max(Geo.Dot(l1.A - x, u1), Geo.Dot(l1.B - x, u1));
        double far2 = Math.Max(Geo.Dot(l2.A - x, u2), Geo.Dot(l2.B - x, u2));
        if (far1 <= tan + Tiny || far2 <= tan + Tiny) return "Radius is too large for the selected lines.";

        Point t1 = x + u1 * tan, t2 = x + u2 * tan;

        if (trim)
        {
            ShortenTo(l1, x, u1, t1);
            ShortenTo(l2, x, u2, t2);
        }

        if (radius > Tiny)
        {
            Vector bis = u1 + u2;
            bis.Normalize();
            double toCenter = radius / Math.Sin(theta / 2);
            Point mid = x + bis * (toCenter - radius);          // điểm giữa cung, gần giao điểm nhất
            ArcEntity? arc = ArcEntity.FromThreePoints(t1, mid, t2);
            if (arc != null) doc.AddLike(arc, l1);
        }
        return null;
    }

    private static Vector DirFrom(Point x, LineEntity l, Point click)
    {
        Vector v = l.B - l.A;
        v.Normalize();
        return Geo.Dot(click - x, v) >= 0 ? v : -v;
    }

    /// <summary>Giữ lại phần xa giao điểm x (theo hướng u) và cắt/kéo đầu gần tới điểm tiếp xúc.</summary>
    private static void ShortenTo(LineEntity l, Point x, Vector u, Point tangent)
    {
        if (Geo.Dot(l.A - x, u) >= Geo.Dot(l.B - x, u)) l.B = tangent;   // A là đầu xa
        else l.A = tangent;
    }
}
