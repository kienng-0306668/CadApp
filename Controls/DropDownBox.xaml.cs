using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace CadApp.Controls;

public class ChoiceItem
{
    public string Text { get; set; } = "";
    public Brush? Swatch { get; set; }
    public object? Value { get; set; }
}

/// <summary>Ô chọn dạng danh sách thả xuống, giao diện tối để hợp với Ribbon.</summary>
public partial class DropDownBox : UserControl
{
    /// <summary>Gọi ngay trước khi mở danh sách để chủ sở hữu nạp lại các mục.</summary>
    public event Action? Opening;
    public event Action<ChoiceItem>? Chosen;

    public DropDownBox()
    {
        InitializeComponent();
    }

    public void SetItems(IEnumerable<ChoiceItem> items) => ItemList.ItemsSource = items.ToList();

    public void SetDisplay(string text, Brush? swatch)
    {
        LabelText.Text = text;
        SwatchRect.Fill = swatch;
        SwatchRect.Visibility = swatch == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Box_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Opening?.Invoke();
        Pop.IsOpen = true;
        e.Handled = true;
    }

    private void ItemList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source) return;
        if (ItemsControl.ContainerFromElement(ItemList, source) is ListBoxItem container &&
            container.DataContext is ChoiceItem item)
        {
            Pop.IsOpen = false;
            Chosen?.Invoke(item);
        }
    }
}
