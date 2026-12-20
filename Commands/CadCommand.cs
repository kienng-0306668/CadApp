using System.Windows;
using System.Windows.Media;
using CadApp.Model;
using CadApp.Rendering;

namespace CadApp.Commands;

/// <summary>
/// Lớp cơ sở cho mọi lệnh. Mỗi lệnh là một máy trạng thái nhỏ:
/// nhận điểm / số / từ khóa và cập nhật Prompt cho bước kế tiếp.
/// </summary>
public abstract class CadCommand
{
    private CadDocument? _doc;
    protected CadDocument Doc => _doc!;

    public abstract string Name { get; }
    public string Prompt { get; protected set; } = "";
    public bool IsFinished { get; private set; }
    public Action<string>? Messages { get; set; }

    /// <summary>Điểm gần nhất đã chọn: làm gốc cho tọa độ tương đối, Ortho và nhập khoảng cách.</summary>
    public virtual Point? BasePoint => null;

    /// <summary>True khi lệnh đang ở bước "Select objects:" - click và kéo chuột sẽ chọn đối tượng.</summary>
    public virtual bool IsSelectingObjects => false;

    /// <summary>True nếu lệnh đang chờ một điểm (để bật Snap). Lệnh chỉ pick đối tượng trả false.</summary>
    public virtual bool UsesPoints => !IsSelectingObjects;

    /// <summary>True khi lệnh nhận nguyên văn chuỗi gõ vào (ví dụ nội dung chữ).</summary>
    public virtual bool WantsText => false;
    public virtual void OnText(string text) { }

    /// <summary>
    /// Click khi lệnh không ở bước chọn đối tượng. raw = điểm chuột, snapped = điểm đã áp Snap/Ortho.
    /// Mặc định coi là chọn điểm; Trim/Extend/Fillet ghi đè để pick đối tượng.
    /// </summary>
    public virtual void OnPick(Point raw, Point snapped, bool shift, double tolerance) => OnPoint(snapped);

    /// <summary>Gọi sau khi kéo khung chọn ở bước "Select objects" (Stretch cần khung này).</summary>
    public virtual void OnSelectionBox(Rect box, bool crossing) { }

    public void Begin(CadDocument doc)
    {
        _doc = doc;
        OnBegin();
    }

    protected abstract void OnBegin();

    /// <summary>Người dùng chọn một điểm (click hoặc gõ tọa độ). Điểm là tuyệt đối.</summary>
    public abstract void OnPoint(Point p);

    /// <summary>Người dùng gõ một số (bán kính, khoảng cách trực tiếp...). cursor = vị trí chuột hiện tại.</summary>
    public virtual void OnNumber(double value, Point cursor) =>
        Say("Requires a point or option keyword.");

    /// <summary>Trả true nếu text là từ khóa hợp lệ ở bước hiện tại.</summary>
    public virtual bool OnKeyword(string text) => false;

    public virtual void OnEnter() => Finish();
    public virtual void OnCancel() => Finish();

    /// <summary>Vẽ hình xem trước (rubber band) theo vị trí chuột.</summary>
    public virtual void DrawPreview(DrawingContext dc, Viewport vp, Point cursor, Pen pen) { }

    protected void Finish() => IsFinished = true;
    protected void Say(string message) => Messages?.Invoke(message);

    protected static bool Is(string text, params string[] options) =>
        options.Any(o => string.Equals(o, text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Nhập khoảng cách trực tiếp: đi theo hướng từ điểm gốc tới con trỏ.</summary>
    protected static Point? DirectDistance(Point from, Point cursor, double distance)
    {
        Vector v = cursor - from;
        if (v.Length < Geo.Eps) return null;
        v.Normalize();
        return from + v * distance;
    }
}
