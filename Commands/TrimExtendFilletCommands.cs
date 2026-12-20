using System.Windows;
using CadApp.Model;

namespace CadApp.Commands;

// ======================= TRIM / EXTEND =======================
/// <summary>
/// TRIM và EXTEND dùng chung một lớp: chọn cạnh (Enter = chọn tất cả), rồi click từng đối tượng.
/// Giữ Shift khi click để đổi qua thao tác ngược lại (Trim ⇄ Extend), như AutoCAD.
/// </summary>
public class TrimExtendCommand : CadCommand
{
    private enum St { Edges, Pick }

    private readonly bool _extend;
    private St _st;
    private bool _allEdges;
    private List<Entity> _edgeEntities = new();
    private List<Modify.EdgePrim> _edges = new();

    public TrimExtendCommand(bool extend) => _extend = extend;

    public override string Name => _extend ? "EXTEND" : "TRIM";
    public override bool IsSelectingObjects => _st == St.Edges && !IsFinished;
    public override bool UsesPoints => false;

    private string PickPrompt => _extend
        ? "Select object to extend or shift-select to trim:"
        : "Select object to trim or shift-select to extend:";

    protected override void OnBegin()
    {
        if (Doc.Selection.Count > 0)
        {
            LoadEdges();
            _st = St.Pick;
            Prompt = (_extend ? "EXTEND " : "TRIM ") + PickPrompt;
        }
        else
        {
            _st = St.Edges;
            Prompt = _extend ? "EXTEND Select boundary edges <select all>:"
                             : "TRIM Select cutting edges <select all>:";
        }
    }

    private void LoadEdges()
    {
        if (Doc.Selection.Count > 0)
        {
            _allEdges = false;
            _edgeEntities = Doc.Selection.ToList();
        }
        else
        {
            _allEdges = true;
        }
        Doc.Selection.Clear();
        RebuildEdges();
    }

    private void RebuildEdges()
    {
        IEnumerable<Entity> src = _allEdges
            ? Doc.Entities.Where(e => e.Layer.Visible)
            : _edgeEntities.Where(e => Doc.Entities.Contains(e));
        _edges = Modify.BuildEdges(src);
    }

    public override void OnPoint(Point p) { }

    public override void OnEnter()
    {
        if (_st == St.Edges)
        {
            LoadEdges();
            _st = St.Pick;
            Prompt = PickPrompt;
        }
        else Finish();
    }

    public override void OnPick(Point raw, Point snapped, bool shift, double tolerance)
    {
        if (_st != St.Pick) return;

        Entity? target = Doc.HitTest(raw, tolerance, selectableOnly: true);
        if (target == null) return;

        bool doExtend = _extend ^ shift;
        string? error = doExtend
            ? Modify.Extend(target, raw, _edges)
            : Modify.Trim(Doc, target, raw, _edges);

        if (error != null) Say(error);
        RebuildEdges();                       // hình học vừa đổi nên cạnh cắt phải tính lại
    }
}

// ======================= FILLET =======================
public class FilletCommand : CadCommand
{
    private enum St { First, Second, Radius }

    private static double _radius;           // nhớ giữa các lần chạy lệnh
    private static bool _trim = true;

    private St _st;
    private LineEntity? _first;
    private Point _firstClick;

    public override string Name => "FILLET";
    public override bool UsesPoints => false;

    protected override void OnBegin()
    {
        Say($"Current settings: Mode = {(_trim ? "TRIM" : "NO TRIM")}, Radius = {_radius:0.####}");
        Prompt = "FILLET Select first line or [Radius/Trim]:";
    }

    public override void OnPoint(Point p) { }

    public override void OnPick(Point raw, Point snapped, bool shift, double tolerance)
    {
        if (_st == St.Radius) return;

        Entity? hit = Doc.HitTest(raw, tolerance, selectableOnly: true);
        if (hit == null) return;
        if (hit is not LineEntity line)
        {
            Say("Fillet currently supports straight lines only.");
            return;
        }

        if (_st == St.First)
        {
            _first = line;
            _firstClick = raw;
            _st = St.Second;
            Prompt = "Select second line:";
            return;
        }

        string? error = Modify.FilletLines(Doc, _first!, _firstClick, line, raw, _radius, _trim);
        if (error != null)
        {
            Say(error);
            _first = null;
            _st = St.First;
            Prompt = "Select first line or [Radius/Trim]:";
        }
        else Finish();
    }

    public override bool OnKeyword(string text)
    {
        if (_st != St.First) return false;

        if (Is(text, "R", "RADIUS"))
        {
            _st = St.Radius;
            Prompt = $"Specify fillet radius <{_radius:0.####}>:";
            return true;
        }
        if (Is(text, "T", "TRIM"))
        {
            _trim = !_trim;
            Say($"Trim mode set to {(_trim ? "Trim" : "No trim")}.");
            return true;
        }
        return false;
    }

    public override void OnNumber(double value, Point cursor)
    {
        if (_st != St.Radius) { base.OnNumber(value, cursor); return; }
        if (value < 0)
        {
            Say("Requires a non-negative radius.");
            return;
        }
        _radius = value;
        _st = St.First;
        Prompt = "Select first line or [Radius/Trim]:";
    }

    public override void OnEnter()
    {
        if (_st == St.Radius)
        {
            _st = St.First;
            Prompt = "Select first line or [Radius/Trim]:";
        }
        else Finish();
    }
}
