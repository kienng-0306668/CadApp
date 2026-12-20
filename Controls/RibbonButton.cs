using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CadApp.Controls;

/// <summary>Nút Ribbon: icon vector + chữ. IsLarge = icon trên, chữ dưới.</summary>
public class RibbonButton : Button
{
    static RibbonButton()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(RibbonButton),
            new FrameworkPropertyMetadata(typeof(RibbonButton)));
    }

    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(RibbonButton));

    public static readonly DependencyProperty CaptionProperty =
        DependencyProperty.Register(nameof(Caption), typeof(string), typeof(RibbonButton));

    public static readonly DependencyProperty IsLargeProperty =
        DependencyProperty.Register(nameof(IsLarge), typeof(bool), typeof(RibbonButton));

    public Geometry? Icon { get => (Geometry?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public string? Caption { get => (string?)GetValue(CaptionProperty); set => SetValue(CaptionProperty, value); }
    public bool IsLarge { get => (bool)GetValue(IsLargeProperty); set => SetValue(IsLargeProperty, value); }
}
