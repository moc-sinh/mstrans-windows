using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TransLinguaWindows;

public sealed class QuickResultWindow : PassiveWindow
{
	public const double PanelWidth = 388.0;

	public const double MinAnchoredWidth = 300.0;

	private const byte TranslucentAlpha = 196;

	private readonly Border _root;

	private readonly Brush _translucent;

	private readonly Brush _solid;

	private ChatWindowInfo? _placeChat;

	private (int X, int Y) _placeCursor;

	private PixelRect? _placeAnchor;

	private readonly TextBlock _heading = new TextBlock
	{
		FontWeight = FontWeights.SemiBold,
		FontSize = 13.5
	};

	private readonly TextBlock _meta = new TextBlock
	{
		FontSize = 10.5,
		Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
	};

	private readonly TextBlock _text = new TextBlock
	{
		FontSize = 14.5,
		LineHeight = 21.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 11.0, 0.0, 10.0)
	};

	private readonly TextBlock _note = new TextBlock
	{
		FontSize = 11.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
		Visibility = Visibility.Collapsed
	};

	private Button? _check;

	// When there is no translation (error, nothing selected, cancelled) the explanation is the content,
	// so it is shown at reading size instead of the small muted status line.
	private readonly TextBlock _message = new TextBlock
	{
		FontSize = 13.5,
		LineHeight = 20.0,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 10.0, 0.0, 10.0),
		Visibility = Visibility.Collapsed
	};

	private readonly Button _settings;

	private readonly TextBlock _status = new TextBlock
	{
		FontSize = 10.5,
		TextWrapping = TextWrapping.Wrap,
		Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
	};

	private readonly Button _copy;

	private readonly Button _apply;

	private readonly Button _edit;

	private readonly Button _retry;

	private readonly Button _cancel;

	private readonly ScrollViewer _scroll;

	private readonly ProgressBar _progress;

	private readonly WrapPanel _actions;

	public Action? CheckMeaning { get; set; }

	public Action? OpenSettings { get; set; }

	public QuickResultWindow(Action copy, Action apply, Action edit, Action retry, Action cancel, Action dismiss)
	{
		base.Title = "Bản dịch nhanh";
		base.Width = 388.0;
		base.Height = 196.0;
		base.AllowsTransparency = true;
		base.Background = Brushes.Transparent;
		Color color = (FindResource("FloatingBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(32, 34, 38);
		_solid = new SolidColorBrush(Color.FromArgb(byte.MaxValue, color.R, color.G, color.B));
		_translucent = new SolidColorBrush(Color.FromArgb(196, color.R, color.G, color.B));
		_solid.Freeze();
		_translucent.Freeze();
		Border border = new Border
		{
			Background = _translucent,
			BorderBrush = (Brush)FindResource("FloatingLineBrush"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(14.0),
			Padding = new Thickness(14.0, 12.0, 14.0, 12.0)
		};
		Grid grid = new Grid
		{
			RowDefinitions = 
			{
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = new GridLength(1.0, GridUnitType.Star)
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				},
				new RowDefinition
				{
					Height = GridLength.Auto
				}
			}
		};
		Grid grid2 = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition(),
				new ColumnDefinition
				{
					Width = GridLength.Auto
				},
				new ColumnDefinition
				{
					Width = GridLength.Auto
				}
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Children = { (UIElement)_heading }
		};
		_meta.Foreground = (Brush)FindResource("MutedBrush");
		stackPanel.Children.Add(_meta);
		grid2.Children.Add(stackPanel);
		Button button = MakeButton("×", dismiss, accent: false, quiet: true);
		button.Width = 32.0;
		button.Height = 32.0;
		button.Padding = new Thickness(0.0);
		button.ToolTip = "Ẩn bản dịch";
		AutomationProperties.SetName(button, "Ẩn bản dịch nhanh");
		Grid.SetColumn(button, 2);
		grid2.Children.Add(button);
		_edit = MakeButton("✎ Sửa", edit, accent: false, quiet: true);
		_edit.FontSize = 11.5;
		_edit.MinHeight = 26.0;
		_edit.Height = 26.0;
		_edit.Padding = new Thickness(8.0, 0.0, 8.0, 0.0);
		_edit.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		_edit.VerticalAlignment = VerticalAlignment.Top;
		_edit.ToolTip = "Mở để sửa bản dịch";
		AutomationProperties.SetName(_edit, "Mở để sửa");
		Grid.SetColumn(_edit, 1);
		grid2.Children.Add(_edit);
		grid.Children.Add(grid2);
		_progress = new ProgressBar
		{
			Height = 3.0,
			IsIndeterminate = true,
			Foreground = (Brush)FindResource("AccentBrush"),
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0),
			Visibility = Visibility.Collapsed
		};
		Grid.SetRow(_progress, 1);
		grid.Children.Add(_progress);
		_scroll = new ScrollViewer
		{
			Content = _text,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(_scroll, 2);
		grid.Children.Add(_scroll);
		_message.Foreground = (Brush)FindResource("InkBrush");
		Grid.SetRow(_message, 2);
		grid.Children.Add(_message);
		_actions = new WrapPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		_apply = MakeButton("Thay vào ô chat", apply, accent: true);
		_copy = MakeButton("Sao chép", copy, accent: true);
		_retry = MakeButton("Thử lại", retry, accent: true);
		_cancel = MakeButton("Hủy", cancel);
		_check = MakeButton("Kiểm tra nghĩa", delegate
		{
			CheckMeaning?.Invoke();
		});
		_check.Visibility = Visibility.Collapsed;
		_settings = MakeButton("Mở cài đặt", delegate
		{
			OpenSettings?.Invoke();
		}, accent: true);
		_settings.Visibility = Visibility.Collapsed;
		AutomationProperties.SetName(_settings, "Mở cài đặt MSTrans để sửa kết nối AI");
		_check.ToolTip = "Dịch ngược bản dịch và báo chỗ lệch số, ngày, giá, cam kết (gọi AI 1 lần).";
		Button[] array = new Button[6] { _apply, _copy, _check, _settings, _retry, _cancel };
		foreach (Button button2 in array)
		{
			button2.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
			_actions.Children.Add(button2);
		}
		Grid.SetRow(_actions, 3);
		grid.Children.Add(_actions);
		_status.Foreground = (Brush)FindResource("MutedBrush");
		StackPanel element = new StackPanel
		{
			Children = 
			{
				(UIElement)_note,
				(UIElement)_status
			}
		};
		Grid.SetRow(element, 4);
		grid.Children.Add(element);
		border.Child = grid;
		border.MouseEnter += delegate
		{
			border.Background = _solid;
		};
		border.MouseLeave += delegate
		{
			border.Background = _translucent;
		};
		_root = border;
		base.Content = border;
	}

	private static bool CopiedStatus(string? status)
	{
		return status?.Contains("Đã sao chép", StringComparison.Ordinal) ?? false;
	}

	public void SetState(string target, string text, string status, bool busy, bool canEdit = true, bool canApply = false, string contextLabel = "", bool showRetry = false, bool outgoing = false)
	{
		string name = LanguageCatalog.Find(target).Name;
		_heading.Text = (outgoing ? ("Ô soạn → " + name) : ("Tin đến → " + name));
		_meta.Text = contextLabel;
		_meta.Visibility = (string.IsNullOrWhiteSpace(contextLabel) ? Visibility.Collapsed : Visibility.Visible);
		_text.Text = text;
		bool notice = !busy && string.IsNullOrWhiteSpace(text) && !string.IsNullOrWhiteSpace(status);
		_message.Text = notice ? status : "";
		_message.Visibility = notice ? Visibility.Visible : Visibility.Collapsed;
		_status.Text = notice ? "" : status;
		_status.Visibility = string.IsNullOrWhiteSpace(_status.Text) ? Visibility.Collapsed : Visibility.Visible;
		_settings.Visibility = Visibility.Collapsed;
		_note.Text = "";
		_note.Visibility = Visibility.Collapsed;
		if (_check != null)
		{
			_check.Visibility = Visibility.Collapsed;
			_check.IsEnabled = true;
		}
		_progress.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible);
		_scroll.Visibility = ((busy || string.IsNullOrWhiteSpace(text)) ? Visibility.Collapsed : Visibility.Visible);
		_apply.IsEnabled = true;
		_apply.Visibility = ((!(!busy && canApply) || string.IsNullOrWhiteSpace(text)) ? Visibility.Collapsed : Visibility.Visible);
		_copy.Visibility = ((busy || string.IsNullOrWhiteSpace(text) || CopiedStatus(status)) ? Visibility.Collapsed : Visibility.Visible);
		_edit.Visibility = ((!(!busy && canEdit) || string.IsNullOrWhiteSpace(text)) ? Visibility.Collapsed : Visibility.Visible);
		_retry.Visibility = ((!(!busy && showRetry)) ? Visibility.Collapsed : Visibility.Visible);
		_cancel.Visibility = ((!busy) ? Visibility.Collapsed : Visibility.Visible);
		_copy.Style = (canApply ? ((Style)FindResource(typeof(Button))) : ((Style)FindResource("AccentButton")));
		_actions.Visibility = ((!_actions.Children.OfType<Button>().Any((Button x) => x.Visibility == Visibility.Visible)) ? Visibility.Collapsed : Visibility.Visible);
		_scroll.ScrollToTop();
		Relayout(growOnly: false);
	}

	public void SetPartial(string text, string status)
	{
		_text.Text = text;
		_message.Visibility = Visibility.Collapsed;
		_status.Text = status;
		_status.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
		bool flag = !string.IsNullOrWhiteSpace(text);
		_scroll.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			Relayout(growOnly: true);
			_scroll.ScrollToEnd();
		}
	}

	public void SetCheckAvailable(bool visible, bool busy = false)
	{
		if (_check != null)
		{
			_check.Visibility = ((!visible) ? Visibility.Collapsed : Visibility.Visible);
			_check.IsEnabled = !busy;
			_check.Content = (busy ? "Đang kiểm tra…" : "Kiểm tra nghĩa");
			UpdateActions();
			Relayout(growOnly: false);
		}
	}

	public void SetNote(string? note, bool warning)
	{
		if (string.IsNullOrWhiteSpace(note))
		{
			_note.Text = "";
			_note.Visibility = Visibility.Collapsed;
		}
		else
		{
			_note.Text = note;
			_note.Foreground = (warning ? new SolidColorBrush(Color.FromRgb(232, 150, 60)) : ((Brush)FindResource("MutedBrush")));
			_note.Visibility = Visibility.Visible;
		}
		Relayout(growOnly: false);
	}

	public void SetStatus(string status)
	{
		_status.Text = status;
		_status.Visibility = string.IsNullOrWhiteSpace(status) ? Visibility.Collapsed : Visibility.Visible;
		if (CopiedStatus(status) && _copy.Visibility == Visibility.Visible)
		{
			_copy.Visibility = Visibility.Collapsed;
			UpdateActions();
			Relayout(growOnly: false);
		}
	}

	public void ShowSettingsAction()
	{
		_settings.Visibility = Visibility.Visible;
		_retry.Visibility = Visibility.Collapsed;
		UpdateActions();
		Relayout(growOnly: false);
	}

	private void UpdateActions()
	{
		_actions.Visibility = ((!_actions.Children.OfType<Button>().Any((Button x) => x.Visibility == Visibility.Visible)) ? Visibility.Collapsed : Visibility.Visible);
	}

	public void SetApplyBusy(bool busy, string status = "")
	{
		_apply.IsEnabled = !busy;
		if (!string.IsNullOrWhiteSpace(status))
		{
			_status.Text = status;
		}
	}

	public void SetApplyStatus(string status, bool keepAvailable)
	{
		_status.Text = status;
		_apply.IsEnabled = true;
		if (!keepAvailable)
		{
			_apply.Visibility = Visibility.Collapsed;
		}
	}

	public void ShowAt(ChatWindowInfo chat, (int X, int Y) cursor, PixelRect? anchor = null)
	{
		_placeChat = chat;
		_placeCursor = cursor;
		_placeAnchor = PopupLayout199Patch.Resolve(chat, cursor, anchor);
		if (!base.IsVisible)
		{
			Show();
		}
		Relayout(growOnly: false);
	}

	private void Relayout(bool growOnly)
	{
		PopupLayout199Patch.Layout(this, _root, _placeChat, _placeCursor, _placeAnchor, growOnly);
	}
}
