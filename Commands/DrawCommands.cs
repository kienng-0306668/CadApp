using System.Windows;
using System.Windows.Media;
using CadApp.Model;
using CadApp.Rendering;

namespace CadApp.Commands;

// ======================= LINE =======================
public class LineCommand : CadCommand
{
    private Point? _first;
    private Point? _last;
    private readonly List<LineEntity> _made = new();

    public override string Name => "LINE";
    public override Point? BasePoint => _last;

    protected override void OnBegin() => Prompt = "LINE Specify first point:";

    public override void OnPoint(Point p)
    {
        if (_last == null)
        {
            _first = _last = p;
        }
        else
        {
            if (Geo.Dist(_last.Value, p) < Geo.Eps) return;
            var line = new LineEntity(_last.Value, p);
            Doc.Add(line);
            _made.Add(line);
            _last = p;
        }
        Prompt = _made.Count >= 2 ? "Specify next point or [Close/Undo]:" : "Specify next point or [Undo]:";
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (_last == null) { base.OnNumber(value, cursor); return; }
        Point? p = DirectDistance(_last.Value, cursor, value);
        if (p != null) OnPoint(p.Value);
    }

    public override bool OnKeyword(string text)
    {
        if (Is(text, "C", "CLOSE") && _made.Count >= 2 && _last != null && _first != null)
        {
            Doc.Add(new LineEntity(_last.Value, _first.Value));
            Finish();
            return true;
        }
        if (Is(text, "U", "UNDO"))
        {
            if (_made.Count > 0)
            {
                LineEntity undone = _made[^1];
                _made.RemoveAt(_made.Count - 1);
                Doc.Remove(undone);
                _last = undone.A;
            }
            return true;
        }
        return false;
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (_last != null) new LineEntity(_last.Value, cursor).Draw(dc, vp, pen);
    }
}

// ======================= POLYLINE =======================
public class PolylineCommand : CadCommand
{
    private readonly List<Point> _pts = new();

    public override string Name => "PLINE";

    public override Point? BasePoint
    {
        get
        {
            if (_pts.Count == 0) return null;
            return _pts[^1];
        }
    }

    protected override void OnBegin() => Prompt = "PLINE Specify start point:";

    private void UpdatePrompt() =>
        Prompt = _pts.Count == 0 ? "PLINE Specify start point:"
               : _pts.Count >= 3 ? "Specify next point or [Close/Undo]:"
               : "Specify next point or [Undo]:";

    public override void OnPoint(Point p)
    {
        if (_pts.Count > 0 && Geo.Dist(_pts[^1], p) < Geo.Eps) return;
        _pts.Add(p);
        UpdatePrompt();
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (_pts.Count == 0) { base.OnNumber(value, cursor); return; }
        Point? p = DirectDistance(_pts[^1], cursor, value);
        if (p != null) OnPoint(p.Value);
    }

    public override bool OnKeyword(string text)
    {
        if (Is(text, "C", "CLOSE") && _pts.Count >= 3)
        {
            Commit(true);
            return true;
        }
        if (Is(text, "U", "UNDO"))
        {
            if (_pts.Count > 0) _pts.RemoveAt(_pts.Count - 1);
            UpdatePrompt();
            return true;
        }
        return false;
    }

    private void Commit(bool closed)
    {
        if (_pts.Count >= 2) Doc.Add(new PolylineEntity(_pts.ToList(), closed));
        Finish();
    }

    public override void OnEnter() => Commit(false);
    public override void OnCancel() => Commit(false);

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (_pts.Count == 0) return;
        var preview = _pts.ToList();
        preview.Add(cursor);
        new PolylineEntity(preview).Draw(dc, vp, pen);
    }
}

// ======================= RECTANGLE =======================
public class RectangleCommand : CadCommand
{
    private Point? _c1;

    public override string Name => "RECTANGLE";
    public override Point? BasePoint => _c1;

    protected override void OnBegin() => Prompt = "RECTANGLE Specify first corner point:";

    private static List<Point> Corners(Point a, Point b) => new()
    {
        new Point(a.X, a.Y), new Point(b.X, a.Y), new Point(b.X, b.Y), new Point(a.X, b.Y)
    };

    public override void OnPoint(Point p)
    {
        if (_c1 == null)
        {
            _c1 = p;
            Prompt = "Specify other corner point:";
            return;
        }

        if (Math.Abs(p.X - _c1.Value.X) < Geo.Eps || Math.Abs(p.Y - _c1.Value.Y) < Geo.Eps)
        {
            Say("Invalid corner: rectangle must have non-zero width and height.");
            return;
        }

        Doc.Add(new PolylineEntity(Corners(_c1.Value, p), true));
        Finish();
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (_c1 != null) new PolylineEntity(Corners(_c1.Value, cursor), true).Draw(dc, vp, pen);
    }
}

// ======================= CIRCLE =======================
public class CircleCommand : CadCommand
{
    private enum Mode { Center, Radius, Diameter, TwoPoint, ThreePoint }

    private Mode _mode = Mode.Center;
    private Point _center;
    private readonly List<Point> _pts = new();

    public override string Name => "CIRCLE";

    public override Point? BasePoint
    {
        get
        {
            if (_mode is Mode.Radius or Mode.Diameter) return _center;
            if (_pts.Count > 0) return _pts[^1];
            return null;
        }
    }

    protected override void OnBegin() =>
        Prompt = "CIRCLE Specify center point for circle or [3P/2P]:";

    private void Create(Point center, double radius)
    {
        if (radius < Geo.Eps)
        {
            Say("Requires a positive, non-zero radius.");
            return;
        }
        Doc.Add(new CircleEntity(center, radius));
        Finish();
    }

