using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace CadApp.Model;

public enum LineType { ByLayer, Continuous, Dashed, Center, Hidden }

public class Layer : INotifyPropertyChanged
{
    private string _name;
    private Color _color;
    private bool _visible = true;
    private bool _locked;
    private bool _isCurrent;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Layer(string name, Color color)
    {
        _name = name;
        _color = color;
    }

    public string Name { get => _name; set => Set(ref _name, value); }
    public Color Color { get => _color; set => Set(ref _color, value); }
    public bool Visible { get => _visible; set => Set(ref _visible, value); }
    public bool Locked { get => _locked; set => Set(ref _locked, value); }
    public bool IsCurrent { get => _isCurrent; set => Set(ref _isCurrent, value); }

    public LineType LineType { get; set; } = LineType.Continuous;
    public double LineWeight { get; set; } = 0.25;     // mm

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
