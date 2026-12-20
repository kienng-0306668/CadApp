using System.Globalization;
using System.Windows;
using System.Windows.Media;
using CadApp.Model;
using CadApp.Rendering;

namespace CadApp.Commands;

/// <summary>
/// Điều phối lệnh đang chạy, vùng chọn và Snap: nhận click/kéo chuột, phím và chuỗi gõ từ command line,
/// phân tích tọa độ (x,y  @x,y  @d&lt;góc), áp dụng Ortho/Snap và vẽ hình xem trước.
/// </summary>
public class CadCommandManager
{
    private const double PickTolerancePixels = 5;
    private const double SnapTolerancePixels = 10;

    private static readonly Brush GripBrush = FrozenBrush(Color.FromRgb(30, 110, 220));
    private static readonly Pen GripPen = FrozenPen(Color.FromRgb(160, 200, 255), 1);
    private static readonly Pen SnapPen = FrozenPen(Color.FromRgb(255, 215, 0), 1.6);

    private readonly CadDocument _doc;
    private CadCommand? _active;
    private string? _lastName;
    private string _lastPrompt = "";
    private Point _cursor;
    private SnapPoint? _snap;

    public bool OrthoOn { get; set; }
    public bool SnapOn { get; set; }
    public bool IsActive => _active != null;

    /// <summary>True khi lệnh cần nhận nguyên văn chuỗi gõ (ví dụ nội dung chữ, có cả dấu cách).</summary>
    public bool WantsRawText => _active?.WantsText == true;

    public Action<string>? Log { get; set; }
    public Action? Redraw { get; set; }
    /// <summary>Gọi khi prompt đổi; null nghĩa là không còn lệnh nào chạy.</summary>
    public Action<string?>? PromptChanged { get; set; }
    /// <summary>Số đơn vị bản vẽ trên mỗi pixel (để đổi sai số pick từ pixel sang đơn vị bản vẽ).</summary>
    public Func<double>? PixelToWorld { get; set; }
    /// <summary>Mở cửa sổ Layer Properties.</summary>
    public Action? ShowLayers { get; set; }

    private static readonly Dictionary<string, Func<CadCommand>> Factories = new()
    {
        ["LINE"] = () => new LineCommand(),
        ["PLINE"] = () => new PolylineCommand(),
        ["RECTANGLE"] = () => new RectangleCommand(),
        ["CIRCLE"] = () => new CircleCommand(),
        ["ARC"] = () => new ArcCommand(),
        ["SELECT"] = () => new SelectCommand(),
        ["ERASE"] = () => new EraseCommand(),
        ["MOVE"] = () => new MoveCommand(),
        ["COPY"] = () => new CopyCommand(),
        ["ROTATE"] = () => new RotateCommand(),
        ["SCALE"] = () => new ScaleCommand(),
        ["MIRROR"] = () => new MirrorCommand(),
        ["STRETCH"] = () => new StretchCommand(),
        ["TRIM"] = () => new TrimExtendCommand(false),
        ["EXTEND"] = () => new TrimExtendCommand(true),
        ["FILLET"] = () => new FilletCommand(),
        ["TEXT"] = () => new TextCommand(),
        ["DIMENSION"] = () => new DimensionCommand(),
        ["LAYMCUR"] = () => new LayerMakeCurrentCommand(),
        ["LAYMCH"] = () => new LayerMatchCommand(),
    };

