using System.Windows;
using System.Windows.Media;
using CadApp.Model;
using CadApp.Rendering;

namespace CadApp.Commands;

/// <summary>
/// Lớp cơ sở cho lệnh "chọn đối tượng, Enter, rồi thao tác" (Move, Copy, Rotate...).
/// Nếu đã chọn trước (noun-verb) thì bỏ qua bước chọn.
/// </summary>
public abstract class ObjectsCommand : CadCommand
{
    protected bool Selecting;

    protected abstract string SelectPrompt { get; }
    protected abstract void BeginActive(bool fromPickFirst);
    protected abstract void OnActivePoint(Point p);
    protected virtual void OnEnterActive() => Finish();

    public override bool IsSelectingObjects => Selecting && !IsFinished;

    protected override void OnBegin()
    {
        if (Doc.Selection.Count > 0)
        {
            Selecting = false;
            BeginActive(true);
        }
        else
        {
            Selecting = true;
            Prompt = SelectPrompt;
        }
    }

    public sealed override void OnEnter()
    {
        if (Selecting)
        {
            if (Doc.Selection.Count == 0) { Finish(); return; }
            Selecting = false;
            BeginActive(false);
        }
        else
        {
            OnEnterActive();
        }
    }

    public override void OnPoint(Point p)
    {
        if (!Selecting) OnActivePoint(p);
    }

    /// <summary>Bản sao "bóng" của các đối tượng đang chọn sau khi áp một thao tác.</summary>
    protected IEnumerable<Entity> Ghosts(Action<Entity> op)
    {
        foreach (Entity e in Doc.Selection)
        {
            Entity c = e.Clone();
            op(c);
            yield return c;
        }
    }

    protected IEnumerable<Entity> Ghosts(Matrix m) => Ghosts(c => c.Transform(m));

    protected static void DrawGhosts(DrawingContext dc, Viewport vp, IEnumerable<Entity> ghosts)
    {
        foreach (Entity g in ghosts) g.Draw(dc, vp, g.GetPen(false));
    }

    protected void Done()
    {
        Doc.Selection.Clear();
        Finish();
    }
}

// ======================= SELECT =======================
public class SelectCommand : ObjectsCommand
{
    public override string Name => "SELECT";
    protected override string SelectPrompt => "SELECT Select objects:";
    protected override void BeginActive(bool fromPickFirst) => Finish();   // giữ nguyên vùng chọn
    protected override void OnActivePoint(Point p) { }
}

// ======================= ERASE =======================
public class EraseCommand : ObjectsCommand
{
    public override string Name => "ERASE";
    protected override string SelectPrompt => "ERASE Select objects:";

    protected override void BeginActive(bool fromPickFirst)
    {
        Doc.EraseSelection();
        Finish();
    }

    protected override void OnActivePoint(Point p) { }
}

// ======================= MOVE =======================
public class MoveCommand : ObjectsCommand
{
    private enum St { Base, Second, Displacement }

    private St _st;
    private Point _base;

    public override string Name => "MOVE";
    protected override string SelectPrompt => "MOVE Select objects:";

    public override Point? BasePoint
    {
        get
        {
            if (!Selecting && _st == St.Second) return _base;
            return null;
        }
    }

    protected override void BeginActive(bool fromPickFirst)
    {
        _st = St.Base;
        Prompt = fromPickFirst ? "MOVE Specify base point or [Displacement]:"
                               : "Specify base point or [Displacement]:";
    }

    private void Apply(Vector d)
    {
        if (d.Length > Geo.Eps)
            foreach (Entity e in Doc.Selection) e.Move(d);
        Done();
    }

    protected override void OnActivePoint(Point p)
    {
        switch (_st)
        {
            case St.Base:
                _base = p;
                _st = St.Second;
                Prompt = "Specify second point or <use first point as displacement>:";
                break;
            case St.Second:
                Apply(p - _base);
                break;
            case St.Displacement:
                Apply(new Vector(p.X, p.Y));        // điểm nhập vào chính là vector dịch chuyển
                break;
        }
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (Selecting || _st != St.Second) { base.OnNumber(value, cursor); return; }
        Point? p = DirectDistance(_base, cursor, value);
        if (p != null) OnActivePoint(p.Value);
    }

