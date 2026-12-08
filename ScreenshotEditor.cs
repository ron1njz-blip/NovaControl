using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using InkCanvas = System.Windows.Controls.InkCanvas;
using Button = System.Windows.Controls.Button;
namespace NovaControl;

// Non-destructive ink is rendered into a new bitmap only when the user applies the edit.
public sealed class ScreenshotEditor : Window
{
    private readonly InkCanvas canvas;
    private readonly Stack<Stroke> undone = new();
    private readonly int width, height;
    public BitmapSource? Result { get; private set; }
    public ScreenshotEditor(BitmapSource image)
    {
        width = image.PixelWidth; height = image.PixelHeight;
        Title = "Редактор скриншота"; Width = 1000; Height = 700; MinWidth = 640; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(11, 9, 17)); Foreground = Brushes.White;
        var root = new DockPanel { Margin = new Thickness(12) }; Content = root;
        var tools = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(tools, Dock.Top); root.Children.Add(tools);
        void Add(string text, Action action) { var button = new Button { Content = text, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 6, 4) }; button.Click += (_, _) => action(); tools.Children.Add(button); }
        canvas = new InkCanvas { Width = width, Height = height, Background = new ImageBrush(image) { Stretch = Stretch.Fill }, EditingMode = InkCanvasEditingMode.Ink };
        canvas.DefaultDrawingAttributes = new DrawingAttributes { Color = Colors.Red, Width = 5, Height = 5, FitToCurve = true };
        canvas.StrokeCollected += (_, _) => undone.Clear();
        Add("Перо", () => { canvas.EditingMode = InkCanvasEditingMode.Ink; canvas.DefaultDrawingAttributes = new DrawingAttributes { Color = Colors.Red, Width = 5, Height = 5, FitToCurve = true }; });
        Add("Маркер", () => { canvas.EditingMode = InkCanvasEditingMode.Ink; canvas.DefaultDrawingAttributes = new DrawingAttributes { Color = Colors.Yellow, Width = 20, Height = 20, IsHighlighter = true }; });
        Add("Отменить", () => { if (canvas.Strokes.Count > 0) { var stroke = canvas.Strokes[canvas.Strokes.Count - 1]; canvas.Strokes.Remove(stroke); undone.Push(stroke); } });
        Add("Повторить", () => { if (undone.TryPop(out var stroke)) canvas.Strokes.Add(stroke); });
        Add("Применить", () => { try { var output = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); output.Render(canvas); output.Freeze(); Result = output; DialogResult = true; } catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Ошибка редактора"); } });
        Add("Отмена", () => { DialogResult = false; });
        root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = canvas });
    }
}
