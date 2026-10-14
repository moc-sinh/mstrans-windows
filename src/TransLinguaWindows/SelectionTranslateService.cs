using System;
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

	private readonly Func<AppSettings> _settings;

	private readonly Func<bool> _available;

	private readonly Action<ChatTextCapture> _translate;

	private readonly DispatcherTimer _timer;

	private readonly SelectionTranslateWindow _button;

	private Task<ChatTextCapture?>? _probe;

	private ChatTextCapture? _selected;

	private ChatWindowInfo? _chat;

	private DateTime _lastSelectionSeen = DateTime.MinValue;

	private bool _disposed;

	private uint _lastProbeInput;

	private nint _lastProbeWindow;

	private uint _lastProbeTick;

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int key);

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInputInfo info);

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

	public SelectionTranslateService(Func<AppSettings> settings, Func<bool> available, Action<ChatTextCapture> translate)
	{
		_settings = settings;
		_available = available;
		_translate = translate;
		_button = new SelectionTranslateWindow(Click);
		_timer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(420.0)
		};
		_timer.Tick += Tick;
		_timer.Start();
	}

	private async void Tick(object? sender, EventArgs args)
	{
		_ = 1;
		try
		{
			nint foregroundWindow = ChatWindows.GetForegroundWindow();
			if (_disposed || !_settings().SelectionButtonEnabled || !_settings().QuickTranslateEnabled || !_available() || !ChatWindows.TryGet(foregroundWindow, out ChatWindowInfo chat, _chat))
			{
				Hide();
				return;
			}
			_chat = chat;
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
		_lastSelectionSeen = DateTime.MinValue;
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_timer.Stop();
			_timer.Tick -= Tick;
			_button.Close();
		}
	}
}