    public override bool OnKeyword(string text)
    {
        if (!Selecting && _st == St.Base && Is(text, "D", "DISPLACEMENT"))
        {
            _st = St.Displacement;
            Prompt = "Specify displacement (x,y):";
            return true;
        }
        return false;
    }

    protected override void OnEnterActive()
    {
        if (_st == St.Second) Apply(new Vector(_base.X, _base.Y));   // Enter: dùng điểm gốc làm vector
        else Finish();
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (Selecting || _st != St.Second) return;
        DrawGhosts(dc, vp, Ghosts(Geo.Translation(cursor - _base)));
        new LineEntity(_base, cursor).Draw(dc, vp, pen);
    }
}

// ======================= COPY =======================
public class CopyCommand : ObjectsCommand
{
    private enum St { Base, Second, Displacement }

    private St _st;
    private Point _base;
    private int _made;

    public override string Name => "COPY";
    protected override string SelectPrompt => "COPY Select objects:";

    public override Point? BasePoint
    {
        get
        {
            if (!Selecting && _st == St.Second) return _base;
            return null;
        }
    }

    protected override void BeginActive(bool fromPickFirst)
    {
        _st = St.Base;
        Prompt = fromPickFirst ? "COPY Specify base point or [Displacement]:"
                               : "Specify base point or [Displacement]:";
    }

    private void MakeCopies(Vector d)
    {
        foreach (Entity e in Doc.Selection.ToList())
        {
            Entity c = e.Clone();
            c.Transform(Geo.Translation(d));
            Doc.AddLike(c, e);
        }
        _made++;
    }

    protected override void OnActivePoint(Point p)
    {
        switch (_st)
        {
            case St.Base:
                _base = p;
                _st = St.Second;
                Prompt = "Specify second point or <use first point as displacement>:";
                break;

            case St.Second:                       // sao chép liên tiếp cho tới khi Enter / Exit
                MakeCopies(p - _base);
                Prompt = "Specify second point or [Exit]:";
                break;

            case St.Displacement:
                MakeCopies(new Vector(p.X, p.Y));
                Done();
                break;
        }
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (Selecting || _st != St.Second) { base.OnNumber(value, cursor); return; }
        Point? p = DirectDistance(_base, cursor, value);
        if (p != null) OnActivePoint(p.Value);
    }

    public override bool OnKeyword(string text)
    {
        if (Selecting) return false;
        if (_st == St.Base && Is(text, "D", "DISPLACEMENT"))
        {
            _st = St.Displacement;
            Prompt = "Specify displacement (x,y):";
            return true;
        }
        if (_st == St.Second && Is(text, "E", "EXIT"))
        {
            Done();
            return true;
        }
        return false;
    }

    protected override void OnEnterActive()
    {
        if (_st == St.Second && _made == 0) MakeCopies(new Vector(_base.X, _base.Y));
        Done();
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (Selecting || _st != St.Second) return;
        DrawGhosts(dc, vp, Ghosts(Geo.Translation(cursor - _base)));
        new LineEntity(_base, cursor).Draw(dc, vp, pen);
    }
}

// ======================= ROTATE =======================
public class RotateCommand : ObjectsCommand
{
    private enum St { Base, Angle }

    private St _st;
    private Point _base;
    private bool _copy;

    public override string Name => "ROTATE";
    protected override string SelectPrompt => "ROTATE Select objects:";

    public override Point? BasePoint
    {
        get
        {
            if (!Selecting && _st == St.Angle) return _base;
            return null;
        }
    }

    protected override void BeginActive(bool fromPickFirst)
    {
        _st = St.Base;
        Prompt = fromPickFirst ? "ROTATE Specify base point:" : "Specify base point:";
    }

    private void Apply(double radians)
    {
        Matrix m = Geo.RotationAbout(_base, radians);
        foreach (Entity e in Doc.Selection.ToList())
        {
            if (_copy)
            {
                Entity c = e.Clone();
                c.Transform(m);
                Doc.AddLike(c, e);
            }
            else e.Transform(m);
        }
        Done();
    }

