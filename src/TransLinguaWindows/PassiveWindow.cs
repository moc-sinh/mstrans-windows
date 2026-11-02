using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace TransLinguaWindows;

public class PassiveWindow : Window
{
	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

	public PassiveWindow()
	{
		base.WindowStyle = WindowStyle.None;
		base.ResizeMode = ResizeMode.NoResize;
		base.ShowActivated = false;
		base.ShowInTaskbar = false;
		base.Topmost = true;
		base.Background = (Brush)FindResource("FloatingBrush");
		base.Foreground = (Brush)FindResource("InkBrush");
		base.SourceInitialized += delegate
		{
			nint handle = new WindowInteropHelper(this).Handle;
			ChatWindows.MakeNonActivating(handle);
			CaptureExclusion.Apply(this);
			int value = 2;
			DwmSetWindowAttribute(handle, 33, ref value, 4);
			HwndSource.FromHwnd(handle)?.AddHook(delegate(nint h, int m, nint w, nint l, ref bool handled)
			{
				if (m == 33)
				{
					handled = true;
					return new IntPtr(3);
				}
				return IntPtr.Zero;
			});
		};
	}

	protected Button MakeButton(string text, Action action, bool accent = false, bool quiet = false)
	{
		string text2 = (quiet ? "QuietButton" : (accent ? "AccentButton" : null));
		Button button = new Button();
		button.Content = text;
		button.Focusable = false;
		button.FontSize = 12.0;
		button.Padding = new Thickness(10.0, 5.0, 10.0, 5.0);
		button.MinHeight = 32.0;
		button.Style = ((text2 == null) ? ((Style)FindResource(typeof(Button))) : ((Style)FindResource(text2)));
		button.Click += delegate
		{
			action();
		};
		return button;
	}
}
