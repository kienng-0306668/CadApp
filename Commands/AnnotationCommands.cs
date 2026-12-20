using System.Windows;
using System.Windows.Media;
using CadApp.Model;
using CadApp.Rendering;

namespace CadApp.Commands;

// ======================= TEXT =======================
public class TextCommand : CadCommand
{
    private enum St { Start, Height, Rotation, Content }

    private static double _lastHeight = 2.5;

    private St _st;
    private Point _at;
    private double _height;
    private double _rotation;

    public override string Name => "TEXT";
    public override bool WantsText => _st == St.Content;

    public override Point? BasePoint
    {
        get
        {
            if (_st == St.Height || _st == St.Rotation) return _at;
            return null;
        }
    }

    protected override void OnBegin() => Prompt = "TEXT Specify start point of text:";

    private void GoHeight()
    {
        _st = St.Height;
        Prompt = $"Specify height <{_lastHeight:0.####}>:";
    }

    private void SetHeight(double h)
    {
        if (h <= Geo.Eps)
        {
            Say("Requires a positive, non-zero height.");
            return;
        }
        _height = h;
        _lastHeight = h;
        _st = St.Rotation;
        Prompt = "Specify rotation angle of text <0>:";
    }

    private void SetRotation(double radians)
    {
        _rotation = radians;
        _st = St.Content;
        Prompt = "Enter text:";
    }

    public override void OnPoint(Point p)
    {
        switch (_st)
        {
            case St.Start:
                _at = p;
                GoHeight();
                break;
            case St.Height:
                SetHeight(Geo.Dist(_at, p));          // chọn điểm: chiều cao = khoảng cách
                break;
            case St.Rotation:
                SetRotation(Geo.Angle(_at, p));       // chọn điểm: hướng từ điểm chèn
                break;
        }
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (_st == St.Height) SetHeight(value);
        else if (_st == St.Rotation) SetRotation(value * Math.PI / 180);
        else base.OnNumber(value, cursor);
    }

    public override void OnEnter()
    {
        switch (_st)
        {
            case St.Height: SetHeight(_lastHeight); break;     // Enter = dùng giá trị mặc định
            case St.Rotation: SetRotation(0); break;
            default: Finish(); break;
        }
    }

    public override void OnText(string text)
    {
        if (text.Length > 0) Doc.Add(new TextEntity(_at, text, _height, _rotation));
        Finish();
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (_st == St.Height || _st == St.Rotation)
            new LineEntity(_at, cursor).Draw(dc, vp, pen);
    }
}

// ======================= DIMENSION =======================
public class DimensionCommand : CadCommand
{
    private enum St { First, Second, Location }

    private St _st;
    private Point _p1, _p2;
    private bool _aligned;

    public override string Name => "DIMENSION";

    public override Point? BasePoint
    {
        get
        {
            if (_st == St.Second) return _p1;
            return null;
        }
    }

    protected override void OnBegin() => Prompt = "DIMENSION Specify first extension line origin:";

    public override void OnPoint(Point p)
    {
        switch (_st)
        {
            case St.First:
                _p1 = p;
                _st = St.Second;
                Prompt = "Specify second extension line origin:";
                break;

            case St.Second:
                if (Geo.Dist(_p1, p) < Geo.Eps)
                {
                    Say("The two points must be different.");
                    return;
                }
                _p2 = p;
                _st = St.Location;
                Prompt = "Specify dimension line location or [Aligned]:";
                break;

            case St.Location:
                Doc.Add(DimensionEntity.Create(_p1, _p2, p, _aligned));
                Finish();
                break;
        }
    }

    public override bool OnKeyword(string text)
    {
        if (_st == St.Location && Is(text, "A", "ALIGNED"))
        {
            _aligned = true;
            Say("Aligned dimension: the dimension line is parallel to the measured points.");
            return true;
        }
        return false;
    }

    public override void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen)
    {
        if (_st == St.Second)
            new LineEntity(_p1, cursor).Draw(dc, vp, pen);
        else if (_st == St.Location)
            DimensionEntity.Create(_p1, _p2, cursor, _aligned).Draw(dc, vp, pen);
    }
}
