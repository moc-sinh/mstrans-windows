using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TransLinguaWindows;

public sealed class ChatRegionWindow : Window
{
	private readonly PixelRect _area;

	private readonly Canvas _canvas = new Canvas();

	private readonly Rectangle _outline = new Rectangle
	{
		Stroke = Brushes.MediumSpringGreen,
		StrokeThickness = 2.0,
		IsHitTestVisible = false,
		Fill = new SolidColorBrush(Color.FromArgb(12, byte.MaxValue, byte.MaxValue, byte.MaxValue))
	};

	private Point? _start;

	public PixelRect? SelectedArea { get; private set; }

	public ChatRegionWindow(ChatWindowInfo chat)
	{
		_area = CompanionPlacement.VisibleArea(chat.Bounds, chat.WorkArea);
		base.Title = "MSTrans · Chọn vùng tin nhắn";
		base.Foreground = (Brush)FindResource("InkBrush");
		base.FontFamily = new FontFamily("Segoe UI");
		base.WindowStyle = WindowStyle.None;
		base.ResizeMode = ResizeMode.NoResize;
		base.AllowsTransparency = true;
		base.Background = new SolidColorBrush(Color.FromArgb(45, 0, 0, 0));
		base.Topmost = true;
		base.ShowInTaskbar = false;
		base.Cursor = Cursors.Cross;
		base.Width = (double)_area.Width / chat.Scale;
		base.Height = (double)_area.Height / chat.Scale;
		base.Content = _canvas;
		_canvas.Background = Brushes.Transparent;
		_canvas.Children.Add(_outline);
		Border element = new Border
		{
			Background = (Brush)FindResource("PageBrush"),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(15.0, 10.0, 15.0, 10.0),
			IsHitTestVisible = false,
			Child = new TextBlock
			{
				Text = "Kéo vùng chỉ chứa tin nhắn · bỏ phần liên hệ, tiêu đề và ô soạn · Esc để huỷ",
				FontSize = 13.0
			}
		};
		Canvas.SetLeft(element, 18.0);
		Canvas.SetTop(element, 15.0);
		_canvas.Children.Add(element);
		base.SourceInitialized += delegate
		{
			ChatWindows.Place(new WindowInteropHelper(this).Handle, _area);
		};
		_canvas.MouseLeftButtonDown += delegate(object _, MouseButtonEventArgs e)
		{
			_start = e.GetPosition(_canvas);
			_canvas.CaptureMouse();
			Update(e.GetPosition(_canvas));
			e.Handled = true;
		};
		_canvas.MouseMove += delegate(object _, MouseEventArgs e)
		{
			Point? start = _start;
			if (start.HasValue)
			{
				Update(e.GetPosition(_canvas));
			}
		};
		_canvas.MouseLeftButtonUp += delegate(object _, MouseButtonEventArgs e)
		{
			Point? start = _start;
			if (start.HasValue)
			{
				Point valueOrDefault = start.GetValueOrDefault();
				Point position = e.GetPosition(_canvas);
				_canvas.ReleaseMouseCapture();
				Matrix matrix = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
				PixelRect pixelRect = new PixelRect(_area.Left + (int)Math.Round(Math.Min(valueOrDefault.X, position.X) * matrix.M11), _area.Top + (int)Math.Round(Math.Min(valueOrDefault.Y, position.Y) * matrix.M22), _area.Left + (int)Math.Round(Math.Max(valueOrDefault.X, position.X) * matrix.M11), _area.Top + (int)Math.Round(Math.Max(valueOrDefault.Y, position.Y) * matrix.M22));
				_start = null;
				if (pixelRect.Width >= 100 && pixelRect.Height >= 40 && ConversationPolicy.Contains(_area, pixelRect))
				{
					SelectedArea = pixelRect;
					base.DialogResult = true;
				}
			}
		};
		base.PreviewKeyDown += delegate(object _, KeyEventArgs e)
		{
			if (e.Key == Key.Escape)
			{
				base.DialogResult = false;
				e.Handled = true;
			}
		};
	}

	private void Update(Point end)
	{
		Point? start = _start;
		if (start.HasValue)
		{
			Point valueOrDefault = start.GetValueOrDefault();
			end.X = Math.Clamp(end.X, 0.0, _canvas.ActualWidth);
			end.Y = Math.Clamp(end.Y, 0.0, _canvas.ActualHeight);
			Canvas.SetLeft(_outline, Math.Min(valueOrDefault.X, end.X));
			Canvas.SetTop(_outline, Math.Min(valueOrDefault.Y, end.Y));
			_outline.Width = Math.Abs(end.X - valueOrDefault.X);
			_outline.Height = Math.Abs(end.Y - valueOrDefault.Y);
		}
	}
}
