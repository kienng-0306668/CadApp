using System.Windows;

namespace CadApp.Rendering;

/// <summary>
/// Chuyển đổi giữa tọa độ thế giới (đơn vị bản vẽ, trục Y hướng lên)
/// và tọa độ màn hình (pixel, trục Y hướng xuống).
/// </summary>
public class Viewport
{
    public const double MinScale = 0.0001;
    public const double MaxScale = 1_000_000;

    /// <summary>Số pixel trên mỗi đơn vị bản vẽ.</summary>
    public double Scale { get; private set; } = 5;

    /// <summary>Vị trí màn hình (pixel) của gốc tọa độ thế giới (0,0).</summary>
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }

    public Point WorldToScreen(Point w) =>
        new(OffsetX + w.X * Scale, OffsetY - w.Y * Scale);

    public Point ScreenToWorld(Point s) =>
        new((s.X - OffsetX) / Scale, (OffsetY - s.Y) / Scale);

    /// <summary>Kéo bản vẽ theo độ dịch chuyển của chuột (pixel).</summary>
    public void Pan(double dxScreen, double dyScreen)
    {
        OffsetX += dxScreen;
        OffsetY += dyScreen;
    }

    /// <summary>Phóng to/thu nhỏ sao cho điểm dưới con trỏ đứng yên.</summary>
    public void ZoomAt(Point screenPoint, double factor)
    {
        Point world = ScreenToWorld(screenPoint);
        Scale = Math.Clamp(Scale * factor, MinScale, MaxScale);
        OffsetX = screenPoint.X - world.X * Scale;
        OffsetY = screenPoint.Y + world.Y * Scale;
    }

    /// <summary>
    /// Viewport mới có cùng zoom nhưng dịch bản vẽ đi một vector (đơn vị thế giới).
    /// Dùng để vẽ "bóng" đối tượng khi Move mà không sửa dữ liệu thật.
    /// </summary>
    public Viewport Shifted(Vector worldDelta)
    {
        var v = new Viewport { Scale = Scale };
        v.OffsetX = OffsetX + worldDelta.X * Scale;
        v.OffsetY = OffsetY - worldDelta.Y * Scale;
        return v;
    }

    /// <summary>Đặt lại: gốc tọa độ ở giữa màn hình.</summary>
    public void Reset(double screenWidth, double screenHeight, double scale = 5)
    {
        Scale = scale;
        OffsetX = screenWidth / 2;
        OffsetY = screenHeight / 2;
    }
}
