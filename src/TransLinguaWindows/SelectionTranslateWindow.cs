using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace TransLinguaWindows;

public sealed class SelectionTranslateWindow : PassiveWindow
{
	public const double KnownWidth = 154.0;

	public const double BarHeight = 40.0;

	private readonly Button _translate;

	private ChatTextCapture? _selection;

	private Action<ChatTextCapture>? _action;

	private Action? _gestureAction;

	public SelectionTranslateWindow(Action<ChatTextCapture> translate)
	{
		_action = translate;
		base.Title = "Dịch đoạn đã chọn";
		base.Width = 154.0;
		base.Height = 40.0;
		Border border = new Border
		{
			Background = (Brush)FindResource("FloatingBrush"),
			BorderBrush = (Brush)FindResource("FloatingLineBrush"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(3.0)
		};
		_translate = MakeButton("Dịch", Click, accent: true);
		_translate.MinHeight = 32.0;
		_translate.Padding = new Thickness(11.0, 5.0, 11.0, 5.0);
		_translate.HorizontalContentAlignment = HorizontalAlignment.Center;
		AutomationProperties.SetName(_translate, "Dịch đoạn đang chọn");
		border.Child = _translate;
		base.Content = border;
	}

	public void SetSelection(ChatTextCapture selection, AppSettings settings)
	{
		_selection = selection;
		_gestureAction = null;
		string name = LanguageCatalog.Find(selection.IsOutgoing ? settings.WriteTarget : settings.ReadTarget).Name;
		_translate.Content = new TextBlock
		{
			Text = "Dịch → " + name,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxWidth = 126.0
		};
		string text = (settings.SmartTranslateEnabled ? settings.SmartShortcut.Display : (selection.IsOutgoing ? settings.WriteShortcut.Display : settings.ReadShortcut.Display));
		_translate.ToolTip = (selection.IsOutgoing ? ("Ô soạn · dịch sang " + name + " · phím " + text) : ("Tin đang chọn · dịch sang " + name + " · phím " + text));
		AutomationProperties.SetHelpText(_translate, _translate.ToolTip?.ToString() ?? "");
	}

	private void Click()
	{
		if (_gestureAction != null)
		{
			_gestureAction();
		}
		else if ((object)_selection != null)
		{
			_action?.Invoke(_selection);
		}
	}

	// Gesture mode: the app chat exposes no selection over UI Automation (Zalo, WhatsApp),
	// so the chip only knows where the mouse selected; the text is taken with Ctrl+C on click.
	public void SetGesture(AppSettings settings, bool outgoing, Action onClick)
	{
		_selection = null;
		_gestureAction = onClick;
		string name = LanguageCatalog.Find(outgoing ? settings.WriteTarget : settings.ReadTarget).Name;
		_translate.Content = new TextBlock
		{
			Text = "Dịch → " + name,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			MaxWidth = 126.0
		};
		string key = settings.SmartTranslateEnabled ? settings.SmartShortcut.Display : (outgoing ? settings.WriteShortcut.Display : settings.ReadShortcut.Display);
		_translate.ToolTip = "Dịch đoạn vừa bôi đen sang " + name + " · phím " + key;
		AutomationProperties.SetHelpText(_translate, _translate.ToolTip?.ToString() ?? "");
	}

	public void ShowAt(ChatWindowInfo chat, PixelRect anchor)
	{
		if (!base.IsVisible)
		{
			Show();
		}
		PixelRect rect = CompanionPlacement.NearAnchor(chat, anchor, base.Width, base.Height);
		ChatWindows.Place(new WindowInteropHelper(this).Handle, rect);
	}

	public void ShowAt(ChatTextCapture selected)
	{
		if (!base.IsVisible)
		{
			Show();
		}
		PixelRect rect = CompanionPlacement.NearAnchor(selected.Chat, selected.Bounds, base.Width, base.Height);
		ChatWindows.Place(new WindowInteropHelper(this).Handle, rect);
	}
}
