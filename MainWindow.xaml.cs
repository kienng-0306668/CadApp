using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CadApp.Commands;
using CadApp.Controls;
using CadApp.Model;

namespace CadApp;

public partial class MainWindow : Window
{
    private const int MaxHistoryLines = 3;
    private const string IdlePrompt = "Type a command";

    private readonly List<string> _history = new();
    private readonly CadDocument _doc = new();
    private readonly CadCommandManager _cmd;
    private LayerWindow? _layerWindow;

    public MainWindow()
    {
        InitializeComponent();

        _cmd = new CadCommandManager(_doc)
        {
            Log = Log,
            Redraw = () =>
            {
                CadCanvas.InvalidateVisual();
                RefreshRibbon();
            },
            PromptChanged = prompt => CommandPlaceholder.Text = prompt ?? IdlePrompt,
            PixelToWorld = () => 1 / CadCanvas.Viewport.Scale,
            ShowLayers = OpenLayerWindow,
            SnapOn = true,
        };

        CadCanvas.Document = _doc;
        CadCanvas.PreviewRenderer = (dc, vp) => _cmd.DrawPreview(dc, vp);

        CadCanvas.MouseWorldChanged += p =>
        {
            CoordText.Text = $"{p.X:F4}, {p.Y:F4}, 0.0000";
            _cmd.Move(p);
        };
        CadCanvas.WorldClicked += (p, shift) => _cmd.Click(p, shift);
        CadCanvas.WorldDragged += (a, b, shift) => _cmd.Drag(a, b, shift);
        CadCanvas.RightClicked += () => _cmd.Enter();

        WireDropDowns();

        CadCanvas.ShowGrid = GridToggle.IsChecked == true;
        RefreshRibbon();
        Log("<Grid off>");
    }

