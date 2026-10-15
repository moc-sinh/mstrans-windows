using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace TransLinguaWindows;

public sealed class SelectionTranslateService : IDisposable
{
	private struct LastInputInfo
	{
		public uint Size;

		public uint Time;
	}

	// Measured 2026-10-15: Zalo (Electron) exposes no TextPattern and WhatsApp (WinUI + WebView2)
	// exposes no chat content to UI Automation, so asking them for the selection only times out
	// (4 000+ uia.selection.timeout in real logs) and makes the chat app stutter.
	private static readonly HashSet<string> GestureApps = new HashSet<string>(StringComparer.Ordinal) { "zalo", "whatsapp" };

	private const int ProbeFailuresBeforeGesture = 3;

	private static readonly TimeSpan GestureChipLifetime = TimeSpan.FromSeconds(8.0);

	private readonly Func<AppSettings> _settings;

	private readonly Func<bool> _available;

	private readonly Action<ChatTextCapture> _translate;

	private readonly Action<ChatWindowInfo, PixelRect, bool> _translateGesture;

	private readonly DispatcherTimer _timer;

	private readonly DispatcherTimer _gestureTimer;

	private readonly SelectionTranslateWindow _button;

	private readonly Dictionary<string, int> _probeFailures = new Dictionary<string, int>(StringComparer.Ordinal);

	private readonly HashSet<string> _gestureApps = new HashSet<string>(GestureApps, StringComparer.Ordinal);

	private Task<ChatTextCapture?>? _probe;

	private ChatTextCapture? _selected;

	private ChatWindowInfo? _chat;

	private DateTime _lastSelectionSeen = DateTime.MinValue;

	private bool _disposed;

	private uint _lastProbeInput;

	private nint _lastProbeWindow;

	private uint _lastProbeTick;

	private bool _mouseDown;

	private (int X, int Y) _downAt;

	private nint _downWindow;

	private (int X, int Y) _lastUpAt;

	private uint _lastUpTick;

	private ChatWindowInfo? _gestureChat;

	private DateTime _gestureShownUtc;

	private nint _lastNonChat;

