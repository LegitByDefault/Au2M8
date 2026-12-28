using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Au2M8;

public sealed class RegionSelectionWindow : Window
{
    private readonly Canvas _canvas;
    private readonly Rectangle _selection;
    private readonly TextBlock _instructions;
    private Point _start;
    private bool _dragging;
    private double _dpiX = 1;
    private double _dpiY = 1;

    public int RegionX { get; private set; }
    public int RegionY { get; private set; }
    public int RegionWidth { get; private set; }
    public int RegionHeight { get; private set; }

    public RegionSelectionWindow()
    {
        Title = "Select screen region";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(82, 8, 24, 36));
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        Cursor = Cursors.Cross;

        _canvas = new Canvas { Background = Brushes.Transparent, Focusable = true };
        _selection = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromRgb(99, 194, 255)),
            StrokeThickness = 2,
            Fill = new SolidColorBrush(Color.FromArgb(45, 35, 155, 235)),
            Visibility = Visibility.Collapsed
        };
        _instructions = new TextBlock
        {
            Text = "Drag to select the screen area    •    Esc to cancel",
            Foreground = Brushes.White,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Padding = new Thickness(18, 12, 18, 12),
            Background = new SolidColorBrush(Color.FromArgb(205, 12, 35, 52))
        };
        Canvas.SetLeft(_instructions, 24);
        Canvas.SetTop(_instructions, 24);
        _canvas.Children.Add(_selection);
        _canvas.Children.Add(_instructions);
        Content = _canvas;

        Loaded += (_, _) =>
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            _dpiX = dpi.DpiScaleX;
            _dpiY = dpi.DpiScaleY;
            _canvas.Focus();
        };
        _canvas.MouseLeftButtonDown += OnMouseDown;
        _canvas.MouseMove += OnMouseMove;
        _canvas.MouseLeftButtonUp += OnMouseUp;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
            }
        };
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _start = e.GetPosition(_canvas);
        _dragging = true;
        _selection.Visibility = Visibility.Visible;
        UpdateSelection(_start, _start);
        _canvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging) UpdateSelection(_start, e.GetPosition(_canvas));
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _canvas.ReleaseMouseCapture();
        var end = e.GetPosition(_canvas);
        var left = Math.Min(_start.X, end.X);
        var top = Math.Min(_start.Y, end.Y);
        var right = Math.Max(_start.X, end.X);
        var bottom = Math.Max(_start.Y, end.Y);
        RegionX = Math.Max(0, (int)Math.Floor(left * _dpiX));
        RegionY = Math.Max(0, (int)Math.Floor(top * _dpiY));
        RegionWidth = (int)Math.Ceiling((right - left) * _dpiX);
        RegionHeight = (int)Math.Ceiling((bottom - top) * _dpiY);

        var screenWidth = Native.GetSystemMetrics(0);
        var screenHeight = Native.GetSystemMetrics(1);
        RegionWidth = Math.Min(RegionWidth, screenWidth - RegionX);
        RegionHeight = Math.Min(RegionHeight, screenHeight - RegionY);
        if (RegionWidth < 8 || RegionHeight < 8)
        {
            MessageBox.Show(this, "Drag a larger area (at least 8 × 8 pixels).", "Region too small",
                MessageBoxButton.OK, MessageBoxImage.Information);
            _selection.Visibility = Visibility.Collapsed;
            return;
        }

        DialogResult = true;
        Close();
        e.Handled = true;
    }

    private void UpdateSelection(Point a, Point b)
    {
        var left = Math.Min(a.X, b.X);
        var top = Math.Min(a.Y, b.Y);
        Canvas.SetLeft(_selection, left);
        Canvas.SetTop(_selection, top);
        _selection.Width = Math.Abs(b.X - a.X);
        _selection.Height = Math.Abs(b.Y - a.Y);
    }

    private static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int index);
    }
}