    // ---------- Ribbon & command line ----------

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag)
        {
            _cmd.Execute(tag);
            CadCanvas.Focus();
        }
    }

    private void CommandBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && _cmd.WantsRawText) return;    // nhập chữ: cho phép dấu cách
        if (e.Key != Key.Enter && e.Key != Key.Space) return;

        string text = CommandBox.Text.Trim();
        CommandBox.Clear();
        e.Handled = true;

        if (text.Length == 0) _cmd.Enter();
        else if (!TryWindowCommand(text)) _cmd.HandleText(text);
    }

    private void CommandBox_TextChanged(object sender, TextChangedEventArgs e) =>
        CommandPlaceholder.Visibility =
            CommandBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Lệnh điều khiển cửa sổ (không phải lệnh vẽ): chỉ nhận khi chưa có lệnh nào đang chạy.</summary>
    private bool TryWindowCommand(string text)
    {
        if (_cmd.IsActive) return false;

        switch (text.ToUpperInvariant())
        {
            case "GRID": SetGrid(GridToggle.IsChecked != true); return true;
            case "ORTHO": SetOrtho(OrthoToggle.IsChecked != true); return true;
            case "SNAP": SetSnap(SnapToggle.IsChecked != true); return true;
            case "RESET": CadCanvas.ResetView(); return true;
            default: return false;
        }
    }

    private void SetGrid(bool on)
    {
        GridToggle.IsChecked = on;
        CadCanvas.ShowGrid = on;
        Log(on ? "<Grid on>" : "<Grid off>");
    }

    private void SetOrtho(bool on)
    {
        OrthoToggle.IsChecked = on;
        _cmd.OrthoOn = on;
        Log(on ? "<Ortho on>" : "<Ortho off>");
    }

    private void SetSnap(bool on)
    {
        SnapToggle.IsChecked = on;
        _cmd.SnapOn = on;
        Log(on ? "<Object snap on>" : "<Object snap off>");
        CadCanvas.InvalidateVisual();
    }

    // ---------- Lịch sử lệnh mờ dần (giống AutoCAD) ----------

    private void Log(string message)
    {
        _history.Add(message);
        while (_history.Count > MaxHistoryLines) _history.RemoveAt(0);
        HistoryText.Text = string.Join(Environment.NewLine, _history);

        HistoryText.BeginAnimation(OpacityProperty, null);
        HistoryText.Opacity = 1;
        HistoryText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(2))
        {
            BeginTime = TimeSpan.FromSeconds(6)
        });
    }

    // ---------- Bàn phím: gõ ở bất kỳ đâu cũng vào ô lệnh (như AutoCAD) ----------

    private void Window_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;

        e.Handled = true;
        if (e.Text == " " && !_cmd.WantsRawText)
        {
            _cmd.Enter();                  // Space = Enter
            return;
        }
        CommandBox.Focus();
        CommandBox.Text += e.Text;
        CommandBox.CaretIndex = CommandBox.Text.Length;
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.F3:
                SetSnap(SnapToggle.IsChecked != true);
                e.Handled = true;
                break;

            case Key.F7:
                SetGrid(GridToggle.IsChecked != true);
                e.Handled = true;
                break;

            case Key.F8:
                SetOrtho(OrthoToggle.IsChecked != true);
                e.Handled = true;
                break;

            case Key.Escape:
                CommandBox.Clear();
                _cmd.Cancel();
                CadCanvas.Focus();
                e.Handled = true;
                break;

            case Key.Enter when Keyboard.FocusedElement is not TextBox:
                _cmd.Enter();
                e.Handled = true;
                break;

            // Delete: xóa các đối tượng đang chọn (noun-verb)
            case Key.Delete when !(Keyboard.FocusedElement is TextBox && CommandBox.Text.Length > 0):
                if (!_cmd.IsActive) _cmd.Execute("ERASE");
                e.Handled = true;
                break;

            // Ctrl+A: chọn tất cả
            case Key.A when Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox:
                _cmd.SelectAll();
                e.Handled = true;
                break;
        }
    }

    // ---------- Thanh trạng thái ----------

    private void GridToggle_Click(object sender, RoutedEventArgs e) =>
        SetGrid(GridToggle.IsChecked == true);

    private void OrthoToggle_Click(object sender, RoutedEventArgs e) =>
        SetOrtho(OrthoToggle.IsChecked == true);

    private void SnapToggle_Click(object sender, RoutedEventArgs e) =>
        SetSnap(SnapToggle.IsChecked == true);

    // ---------- Layer Properties ----------

    private void OpenLayerWindow()
    {
        if (_layerWindow != null)
        {
            _layerWindow.Activate();
            return;
        }

        _layerWindow = new LayerWindow(_doc) { Owner = this };
        _layerWindow.Changed += () =>
        {
            CadCanvas.InvalidateVisual();
            RefreshRibbon();
        };
        _layerWindow.Closed += (_, _) => _layerWindow = null;
        _layerWindow.Show();
    }

    // ---------- Ô Layer / Color / Linetype / Lineweight trên Ribbon ----------

    private static Brush Swatch(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void WireDropDowns()
    {
        // Layer: đổi layer của các đối tượng đang chọn, hoặc đặt layer hiện hành nếu chưa chọn gì.
        LayerDrop.Opening += () => LayerDrop.SetItems(_doc.Layers.Select(l => new ChoiceItem
        {
            Text = l.Name,
            Swatch = Swatch(l.Color),
            Value = l
        }));
        LayerDrop.Chosen += item =>
        {
            var layer = (Layer)item.Value!;
            if (_doc.Selection.Count > 0)
                foreach (Entity e in _doc.Selection) e.Layer = layer;
            else
                _doc.SetCurrentLayer(layer);
            AfterPropertyChange();
        };

        ColorDrop.Opening += () =>
        {
            var items = new List<ChoiceItem> { new() { Text = "ByLayer" } };
            items.AddRange(Palette.Standard.Select(n => new ChoiceItem { Text = n.Name, Swatch = n.Brush, Value = n.Color }));
            ColorDrop.SetItems(items);
        };
        ColorDrop.Chosen += item =>
        {
            Color? c = item.Value is Color col ? col : (Color?)null;
            if (_doc.Selection.Count > 0)
                foreach (Entity e in _doc.Selection) e.ColorOverride = c;
            else
                _doc.CurrentColor = c;
            AfterPropertyChange();
        };

        LineTypeDrop.Opening += () => LineTypeDrop.SetItems(
            Palette.LineTypes.Select(t => new ChoiceItem { Text = t.ToString(), Value = t }));
        LineTypeDrop.Chosen += item =>
        {
            var lt = item.Value is LineType t ? t : LineType.ByLayer;
            if (_doc.Selection.Count > 0)
                foreach (Entity e in _doc.Selection) e.LineType = lt;
            else
                _doc.CurrentLineType = lt;
            AfterPropertyChange();
        };

        LineWeightDrop.Opening += () =>
        {
            var items = new List<ChoiceItem> { new() { Text = "ByLayer" } };
            items.AddRange(Palette.LineWeights.Select(w => new ChoiceItem { Text = $"{w:0.00} mm", Value = w }));
            LineWeightDrop.SetItems(items);
        };
        LineWeightDrop.Chosen += item =>
        {
            double? w = item.Value is double d ? d : (double?)null;
            if (_doc.Selection.Count > 0)
                foreach (Entity e in _doc.Selection) e.LineWeight = w;
            else
                _doc.CurrentLineWeight = w;
            AfterPropertyChange();
        };
    }

    private void AfterPropertyChange()
    {
        CadCanvas.InvalidateVisual();
        RefreshRibbon();
    }

    private static string ColorName(Color? c) =>
        c == null ? "ByLayer" : Palette.Standard.FirstOrDefault(n => n.Color == c.Value)?.Name ?? "Custom";

    /// <summary>Cập nhật các ô trên Ribbon: hiện giá trị của đối tượng đang chọn, hoặc giá trị mặc định cho đối tượng mới.</summary>
    private void RefreshRibbon()
    {
        var sel = _doc.Selection;

        // Layer
        if (sel.Count == 0)
            LayerDrop.SetDisplay(_doc.CurrentLayer.Name, Swatch(_doc.CurrentLayer.Color));
        else
        {
            var layers = sel.Select(e => e.Layer).Distinct().ToList();
            if (layers.Count == 1) LayerDrop.SetDisplay(layers[0].Name, Swatch(layers[0].Color));
            else LayerDrop.SetDisplay("*VARIES*", null);
        }

        // Color
        if (sel.Count == 0)
            ColorDrop.SetDisplay(ColorName(_doc.CurrentColor), Swatch(_doc.PreviewColor));
        else
        {
            var colors = sel.Select(e => e.ColorOverride).Distinct().ToList();
            if (colors.Count == 1)
                ColorDrop.SetDisplay(ColorName(colors[0]), Swatch(colors[0] ?? sel.First().Layer.Color));
            else ColorDrop.SetDisplay("*VARIES*", null);
        }

        // Linetype
        if (sel.Count == 0)
            LineTypeDrop.SetDisplay(_doc.CurrentLineType.ToString(), null);
        else
        {
            var types = sel.Select(e => e.LineType).Distinct().ToList();
            LineTypeDrop.SetDisplay(types.Count == 1 ? types[0].ToString() : "*VARIES*", null);
        }

        // Lineweight
        if (sel.Count == 0)
            LineWeightDrop.SetDisplay(WeightName(_doc.CurrentLineWeight), null);
        else
        {
            var weights = sel.Select(e => e.LineWeight).Distinct().ToList();
            LineWeightDrop.SetDisplay(weights.Count == 1 ? WeightName(weights[0]) : "*VARIES*", null);
        }
    }

    private static string WeightName(double? w) => w == null ? "ByLayer" : $"{w.Value:0.00} mm";
}
