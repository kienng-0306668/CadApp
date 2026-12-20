using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;

namespace CadApp.Model;

/// <summary>Toàn bộ dữ liệu của một bản vẽ (không lưu file, mỗi lần chạy là bản vẽ mới).</summary>
public class CadDocument
{
    public ObservableCollection<Layer> Layers { get; } = new();
    public List<Entity> Entities { get; } = new();
    public Layer CurrentLayer { get; private set; }

    /// <summary>Tập đối tượng đang được chọn.</summary>
    public HashSet<Entity> Selection { get; } = new();

    // Thuộc tính mặc định cho đối tượng mới (null / ByLayer = theo layer).
    public Color? CurrentColor { get; set; }
    public LineType CurrentLineType { get; set; } = LineType.ByLayer;
    public double? CurrentLineWeight { get; set; }

    public CadDocument()
    {
        var zero = new Layer("0", Colors.White);
        Layers.Add(zero);
        CurrentLayer = zero;
        zero.IsCurrent = true;
    }

    /// <summary>Màu dùng để vẽ hình xem trước.</summary>
    public Color PreviewColor => CurrentColor ?? CurrentLayer.Color;

    public void SetCurrentLayer(Layer layer)
    {
        foreach (Layer l in Layers) l.IsCurrent = ReferenceEquals(l, layer);
        CurrentLayer = layer;
    }

    /// <summary>Thêm đối tượng mới với layer và thuộc tính hiện hành.</summary>
    public void Add(Entity e)
    {
        e.Layer = CurrentLayer;
        e.ColorOverride = CurrentColor;
        e.LineType = CurrentLineType;
        e.LineWeight = CurrentLineWeight;
        Entities.Add(e);
    }

    /// <summary>Thêm đối tượng và giữ layer, màu, kiểu đường của một đối tượng nguồn.</summary>
    public void AddLike(Entity e, Entity source)
    {
        e.Layer = source.Layer;
        e.ColorOverride = source.ColorOverride;
        e.LineType = source.LineType;
        e.LineWeight = source.LineWeight;
        Entities.Add(e);
    }

    public void Remove(Entity e)
    {
        Entities.Remove(e);
        Selection.Remove(e);
    }

    /// <summary>Xóa mọi đối tượng đang chọn.</summary>
    public void EraseSelection()
    {
        foreach (Entity e in Selection.ToList()) Entities.Remove(e);
        Selection.Clear();
    }

    /// <summary>Đối tượng trên cùng tại điểm p (bỏ qua layer ẩn; layer khóa nếu selectableOnly).</summary>
    public Entity? HitTest(Point p, double tol, bool selectableOnly = true) =>
        Entities.LastOrDefault(e => e.Layer.Visible && (!selectableOnly || !e.Layer.Locked) && e.HitTest(p, tol));
}