    public override void OnPoint(Point p)
    {
        switch (_mode)
        {
            case Mode.Center:
                _center = p;
                _mode = Mode.Radius;
                Prompt = "Specify radius of circle or [Diameter]:";
                break;

            case Mode.Radius:
                Create(_center, Geo.Dist(_center, p));
                break;

            case Mode.Diameter:
                Create(_center, Geo.Dist(_center, p) / 2);
                break;

            case Mode.TwoPoint:
                _pts.Add(p);
                if (_pts.Count == 1)
                    Prompt = "Specify second end point of circle's diameter:";
                else
                    Create(Geo.Mid(_pts[0], _pts[1]), Geo.Dist(_pts[0], _pts[1]) / 2);
                break;

            case Mode.ThreePoint:
                _pts.Add(p);
                if (_pts.Count == 1) Prompt = "Specify second point on circle:";
                else if (_pts.Count == 2) Prompt = "Specify third point on circle:";
                else if (Geo.Circumcircle(_pts[0], _pts[1], _pts[2], out Point c, out double r))
                    Create(c, r);
                else
                {
                    Say("The three points are collinear. Try again.");
                    _pts.Clear();
                    Prompt = "Specify first point on circle:";
                }
                break;
        }
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (_mode == Mode.Radius) Create(_center, value);
        else if (_mode == Mode.Diameter) Create(_center, value / 2);
        else base.OnNumber(value, cursor);
    }

    public override bool OnKeyword(string text)
    {
        if (_mode == Mode.Center && Is(text, "3P"))
        {
            _mode = Mode.ThreePoint;
            Prompt = "Specify first point on circle:";
            return true;
        }
        if (_mode == Mode.Center && Is(text, "2P"))
        {
            _mode = Mode.TwoPoint;
            Prompt = "Specify first end point of circle's diameter:";
            return true;
        }
        if (_mode == Mode.Radius && Is(text, "D", "DIAMETER"))
        {
            _mode = Mode.Diameter;
            Prompt = "Specify diameter of circle:";
            return true;
        }
        return false;
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        switch (_mode)
        {
            case Mode.Radius:
                new CircleEntity(_center, Geo.Dist(_center, cursor)).Draw(dc, vp, pen);
                break;
            case Mode.Diameter:
                new CircleEntity(_center, Geo.Dist(_center, cursor) / 2).Draw(dc, vp, pen);
                break;
            case Mode.TwoPoint when _pts.Count == 1:
                new CircleEntity(Geo.Mid(_pts[0], cursor), Geo.Dist(_pts[0], cursor) / 2).Draw(dc, vp, pen);
                break;
            case Mode.ThreePoint when _pts.Count == 1:
                new LineEntity(_pts[0], cursor).Draw(dc, vp, pen);
                break;
            case Mode.ThreePoint when _pts.Count == 2:
                if (Geo.Circumcircle(_pts[0], _pts[1], cursor, out Point c, out double r))
                    new CircleEntity(c, r).Draw(dc, vp, pen);
                break;
        }
    }
}

// ======================= ARC =======================
public class ArcCommand : CadCommand
{
    private enum St { Start, Second, End, CCenter, CStart, CEnd }

    private St _st = St.Start;
    private Point _p1, _p2, _c;

    public override string Name => "ARC";

    public override Point? BasePoint
    {
        get
        {
            switch (_st)
            {
                case St.Second: return _p1;
                case St.End: return _p2;
                case St.CStart: return _c;
                case St.CEnd: return _p1;
                default: return null;
            }
        }
    }

    protected override void OnBegin() => Prompt = "ARC Specify start point of arc or [Center]:";

    public override void OnPoint(Point p)
    {
        switch (_st)
        {
            case St.Start:
                _p1 = p;
                _st = St.Second;
                Prompt = "Specify second point of arc:";
                break;

            case St.Second:
                _p2 = p;
                _st = St.End;
                Prompt = "Specify end point of arc:";
                break;

            case St.End:
                ArcEntity? arc3 = ArcEntity.FromThreePoints(_p1, _p2, p);
                if (arc3 == null) Say("The three points are collinear; cannot create an arc.");
                else Doc.Add(arc3);
                Finish();
                break;

            case St.CCenter:
                _c = p;
                _st = St.CStart;
                Prompt = "Specify start point of arc:";
                break;

            case St.CStart:
                _p1 = p;
                _st = St.CEnd;
                Prompt = "Specify end point of arc (counterclockwise):";
                break;

            case St.CEnd:
                ArcEntity? arcC = ArcEntity.FromCenterStartEnd(_c, _p1, p);
                if (arcC == null) Say("Invalid radius; cannot create an arc.");
                else Doc.Add(arcC);
                Finish();
                break;
        }
    }

    public override bool OnKeyword(string text)
    {
        if (_st == St.Start && Is(text, "C", "CENTER"))
        {
            _st = St.CCenter;
            Prompt = "Specify center point of arc:";
            return true;
        }
        return false;
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        switch (_st)
        {
            case St.Second:
                new LineEntity(_p1, cursor).Draw(dc, vp, pen);
                break;
            case St.End:
                ArcEntity? a3 = ArcEntity.FromThreePoints(_p1, _p2, cursor);
                if (a3 != null) a3.Draw(dc, vp, pen);
                else new PolylineEntity(new List<Point> { _p1, _p2, cursor }).Draw(dc, vp, pen);
                break;
            case St.CStart:
                new LineEntity(_c, cursor).Draw(dc, vp, pen);
                break;
            case St.CEnd:
                new LineEntity(_c, _p1).Draw(dc, vp, pen);
                ArcEntity? ac = ArcEntity.FromCenterStartEnd(_c, _p1, cursor);
                if (ac != null) ac.Draw(dc, vp, pen);
                break;
        }
    }
}