    protected override void OnActivePoint(Point p)
    {
        if (_st == St.Base)
        {
            _base = p;
            _st = St.Angle;
            Prompt = "Specify rotation angle or [Copy]:";
        }
        else Apply(Geo.Angle(_base, p));
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (Selecting || _st != St.Angle) { base.OnNumber(value, cursor); return; }
        Apply(value * Math.PI / 180);                 // gõ số = độ, ngược chiều kim đồng hồ
    }

    public override bool OnKeyword(string text)
    {
        if (!Selecting && _st == St.Angle && Is(text, "C", "COPY"))
        {
            _copy = !_copy;
            Say(_copy ? "Rotating a copy of the selected objects." : "Rotating the selected objects.");
            return true;
        }
        return false;
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (Selecting || _st != St.Angle) return;
        if (Geo.Dist(_base, cursor) > Geo.Eps)
            DrawGhosts(dc, vp, Ghosts(Geo.RotationAbout(_base, Geo.Angle(_base, cursor))));
        new LineEntity(_base, cursor).Draw(dc, vp, pen);
    }
}

// ======================= SCALE =======================
public class ScaleCommand : ObjectsCommand
{
    private enum St { Base, Factor }

    private St _st;
    private Point _base;
    private bool _copy;

    public override string Name => "SCALE";
    protected override string SelectPrompt => "SCALE Select objects:";

    public override Point? BasePoint
    {
        get
        {
            if (!Selecting && _st == St.Factor) return _base;
            return null;
        }
    }

    protected override void BeginActive(bool fromPickFirst)
    {
        _st = St.Base;
        Prompt = fromPickFirst ? "SCALE Specify base point:" : "Specify base point:";
    }

    private void Apply(double factor)
    {
        if (factor <= Geo.Eps)
        {
            Say("Requires a positive, non-zero scale factor.");
            return;
        }

        Matrix m = Geo.ScalingAbout(_base, factor);
        foreach (Entity e in Doc.Selection.ToList())
        {
            if (_copy)
            {
                Entity c = e.Clone();
                c.Transform(m);
                Doc.AddLike(c, e);
            }
            else e.Transform(m);
        }
        Done();
    }

    protected override void OnActivePoint(Point p)
    {
        if (_st == St.Base)
        {
            _base = p;
            _st = St.Factor;
            Prompt = "Specify scale factor or [Copy]:";
        }
        else Apply(Geo.Dist(_base, p));               // chọn điểm: hệ số = khoảng cách tới điểm gốc
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (Selecting || _st != St.Factor) { base.OnNumber(value, cursor); return; }
        Apply(value);
    }

    public override bool OnKeyword(string text)
    {
        if (!Selecting && _st == St.Factor && Is(text, "C", "COPY"))
        {
            _copy = !_copy;
            Say(_copy ? "Scaling a copy of the selected objects." : "Scaling the selected objects.");
            return true;
        }
        return false;
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (Selecting || _st != St.Factor) return;
        double f = Geo.Dist(_base, cursor);
        if (f > Geo.Eps) DrawGhosts(dc, vp, Ghosts(Geo.ScalingAbout(_base, f)));
        new LineEntity(_base, cursor).Draw(dc, vp, pen);
    }
}

// ======================= MIRROR =======================
public class MirrorCommand : ObjectsCommand
{
    private enum St { First, Second, EraseSource }

    private St _st;
    private Point _p1, _p2;

    public override string Name => "MIRROR";
    protected override string SelectPrompt => "MIRROR Select objects:";

    public override Point? BasePoint
    {
        get
        {
            if (!Selecting && _st == St.Second) return _p1;
            return null;
        }
    }

    protected override void BeginActive(bool fromPickFirst)
    {
        _st = St.First;
        Prompt = fromPickFirst ? "MIRROR Specify first point of mirror line:"
                               : "Specify first point of mirror line:";
    }

    private void Apply(bool eraseSource)
    {
        Matrix m = Geo.MirrorAcross(_p1, _p2);
        foreach (Entity e in Doc.Selection.ToList())
        {
            Entity c = e.Clone();
            c.Transform(m);
            Doc.AddLike(c, e);
            if (eraseSource) Doc.Remove(e);
        }
        Done();
    }