    private static readonly Dictionary<string, string> Aliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["L"] = "LINE", ["LINE"] = "LINE",
            ["PL"] = "PLINE", ["PLINE"] = "PLINE", ["POLYLINE"] = "PLINE",
            ["REC"] = "RECTANGLE", ["RECTANG"] = "RECTANGLE", ["RECTANGLE"] = "RECTANGLE",
            ["C"] = "CIRCLE", ["CIRCLE"] = "CIRCLE",
            ["A"] = "ARC", ["ARC"] = "ARC",
            ["SELECT"] = "SELECT",
            ["E"] = "ERASE", ["ERASE"] = "ERASE",
            ["M"] = "MOVE", ["MOVE"] = "MOVE",
            ["CO"] = "COPY", ["CP"] = "COPY", ["COPY"] = "COPY",
            ["RO"] = "ROTATE", ["ROTATE"] = "ROTATE",
            ["SC"] = "SCALE", ["SCALE"] = "SCALE",
            ["MI"] = "MIRROR", ["MIRROR"] = "MIRROR",
            ["S"] = "STRETCH", ["STRETCH"] = "STRETCH",
            ["TR"] = "TRIM", ["TRIM"] = "TRIM",
            ["EX"] = "EXTEND", ["EXTEND"] = "EXTEND",
            ["F"] = "FILLET", ["FILLET"] = "FILLET",
            ["T"] = "TEXT", ["DT"] = "TEXT", ["TEXT"] = "TEXT",
            ["DIM"] = "DIMENSION", ["DIMENSION"] = "DIMENSION",
            ["LA"] = "LAYER", ["LAYER"] = "LAYER",
            ["LAYMCUR"] = "LAYMCUR", ["LAYMCH"] = "LAYMCH",
        };

    public CadCommandManager(CadDocument doc) => _doc = doc;

    private double PixelSize => PixelToWorld?.Invoke() ?? 1;
    private double PickTolerance => PixelSize * PickTolerancePixels;

    // ---------- Khởi chạy lệnh ----------

    /// <summary>Chạy lệnh theo tên hoặc bí danh (từ Ribbon hoặc command line).</summary>
    public void Execute(string text)
    {
        string input = text.Trim();
        if (!Aliases.TryGetValue(input, out string? name))
        {
            Log?.Invoke($"Unknown command \"{input}\". Press F1 for help.");
            return;
        }

        if (name == "LAYER")
        {
            ShowLayers?.Invoke();
            return;
        }
        Start(name);
    }

    private void Start(string name)
    {
        if (_active != null)
        {
            _active.OnCancel();     // Polyline đang vẽ dở sẽ được giữ lại
            _active = null;
        }

        CadCommand cmd = Factories[name]();
        cmd.Messages = m => Log?.Invoke(m);
        _active = cmd;
        _lastName = name;
        _lastPrompt = "";
        cmd.Begin(_doc);
        AfterStep();
    }

    // ---------- Chuột ----------

    /// <summary>Click chuột trái. Khi chưa có lệnh hoặc lệnh đang hỏi "Select objects" thì đây là thao tác chọn.</summary>
    public void Click(Point world, bool shift)
    {
        if (_active == null)
        {
            PickAt(world, shift, inCommand: false);
            Redraw?.Invoke();
            return;
        }

        if (_active.IsSelectingObjects)
        {
            PickAt(world, shift, inCommand: true);
            AfterStep();
            return;
        }

        _active.OnPick(world, ResolvePoint(world), shift, PickTolerance);
        AfterStep();
    }

    /// <summary>
    /// Kéo chuột trái: từ trái sang phải = Window (chỉ chọn đối tượng nằm trọn trong khung),
    /// từ phải sang trái = Crossing (chọn cả đối tượng chạm khung).
    /// </summary>
    public void Drag(Point from, Point to, bool shift)
    {
        bool inCommand = _active != null;
        if (inCommand && !_active!.IsSelectingObjects) return;

        bool crossing = to.X < from.X;
        var rect = new Rect(from, to);

        List<Entity> hits = _doc.Entities
            .Where(e => e.Layer.Visible && !e.Layer.Locked &&
                        (rect.Contains(e.Bounds()) || (crossing && e.IntersectsRect(rect))))
            .ToList();

        ApplySelection(hits, shift, inCommand);
        if (inCommand)
        {
            _active!.OnSelectionBox(rect, crossing);
            AfterStep();
        }
        else Redraw?.Invoke();
    }

    public void Move(Point world)
    {
        bool takesPoints = _active != null && _active.UsesPoints;
        _snap = SnapOn && takesPoints ? FindSnap(world) : null;
        _cursor = _snap?.Location ?? (_active == null ? world : Constrain(world));
    }

    // ---------- Chọn đối tượng ----------

    private void PickAt(Point world, bool shift, bool inCommand)
    {
        Entity? hit = _doc.HitTest(world, PickTolerance, selectableOnly: true);

        if (hit == null)
        {
            if (!inCommand && !shift) _doc.Selection.Clear();   // click vào chỗ trống: bỏ chọn
            return;
        }
        ApplySelection(new[] { hit }, shift, inCommand);
    }

    private void ApplySelection(IReadOnlyCollection<Entity> hits, bool shift, bool inCommand)
    {
        int changed = 0;
        foreach (Entity e in hits)
        {
            if (shift) { if (_doc.Selection.Remove(e)) changed++; }
            else if (_doc.Selection.Add(e)) changed++;
        }

        if (!inCommand || hits.Count == 0) return;

        int total = _doc.Selection.Count;
        if (shift) Log?.Invoke($"{changed} removed, {total} total");
        else Log?.Invoke(total == changed ? $"{changed} found" : $"{changed} found, {total} total");
    }

    /// <summary>Ctrl+A: chọn mọi đối tượng đang hiển thị và không bị khóa.</summary>
    public void SelectAll()
    {
        if (_active != null && !_active.IsSelectingObjects) return;
        foreach (Entity e in _doc.Entities)
            if (e.Layer.Visible && !e.Layer.Locked) _doc.Selection.Add(e);
        Redraw?.Invoke();
    }

    // ---------- Phím ----------

    /// <summary>Enter, Space hoặc chuột phải.</summary>
    public void Enter()
    {
        if (_active != null)
        {
            _active.OnEnter();
            AfterStep();
        }
        else if (_lastName != null)
        {
            Start(_lastName);            // lặp lại lệnh trước, như AutoCAD
        }
    }

    /// <summary>Esc: hủy lệnh đang chạy và bỏ chọn.</summary>
    public void Cancel()
    {
        if (_active != null)
        {
            _active.OnCancel();
            AfterStep();
        }
        _doc.Selection.Clear();
        Redraw?.Invoke();
    }

    /// <summary>Chuỗi gõ vào command line rồi Enter.</summary>
    public void HandleText(string text)
    {
        if (_active == null)
        {
            Execute(text);
            return;
        }

        if (_active.WantsText)
        {
            _active.OnText(text);
        }
        else if (TryParsePoint(text, _active.BasePoint, out Point p))
        {
            _active.OnPoint(p);
        }
        else if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
        {
            _active.OnNumber(v, _cursor);
        }
        else if (!_active.OnKeyword(text))
        {
            Log?.Invoke("Requires a point or option keyword.");
        }
        AfterStep();
    }

    // ---------- Xem trước ----------

    public void DrawPreview(DrawingContext dc, Viewport vp)
    {
        if (_active != null)
        {
            _active.DrawPreview(dc, vp, _cursor, Entity.PenFor(_doc.PreviewColor));
            if (_snap is SnapPoint sp && _active.UsesPoints) DrawSnapMarker(dc, vp, sp);
            return;
        }

        // Không có lệnh nào chạy: hiện grip (ô vuông xanh) trên đối tượng đang chọn.
        foreach (Entity e in _doc.Selection)
            foreach (Point g in e.GripPoints())
            {
                Point s = vp.WorldToScreen(g);
                dc.DrawRectangle(GripBrush, GripPen, new Rect(s.X - 3, s.Y - 3, 6, 6));
            }
    }

    private static void DrawSnapMarker(DrawingContext dc, Viewport vp, SnapPoint sp)
    {
        Point s = vp.WorldToScreen(sp.Location);
        const double h = 6;

        switch (sp.Kind)
        {
            case SnapKind.Endpoint:
                dc.DrawRectangle(null, SnapPen, new Rect(s.X - h, s.Y - h, 2 * h, 2 * h));
                break;
            case SnapKind.Midpoint:
                DrawPolygon(dc, new Point(s.X, s.Y - h), new Point(s.X - h, s.Y + h), new Point(s.X + h, s.Y + h));
                break;
            case SnapKind.Center:
                dc.DrawEllipse(null, SnapPen, s, h, h);
                break;
            case SnapKind.Quadrant:
                DrawPolygon(dc, new Point(s.X, s.Y - h), new Point(s.X + h, s.Y), new Point(s.X, s.Y + h), new Point(s.X - h, s.Y));
                break;
            case SnapKind.Intersection:
                dc.DrawLine(SnapPen, new Point(s.X - h, s.Y - h), new Point(s.X + h, s.Y + h));
                dc.DrawLine(SnapPen, new Point(s.X - h, s.Y + h), new Point(s.X + h, s.Y - h));
                break;
        }
    }

    private static void DrawPolygon(DrawingContext dc, params Point[] pts)
    {
        var sg = new StreamGeometry();
        using (StreamGeometryContext c = sg.Open())
        {
            c.BeginFigure(pts[0], false, true);
            c.PolyLineTo(pts.Skip(1).ToList(), true, false);
        }
        sg.Freeze();
        dc.DrawGeometry(null, SnapPen, sg);
    }

    // ---------- Snap ----------

    /// <summary>Điểm bắt dính gần con trỏ nhất (Endpoint, Midpoint, Center, Quadrant, Intersection).</summary>
    private SnapPoint? FindSnap(Point world)
    {
        double tol = PixelSize * SnapTolerancePixels;

        var near = _doc.Entities.Where(e =>
        {
            if (!e.Layer.Visible) return false;
            Rect r = e.Bounds();
            r.Inflate(tol, tol);
            return r.Contains(world);
        }).ToList();
        if (near.Count == 0) return null;

        var cands = new List<SnapPoint>();
        foreach (Entity e in near)
            foreach (SnapPoint sp in e.SnapPoints())
                if (Geo.Dist(sp.Location, world) <= tol) cands.Add(sp);

        if (near.Count <= 60)
        {
            for (int i = 0; i < near.Count; i++)
                for (int j = i + 1; j < near.Count; j++)
                    foreach (Prim a in near[i].Prims())
                        foreach (Prim b in near[j].Prims())
                            foreach (Point p in Intersect.Points(a, b))
                                if (Geo.Dist(p, world) <= tol)
                                    cands.Add(new SnapPoint(p, SnapKind.Intersection));
        }

        if (cands.Count == 0) return null;
        return cands.OrderBy(c => Geo.Dist(c.Location, world)).ThenBy(c => (int)c.Kind).First();
    }

    /// <summary>Điểm dùng cho lệnh: Snap nếu có, ngược lại Ortho.</summary>
    private Point ResolvePoint(Point world)
    {
        if (SnapOn && _active != null && _active.UsesPoints)
        {
            SnapPoint? s = FindSnap(world);
            if (s != null) return s.Value.Location;
        }
        return Constrain(world);
    }

    // ---------- Nội bộ ----------

    private void AfterStep()
    {
        if (_active != null && _active.IsFinished)
        {
            _active = null;
            _snap = null;
            _lastPrompt = "";
            PromptChanged?.Invoke(null);
        }
        else if (_active != null && _active.Prompt != _lastPrompt)
        {
            _lastPrompt = _active.Prompt;
            Log?.Invoke(_lastPrompt);
            PromptChanged?.Invoke(_lastPrompt);
        }
        Redraw?.Invoke();
    }

    /// <summary>Ortho: ép điểm nằm ngang hoặc đứng so với điểm gốc.</summary>
    private Point Constrain(Point p)
    {
        if (!OrthoOn || _active?.BasePoint is not Point b) return p;
        return Math.Abs(p.X - b.X) >= Math.Abs(p.Y - b.Y) ? new Point(p.X, b.Y) : new Point(b.X, p.Y);
    }

    /// <summary>Hỗ trợ "x,y"  "@x,y"  "@khoảng cách&lt;góc"  "khoảng cách&lt;góc".</summary>
    private static bool TryParsePoint(string text, Point? basePoint, out Point result)
    {
        result = default;
        bool relative = text.StartsWith('@');
        string t = relative ? text[1..] : text;
        Point origin = relative ? basePoint ?? new Point(0, 0) : new Point(0, 0);

        static bool Num(string s, out double v) =>
            double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        if (t.Contains('<'))
        {
            string[] parts = t.Split('<');
            if (parts.Length == 2 && Num(parts[0], out double d) && Num(parts[1], out double deg))
            {
                double rad = deg * Math.PI / 180;
                result = new Point(origin.X + d * Math.Cos(rad), origin.Y + d * Math.Sin(rad));
                return true;
            }
        }
        else if (t.Contains(','))
        {
            string[] parts = t.Split(',');
            if (parts.Length == 2 && Num(parts[0], out double x) && Num(parts[1], out double y))
            {
                result = new Point(origin.X + x, origin.Y + y);
                return true;
            }
        }
        return false;
    }

    private static Brush FrozenBrush(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen FrozenPen(Color c, double thickness)
    {
        var p = new Pen(FrozenBrush(c), thickness);
        p.Freeze();
        return p;
    }
}