	private uint _lastNonChatTick;

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int key);

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInputInfo info);

	[DllImport("user32.dll")]
	private static extern uint GetDoubleClickTime();

	private static uint LastInputTime()
	{
		LastInputInfo info = new LastInputInfo
		{
			Size = (uint)Marshal.SizeOf<LastInputInfo>()
		};
		if (!GetLastInputInfo(ref info))
		{
			return 0u;
		}
		return info.Time;
	}

	public SelectionTranslateService(Func<AppSettings> settings, Func<bool> available, Action<ChatTextCapture> translate, Action<ChatWindowInfo, PixelRect, bool> translateGesture)
	{
		_settings = settings;
		_available = available;
		_translate = translate;
		_translateGesture = translateGesture;
		_button = new SelectionTranslateWindow(Click);
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(420.0)
		};
		_timer.Tick += Tick;
		_timer.Start();
		// Only reads mouse-button state and the cursor position: no UI Automation, negligible CPU.
		_gestureTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(35.0)
		};
		_gestureTimer.Tick += GestureTick;
		_gestureTimer.Start();
	}

	internal bool IsGestureApp(string appId)
	{
		return _gestureApps.Contains(appId);
	}

	private bool Enabled(out ChatWindowInfo? chat)
	{
		chat = null;
		AppSettings appSettings = _settings();
		if (_disposed || !appSettings.SelectionButtonEnabled || !appSettings.QuickTranslateEnabled || !_available())
		{
			return false;
		}
		nint foregroundWindow = ChatWindows.GetForegroundWindow();
		return ChatWindows.TryGet(foregroundWindow, out chat, _chat) && (object)chat != null;
	}

	private void GestureTick(object? sender, EventArgs args)
	{
		try
		{
			nint foreground = ChatWindows.GetForegroundWindow();
			if (foreground == _lastNonChat && (uint)Environment.TickCount - _lastNonChatTick < 1000)
			{
				return;
			}
			if (!Enabled(out ChatWindowInfo chat) || !IsGestureApp(chat.AppId))
			{
				if ((object)chat == null)
				{
					_lastNonChat = foreground;
					_lastNonChatTick = (uint)Environment.TickCount;
				}
				_mouseDown = false;
				if ((object)_gestureChat != null)
				{
					Hide();
				}
				return;
			}
			_chat = chat;
			if ((object)_gestureChat != null && (_gestureChat.Handle != chat.Handle || DateTime.UtcNow - _gestureShownUtc > GestureChipLifetime || (GetAsyncKeyState(27) & 0x8000) != 0))
			{
				Hide();
			}
			bool down = (GetAsyncKeyState(1) & 0x8000) != 0;
			(int X, int Y) cursor = ChatWindows.Cursor();
			if (down && !_mouseDown)
			{
				_mouseDown = true;
				_downAt = cursor;
				_downWindow = chat.Handle;
				if (_button.IsVisible && !_button.IsMouseOver)
				{
					Hide();
				}
				return;
			}
			if (down || !_mouseDown)
			{
				return;
			}
			_mouseDown = false;
			if (_button.IsMouseOver || _downWindow != chat.Handle)
			{
				return;
			}
			uint now = (uint)Environment.TickCount;
			int slop = Math.Max(4, (int)Math.Round(6.0 * chat.Scale));
			bool dragged = Math.Abs(cursor.X - _downAt.X) >= slop || Math.Abs(cursor.Y - _downAt.Y) >= slop;
			bool doubleClick = now - _lastUpTick <= GetDoubleClickTime() && Math.Abs(cursor.X - _lastUpAt.X) <= slop && Math.Abs(cursor.Y - _lastUpAt.Y) <= slop;
			_lastUpAt = cursor;
			_lastUpTick = now;
			if ((dragged || doubleClick) && InMessageArea(chat, _downAt))
			{
				ShowGesture(chat, _downAt, cursor);
			}
		}
		catch (Exception error)
		{
			_mouseDown = false;
			DiagnosticLog.Error("selection.gesture.failed", error);
		}
	}

	// Skip the conversation list (left) and title bar (top); a selection starting low in the window is the compose box.
	private static bool InMessageArea(ChatWindowInfo chat, (int X, int Y) point)
	{
		PixelRect bounds = chat.Bounds;
		return point.X >= bounds.Left + bounds.Width * 0.25 && point.X < bounds.Right && point.Y >= bounds.Top + bounds.Height * 0.08 && point.Y < bounds.Bottom;
	}

	private static bool InComposeArea(ChatWindowInfo chat, (int X, int Y) point)
	{
		return point.Y >= chat.Bounds.Bottom - chat.Bounds.Height * 0.16;
	}

	private void ShowGesture(ChatWindowInfo chat, (int X, int Y) from, (int X, int Y) to)
	{
		int pad = Math.Max(8, (int)Math.Round(10.0 * chat.Scale));
		PixelRect anchor = new PixelRect(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y) - pad, Math.Max(from.X, to.X) + 1, Math.Max(from.Y, to.Y) + pad);
		bool outgoing = InComposeArea(chat, from);
		_selected = null;
		_gestureChat = chat;
		_gestureShownUtc = DateTime.UtcNow;
		_button.SetGesture(_settings(), outgoing, delegate
		{
			ChatWindowInfo target = _gestureChat;
			Hide();
			if ((object)target != null && _available() && ChatWindows.GetForegroundWindow() == target.Handle && ChatWindows.IsCurrent(target))
			{
				_translateGesture(target, anchor, outgoing);
			}
		});
		_button.ShowAt(chat, anchor);
	}

	private async void Tick(object? sender, EventArgs args)
	{
		_ = 1;
		try
		{
			if (!Enabled(out ChatWindowInfo chat))
			{
				if ((object)_gestureChat == null)
				{
					Hide();
				}
				return;
			}
			_chat = chat;
			if (IsGestureApp(chat.AppId))
			{
				return;
			}
			if ((_button.IsVisible && _button.IsMouseOver) || (GetAsyncKeyState(1) & 0x8000) != 0 || _probe != null)
			{
				return;
			}
			uint num = LastInputTime();
			if (num != 0 && num == _lastProbeInput && chat.Handle == _lastProbeWindow && _lastProbeTick - num > 1000)
			{
				return;
			}
			_lastProbeInput = num;
			_lastProbeWindow = chat.Handle;
			_lastProbeTick = (uint)Environment.TickCount;
			(int X, int Y) cursor = ChatWindows.Cursor();
			Task<ChatTextCapture?> probe = (_probe = Task.Run(() => SelectionReader.Read(chat, cursor)));
			if (await Task.WhenAny(probe, Task.Delay(650)) != probe)
			{
				Hide();
				DiagnosticLog.Warn("uia.selection.timeout", "app=" + chat.AppId);
				CountProbeFailure(chat.AppId);
				probe.ContinueWith(delegate(Task<ChatTextCapture?> t)
				{
					_ = t.Exception;
					if (!_disposed)
					{
						_timer.Dispatcher.BeginInvoke((Func<Task<ChatTextCapture>>)(() => _probe = null));
					}
				}, TaskScheduler.Default);
				return;
			}
			ChatTextCapture chatTextCapture = await probe;
			_probe = null;
			if (_disposed || !_available() || ChatWindows.GetForegroundWindow() != chat.Handle)
			{
				Hide();
				return;
			}
			if ((object)chatTextCapture == null)
			{
				if (!_button.IsVisible || !(DateTime.UtcNow - _lastSelectionSeen < TimeSpan.FromMilliseconds(950.0)))
				{
					Hide();
				}
				return;
			}
			_probeFailures[chat.AppId] = int.MinValue;
			_lastSelectionSeen = DateTime.UtcNow;
			bool num2 = _selected?.Text != chatTextCapture.Text || _selected.Chat.Handle != chatTextCapture.Chat.Handle || _selected.Bounds != chatTextCapture.Bounds || _selected.Role != chatTextCapture.Role;
			_selected = chatTextCapture;
			_button.SetSelection(chatTextCapture, _settings());
			if (num2 || !_button.IsVisible)
			{
				_button.ShowAt(chatTextCapture);
			}
		}
		catch (Exception error)
		{
			_probe = null;
			DiagnosticLog.Error("uia.selection.failed", error);
			Hide();
		}
	}

	// An app that never answered a selection probe gets gesture mode for the rest of the session.
	// A single success (stored as int.MinValue) keeps the UI Automation path for that app.
	private void CountProbeFailure(string appId)
	{
		int failures = _probeFailures.TryGetValue(appId, out int value) ? value : 0;
		if (failures < 0)
		{
			return;
		}
		_probeFailures[appId] = ++failures;
		if (failures >= ProbeFailuresBeforeGesture && _gestureApps.Add(appId))
		{
			DiagnosticLog.Info("selection.gesture_mode", "app=" + appId);
		}
	}

	private void Click(ChatTextCapture selected)
	{
		if (_available() && ChatWindows.GetForegroundWindow() == selected.Chat.Handle && ChatWindows.IsCurrent(selected.Chat))
		{
			Hide();
			_translate(selected);
		}
	}

	public void Hide()
	{
		_button.Hide();
		_selected = null;
		_gestureChat = null;
		_lastSelectionSeen = DateTime.MinValue;
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_timer.Stop();
			_timer.Tick -= Tick;
			_gestureTimer.Stop();
			_gestureTimer.Tick -= GestureTick;
			_button.Close();
		}
	}
}