    protected override void OnActivePoint(Point p)
    {
        switch (_st)
        {
            case St.First:
                _p1 = p;
                _st = St.Second;
                Prompt = "Specify second point of mirror line:";
                break;

            case St.Second:
                if (Geo.Dist(_p1, p) < Geo.Eps)
                {
                    Say("The two points of the mirror line must be different.");
                    return;
                }
                _p2 = p;
                _st = St.EraseSource;
                Prompt = "Erase source objects? [Yes/No] <N>:";
                break;
        }
    }

    public override bool OnKeyword(string text)
    {
        if (Selecting || _st != St.EraseSource) return false;
        if (Is(text, "Y", "YES")) { Apply(true); return true; }
        if (Is(text, "N", "NO")) { Apply(false); return true; }
        return false;
    }

    protected override void OnEnterActive()
    {
        if (_st == St.EraseSource) Apply(false);
        else Finish();
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (Selecting) return;
        if (_st == St.Second && Geo.Dist(_p1, cursor) > Geo.Eps)
        {
            DrawGhosts(dc, vp, Ghosts(Geo.MirrorAcross(_p1, cursor)));
            new LineEntity(_p1, cursor).Draw(dc, vp, pen);
        }
        else if (_st == St.EraseSource)
        {
            DrawGhosts(dc, vp, Ghosts(Geo.MirrorAcross(_p1, _p2)));
            new LineEntity(_p1, _p2).Draw(dc, vp, pen);
        }
    }
}

// ======================= STRETCH =======================
public class StretchCommand : ObjectsCommand
{
    private enum St { Base, Second, Displacement }

    private St _st;
    private Point _base;
    private Rect? _box;          // khung chọn cuối cùng: chỉ các điểm trong khung này bị kéo

    public override string Name => "STRETCH";
    protected override string SelectPrompt => "STRETCH Select objects to stretch by crossing-window:";

    public override Point? BasePoint
    {
        get
        {
            if (!Selecting && _st == St.Second) return _base;
            return null;
        }
    }

    public override void OnSelectionBox(Rect box, bool crossing) => _box = box;

    protected override void BeginActive(bool fromPickFirst)
    {
        _st = St.Base;
        Prompt = fromPickFirst ? "STRETCH Specify base point or [Displacement]:"
                               : "Specify base point or [Displacement]:";
    }

    private void StretchOne(Entity e, Vector d)
    {
        if (_box is Rect b) e.Stretch(b, d);
        else e.Move(d);                      // chọn bằng click, không có khung: di chuyển nguyên đối tượng
    }

    private void Apply(Vector d)
    {
        if (d.Length > Geo.Eps)
            foreach (Entity e in Doc.Selection) StretchOne(e, d);
        Done();
    }

    protected override void OnActivePoint(Point p)
    {
        switch (_st)
        {
            case St.Base:
                _base = p;
                _st = St.Second;
                Prompt = "Specify second point or <use first point as displacement>:";
                break;
            case St.Second:
                Apply(p - _base);
                break;
            case St.Displacement:
                Apply(new Vector(p.X, p.Y));
                break;
        }
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (Selecting || _st != St.Second) { base.OnNumber(value, cursor); return; }
        Point? p = DirectDistance(_base, cursor, value);
        if (p != null) OnActivePoint(p.Value);
    }

    public override bool OnKeyword(string text)
    {
        if (!Selecting && _st == St.Base && Is(text, "D", "DISPLACEMENT"))
        {
            _st = St.Displacement;
            Prompt = "Specify displacement (x,y):";
            return true;
        }
        return false;
    }

    protected override void OnEnterActive()
    {
        if (_st == St.Second) Apply(new Vector(_base.X, _base.Y));
        else Finish();
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (Selecting || _st != St.Second) return;
        Vector d = cursor - _base;
        DrawGhosts(dc, vp, Ghosts(c => StretchOne(c, d)));
        new LineEntity(_base, cursor).Draw(dc, vp, pen);
    }
}
