using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TransLinguaWindows;

public static class ChatWindows
{
	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;

		public readonly PixelRect Pixels => new PixelRect(Left, Top, Right, Bottom);
	}

	private struct MonitorInfo
	{
		public int Size;

		public Rect Monitor;

		public Rect Work;

		public uint Flags;
	}

	private struct Point
	{
		public int X;

		public int Y;
	}

	private delegate bool EnumCallback(nint handle, nint parameter);

	public static volatile bool ExtraAppsEnabled;

	[DllImport("user32.dll")]
	public static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool IsWindow(nint handle);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint handle);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(nint handle);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);

	[DllImport("user32.dll")]
	private static extern bool EnumChildWindows(nint handle, EnumCallback callback, nint parameter);

	[DllImport("user32.dll")]
	private static extern bool GetWindowRect(nint handle, out Rect bounds);

	[DllImport("dwmapi.dll")]
	private static extern int DwmGetWindowAttribute(nint handle, int attribute, out Rect value, int size);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint handle, int attribute, ref int value, int size);

	[DllImport("user32.dll")]
	private static extern nint MonitorFromWindow(nint handle, uint flags);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

	[DllImport("user32.dll")]
	private static extern uint GetDpiForWindow(nint handle);

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out Point point);

	[DllImport("user32.dll")]
	private static extern nint WindowFromPoint(Point point);

	[DllImport("user32.dll")]
	private static extern nint GetAncestor(nint handle, uint flags);

	[DllImport("user32.dll")]
	private static extern nint GetWindowLongPtrW(nint handle, int index);

	[DllImport("user32.dll")]
	private static extern nint SetWindowLongPtrW(nint handle, int index, nint value);

	[DllImport("user32.dll")]
	private static extern bool SetWindowPos(nint handle, nint after, int x, int y, int width, int height, uint flags);

	public static string? AppId(string processName)
	{
		switch (processName.ToLowerInvariant())
		{
		case "zalo":
			return "zalo";
		case "whatsapp":
		case "whatsapp.root":
			return "whatsapp";
		case "telegram":
			if (!ExtraAppsEnabled)
			{
				return null;
			}
			return "telegram";
		case "messenger":
			if (!ExtraAppsEnabled)
			{
				return null;
			}
			return "messenger";
		default:
			return null;
		}
	}

	public static string LabelFor(string appId)
	{
		return appId switch
		{
			"zalo" => "Zalo", 
			"telegram" => "Telegram", 
			"messenger" => "Messenger", 
			_ => "WhatsApp", 
		};
	}

	private static string? ProcessName(uint processId)
	{
		try
		{
			using Process process = Process.GetProcessById((int)processId);
			return process.ProcessName;
		}
		catch
		{
			return null;
		}
	}

	public static bool BelongsToThisApp(nint handle)
	{
		GetWindowThreadProcessId(handle, out var processId);
		return processId == Environment.ProcessId;
	}

	public static object WindowMetadata(nint handle)
	{
		GetWindowThreadProcessId(handle, out var processId);
		TryBounds(handle, out var bounds);
		MonitorInfo info = new MonitorInfo
		{
			Size = Marshal.SizeOf<MonitorInfo>()
		};
		bool monitorInfo = GetMonitorInfo(MonitorFromWindow(handle, 2u), ref info);
		string text = ProcessName(processId);
		nint num = handle;
		ChatWindowInfo info2;
		return new
		{
			handle = ((IntPtr)num).ToInt64(),
			window = IsWindow(handle),
			visible = IsWindowVisible(handle),
			iconic = IsIconic(handle),
			pid = processId,
			processName = text,
			appId = ((text == null) ? null : AppId(text)),
			bounds = bounds,
			dpi = GetDpiForWindow(handle),
			monitorOk = monitorInfo,
			workArea = info.Work.Pixels,
			recognized = TryGet(handle, out info2)
		};
	}

	public static bool TryGet(nint handle, out ChatWindowInfo? info, ChatWindowInfo? previous = null)
	{
		info = null;
		if (handle == IntPtr.Zero || !IsWindow(handle) || !IsWindowVisible(handle) || IsIconic(handle))
		{
			return false;
		}
		GetWindowThreadProcessId(handle, out var processId);
		uint chatPid = processId;
		string id;
		if ((object)previous != null && previous.Handle == handle && previous.WindowProcessId == processId && previous.ChatProcessId == processId && (ExtraAppsEnabled || previous.AppId == "zalo" || previous.AppId == "whatsapp"))
		{
			id = previous.AppId;
		}
		else
		{
			string text = ProcessName(processId);
			id = ((text == null) ? null : AppId(text));
			if (id == null && text == "ApplicationFrameHost")
			{
				EnumChildWindows(handle, delegate(nint child, nint _)
				{
					GetWindowThreadProcessId(child, out var processId2);
					string text2 = ProcessName(processId2);
					string text3 = ((text2 == null) ? null : AppId(text2));
					if (text3 == null)
					{
						return true;
					}
					id = text3;
					chatPid = processId2;
					return false;
				}, IntPtr.Zero);
			}
		}
		if (id == null || !TryBounds(handle, out var bounds))
		{
			return false;
		}
		double num = Math.Clamp((double)GetDpiForWindow(handle) / 96.0, 0.75, 4.0);
		if ((double)bounds.Width / num < 550.0 || (double)bounds.Height / num < 350.0)
		{
			return false;
		}
		MonitorInfo info2 = new MonitorInfo
		{
			Size = Marshal.SizeOf<MonitorInfo>()
		};
		if (!GetMonitorInfo(MonitorFromWindow(handle, 2u), ref info2))
		{
			return false;
		}
		info = new ChatWindowInfo(handle, processId, chatPid, id, LabelFor(id), bounds, info2.Work.Pixels, num);
		return true;
	}

	public static bool IsCurrent(ChatWindowInfo chat)
	{
		if (TryGet(chat.Handle, out ChatWindowInfo info) && info.WindowProcessId == chat.WindowProcessId && info.ChatProcessId == chat.ChatProcessId)
		{
			return info.AppId == chat.AppId;
		}
		return false;
	}

	public static bool IsRegionUnobscured(ChatWindowInfo chat, PixelRect region)
	{
		if (!IsCurrent(chat) || !ConversationPolicy.Contains(chat.Bounds, region))
		{
			return false;
		}
		for (int i = 1; i <= 3; i++)
		{
			for (int j = 1; j <= 3; j++)
			{
				if (GetAncestor(WindowFromPoint(new Point
				{
					X = region.Left + region.Width * j / 4,
					Y = region.Top + region.Height * i / 4
				}), 2u) != chat.Handle)
				{
					return false;
				}
			}
		}
		return true;
	}

	public static object RegionMetadata(PixelRect region)
	{
		Point point = new Point
		{
			X = region.Left + region.Width / 2,
			Y = region.Top + region.Height / 2
		};
		nint ancestor = GetAncestor(WindowFromPoint(point), 2u);
		GetWindowThreadProcessId(ancestor, out var processId);
		int x = point.X;
		int y = point.Y;
		nint num = ancestor;
		return new
		{
			centerX = x,
			centerY = y,
			root = ((IntPtr)num).ToInt64(),
			pid = processId,
			processName = ProcessName(processId)
		};
	}

	public static bool TryBounds(nint handle, out PixelRect bounds)
	{
		if (DwmGetWindowAttribute(handle, 9, out var value, Marshal.SizeOf<Rect>()) != 0 && !GetWindowRect(handle, out value))
		{
			bounds = default(PixelRect);
			return false;
		}
		bounds = value.Pixels;
		if (bounds.Width > 0)
		{
			return bounds.Height > 0;
		}
		return false;
	}

	public static void FitWindow(Window window, double preferredMinWidth, double preferredMinHeight)
	{
		nint handle = new WindowInteropHelper(window).Handle;
		MonitorInfo info = new MonitorInfo
		{
			Size = Marshal.SizeOf<MonitorInfo>()
		};
		if (GetMonitorInfo(MonitorFromWindow(handle, 2u), ref info) && GetWindowRect(handle, out var bounds))
		{
			double num = Math.Clamp((double)GetDpiForWindow(handle) / 96.0, 0.75, 4.0);
			window.MinWidth = Math.Min(preferredMinWidth, Math.Max(260.0, (double)info.Work.Pixels.Width / num - 16.0));
			window.MinHeight = Math.Min(preferredMinHeight, Math.Max(260.0, (double)info.Work.Pixels.Height / num - 16.0));
			Place(handle, CompanionPlacement.Clamp(bounds.Pixels, info.Work.Pixels));
		}
	}

	public static (int X, int Y) Cursor()
	{
		GetCursorPos(out var point);
		return (X: point.X, Y: point.Y);
	}

	public static void MakeNonActivating(nint handle)
	{
		long num = ((IntPtr)GetWindowLongPtrW(handle, -20)).ToInt64();
		SetWindowLongPtrW(handle, -20, new IntPtr(num | 0x8000000 | 0x80));
	}

	public static void DarkTitleBar(Window window)
	{
		int value = 1;
		DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref value, 4);
	}

	public static bool HasNonActivatingStyle(nint handle)
	{
		return (((IntPtr)GetWindowLongPtrW(handle, -20)).ToInt64() & 0x8000000) != 0;
	}

	public static void Place(nint handle, PixelRect rect)
	{
		SetWindowPos(handle, IntPtr.Zero, rect.Left, rect.Top, rect.Width, rect.Height, 20u);
	}
}
