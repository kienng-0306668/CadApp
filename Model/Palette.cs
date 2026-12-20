using System.Windows.Media;

namespace CadApp.Model;

public class NamedColor
{
    public string Name { get; }
    public Color Color { get; }
    public Brush Brush { get; }

    public NamedColor(string name, Color color)
    {
        Name = name;
        Color = color;
        var b = new SolidColorBrush(color);
        b.Freeze();
        Brush = b;
    }
}

/// <summary>Bảng màu, kiểu đường và độ dày nét chuẩn.</summary>
public static class Palette
{
    public static readonly NamedColor[] Standard =
    {
        new("Red", Color.FromRgb(255, 0, 0)),
        new("Yellow", Color.FromRgb(255, 255, 0)),
        new("Green", Color.FromRgb(0, 255, 0)),
        new("Cyan", Color.FromRgb(0, 255, 255)),
        new("Blue", Color.FromRgb(70, 110, 255)),
        new("Magenta", Color.FromRgb(255, 0, 255)),
        new("White", Color.FromRgb(255, 255, 255)),
    };

    public static readonly LineType[] LineTypes =
        { LineType.ByLayer, LineType.Continuous, LineType.Dashed, LineType.Center, LineType.Hidden };

    public static readonly double[] LineWeights = { 0.13, 0.25, 0.35, 0.50, 0.70, 1.00 };
}
