using System.ComponentModel;
using System.Windows;
using CadApp.Model;

namespace CadApp;

/// <summary>Cửa sổ quản lý layer: thêm, xóa, đổi tên, màu, ẩn/hiện, khóa, đặt layer hiện hành.</summary>
public partial class LayerWindow : Window
{
    private readonly CadDocument _doc;

    /// <summary>Báo cho cửa sổ chính vẽ lại và cập nhật Ribbon khi có thay đổi.</summary>
    public event Action? Changed;

    public LayerWindow(CadDocument doc)
    {
        InitializeComponent();
        _doc = doc;
        LayerGrid.ItemsSource = doc.Layers;
        foreach (Layer l in doc.Layers) l.PropertyChanged += OnLayerChanged;
        Closed += (_, _) =>
        {
            foreach (Layer l in _doc.Layers) l.PropertyChanged -= OnLayerChanged;
        };
    }

    private void OnLayerChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke();

    private void New_Click(object sender, RoutedEventArgs e)
    {
        int i = 1;
        string name;
        do name = $"Layer{i++}"; while (_doc.Layers.Any(l => l.Name == name));

        var layer = new Layer(name, Palette.Standard[_doc.Layers.Count % Palette.Standard.Length].Color);
        layer.PropertyChanged += OnLayerChanged;
        _doc.Layers.Add(layer);
        LayerGrid.SelectedItem = layer;
        Changed?.Invoke();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (LayerGrid.SelectedItem is not Layer layer) return;

        if (layer.Name == "0")
            MessageBox.Show(this, "Layer 0 cannot be deleted.", Title);
        else if (ReferenceEquals(layer, _doc.CurrentLayer))
            MessageBox.Show(this, "The current layer cannot be deleted.", Title);
        else if (_doc.Entities.Any(x => ReferenceEquals(x.Layer, layer)))
            MessageBox.Show(this, "This layer contains objects and cannot be deleted.", Title);
        else
        {
            layer.PropertyChanged -= OnLayerChanged;
            _doc.Layers.Remove(layer);
            Changed?.Invoke();
        }
    }

    private void SetCurrent_Click(object sender, RoutedEventArgs e)
    {
        if (LayerGrid.SelectedItem is not Layer layer) return;
        _doc.SetCurrentLayer(layer);
        Changed?.Invoke();
    }
}
