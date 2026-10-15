using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace TransLinguaWindows;

public partial class MainWindow : Window
{
	private sealed class DraftSession
	{
		public string Input = "";

		public string Result = "";

		public string Source = "auto";

		public string Target = "vi";

		public string Tone = "natural";

		public string Label = "Bản dịch";

		public string Detected = "und";

		public IReadOnlyList<string> Suggestions = Array.Empty<string>();

		public ChatContextSnapshot Context = ChatContextSnapshot.Empty;
	}

	private sealed record ToneChoice(string Code, string Name)
	{
		public override string ToString()
		{
			return Name;
		}
	}

	private struct KeyboardEvent
	{
		public uint Type;

		public KeyboardEventData Data;
	}

	[StructLayout(LayoutKind.Explicit, Size = 32)]
	private struct KeyboardEventData
	{
		[FieldOffset(0)]
		public KeyboardInput Keyboard;
	}

	private struct KeyboardInput
	{
		public ushort VirtualKey;

		public ushort Scan;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	private const int ConversationHotkey = 4;

	private bool _conversationHotkeyRegistered;

	private ConversationWindow? _conversationWindow;

	private bool _automationPaused;

	private const int WmHotkey = 786;

	private const int ReadHotkey = 1;

	private const int WriteHotkey = 2;

	private const int SmartHotkey = 3;

	private const uint InputKeyboard = 1u;

	private const uint KeyEventUp = 2u;

	private AppSettings _settings;

	private readonly Action<AppSettings> _saveSettings;

	private readonly Func<AppSettings, AssistantRequest, CancellationToken, Task<AssistantResult>> _sendRequest;

	private readonly Func<AppSettings, AssistantRequest, IProgress<string>, CancellationToken, Task<AssistantResult>>? _sendStreaming;

	private bool _quickForceRefresh;

	private readonly NotifyIcon? _trayIcon;

	private readonly bool _createCompanion;

	private readonly bool _safeMode;

	private SelectionTranslateService? _selectionService;

	private QuickResultWindow? _quickWindow;

	private CancellationTokenSource? _quickCancellation;

	private readonly DispatcherTimer _quickMonitor = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(200.0)
	};

	private bool _quickBusy;

	private bool _quickApplying;

	private CancellationTokenSource? _quickApplyCancellation;

	private readonly IQuickDesktop _quickDesktop;

	private readonly IQuickInsertService _quickInsert;

	private readonly SemaphoreSlim _smartProbeGate = new SemaphoreSlim(1, 1);

	// Separate from the context tracker's reader, which runs on its own schedule.
	private readonly WhatsAppWebReader _whatsAppSelection = new WhatsAppWebReader();

	private readonly Func<ChatWindowInfo, string, PixelRect?, (int X, int Y), AppSettings, CancellationToken, string, Task<ChatContextSnapshot>> _captureContext;

	private ChatWindowInfo? _quickChat;

	private (int X, int Y) _quickCursor;

	private DateTime _quickExpires;

	private string _quickText = "";

	private string _quickTarget = "vi";

	private bool _quickRead = true;

	private ChatTextCapture? _quickCapture;

	private PixelRect? _quickAnchor;

	private string? _quickSourceText;

	private PixelRect? _quickSourceBounds;

	private string _quickContextLabel = "";

	private ChatWindowInfo? _attachedChat;

	private readonly DraftSession _readSession;

	private readonly DraftSession _writeSession;

	private bool _initializing = true;

	private bool _exiting;

	private bool _busy;

	private bool _capturing;

	private bool _settingsOpen;

	private bool _inputTruncated;

	private bool _readMode = true;

	private bool _modeInitialized;

	private bool _switchingMode;

	private string? _hotkeyError;

	private bool _readHotkeyRegistered;

	private bool _writeHotkeyRegistered;

	private bool _smartHotkeyRegistered;

	private nint _returnWindow;

	private uint _returnProcess;

	private string _detectedLanguage = "und";

	private CancellationTokenSource? _requestCancellation;

	private CancellationTokenSource? _meaningCancellation;

	private bool ConversationBusy => _conversationWindow?.Busy ?? false;

	private DraftSession CurrentSession
	{
		get
		{
			if (!_readMode)
			{
				return _writeSession;
			}
			return _readSession;
		}
	}

	private QuickResultWindow QuickWindow
	{
		get
		{
			QuickResultWindow quickResultWindow = _quickWindow;
			if (quickResultWindow == null)
			{
				QuickResultWindow obj = new QuickResultWindow(CopyQuick, ApplyQuick, delegate
				{
					DismissQuick();
					ShowWindow();
				}, RetryQuick, delegate
				{
					_quickCancellation?.Cancel();
				}, DismissQuick)
				{
					CheckMeaning = CheckQuickMeaning,
					OpenSettings = delegate
					{
						DismissQuick();
						ShowWindowManually();
						OpenSettings();
					}
				};
				QuickResultWindow quickResultWindow2 = obj;
				_quickWindow = obj;
				quickResultWindow = quickResultWindow2;
			}
			return quickResultWindow;
		}
	}

	private string? RegisterAllBindings(AppSettings candidate)
	{
		if (candidate.ConversationTranslateEnabled)
		{
			if (!candidate.ConversationShortcut.TryGetNative(out uint modifiers, out uint virtualKey, out string error))
			{
				return "Dịch hội thoại: " + error;
			}
			ShortcutBinding[] first = new ShortcutBinding[2] { candidate.ReadShortcut, candidate.WriteShortcut };
			IEnumerable<ShortcutBinding> second;
			if (candidate.SmartTranslateEnabled)
			{
				IEnumerable<ShortcutBinding> enumerable = new ShortcutBinding[1] { candidate.SmartShortcut };
				second = enumerable;
			}
			else
			{
				IEnumerable<ShortcutBinding> enumerable = Array.Empty<ShortcutBinding>();
				second = enumerable;
			}
			foreach (ShortcutBinding item in first.Concat(second))
			{
				if (item.TryGetNative(out uint modifiers2, out uint virtualKey2, out string _) && modifiers == modifiers2 && virtualKey == virtualKey2)
				{
					return "Dịch hội thoại cần một phím tắt riêng, khác Smart / Đọc / Soạn.";
				}
			}
		}
		if (_automationPaused)
		{
			UnregisterBindings();
			return null;
		}
		string text = RegisterBindings(candidate.ReadShortcut, candidate.WriteShortcut, candidate.SmartShortcut, candidate.SmartTranslateEnabled);
		if (candidate.ConversationTranslateEnabled)
		{
			candidate.ConversationShortcut.TryGetNative(out uint modifiers3, out uint virtualKey3, out string _);
			_conversationHotkeyRegistered = RegisterHotKey(new WindowInteropHelper(this).Handle, 4, modifiers3, virtualKey3);
			if (!_conversationHotkeyRegistered)
			{
				return ((text == null) ? "" : (text + " ")) + "Phím dịch hội thoại " + candidate.ConversationShortcut.Display + " đang được app khác sử dụng.";
			}
		}
		return text;
	}

	private async Task OpenConversationAsync(ChatWindowInfo chat)
	{
		if (_safeMode || _automationPaused || ConversationBusy || _quickBusy || _quickApplying || _busy || _capturing || _settingsOpen)
		{
			return;
		}
		if (!_settings.IsConfigured)
		{
			ShowWindow();
			OpenSettings();
			return;
		}
		DismissQuick();
		_conversationWindow?.Close();
		Hide();
		ConversationWindow panel = new ConversationWindow(_settings, async delegate(ConversationWindow owner, string language, CancellationToken token)
		{
			owner.Hide();
			try
			{
				if (!ChatWindows.TryGet(chat.Handle, out ChatWindowInfo current) || !ChatWindows.IsCurrent(chat))
				{
					throw new InvalidOperationException("Cửa sổ chat không còn mở. Quay lại chat rồi dùng phím tắt.");
				}
				if (!SetForegroundWindow(chat.Handle))
				{
					throw new InvalidOperationException("Windows chưa cho trở lại app chat. Alt + Tab về chat rồi dùng phím tắt.");
				}
				await Task.Delay(140, token);
				if (GetForegroundWindow() != chat.Handle)
				{
					throw new InvalidOperationException("Bạn đã chuyển app. Quay lại chat rồi thử lại.");
				}
				ChatRegionWindow selector = new ChatRegionWindow(current);
				using (token.Register(delegate
				{
					selector.Dispatcher.BeginInvoke((Action)delegate
					{
						selector.Close();
					});
				}))
				{
					if (selector.ShowDialog() == true)
					{
						PixelRect? selectedArea = selector.SelectedArea;
						if (selectedArea.HasValue)
						{
							PixelRect area = selectedArea.GetValueOrDefault();
							token.ThrowIfCancellationRequested();
							SetForegroundWindow(chat.Handle);
							await Task.Delay(140, token);
							if (GetForegroundWindow() != chat.Handle || !ChatWindows.IsCurrent(chat) || !ChatWindows.TryBounds(chat.Handle, out var bounds) || bounds != current.Bounds || !ChatWindows.IsRegionUnobscured(current, area))
							{
								throw new InvalidOperationException("Cửa sổ đã đổi sau khi chọn vùng. Chọn lại để đọc đúng tin nhắn.");
							}
							byte[] pixels = VisibleConversationCapture.CapturePixels(area);
							return await VisibleConversationCapture.ReadAsync(current, area, pixels, language, token);
						}
					}
					return (ConversationSnapshot?)null;
				}
			}
			finally
			{
				if (!token.IsCancellationRequested && !_exiting)
				{
					owner.Show();
					owner.Activate();
				}
			}
		});
		_conversationWindow = panel;
		panel.Closed += delegate
		{
			if (_conversationWindow == panel)
			{
				_conversationWindow = null;
			}
		};
		panel.Show();
		await panel.CaptureAndTranslateAsync();
	}

	private void SetAutomationPaused(bool paused)
	{
		_automationPaused = paused;
		if (paused)
		{
			UnregisterBindings();
			DismissQuick();
			_selectionService?.Hide();
			_conversationWindow?.Close();
			ConversationContextTracker.Shared.Clear();
			TranslationCache.Shared.Clear();
			Pretranslator.Shared.Clear();
			ContactMemory.Shared.ClearPending();
			Status("Đã tạm dừng phím tắt và chip Dịch trong phiên này. Bảng dịch thủ công vẫn dùng được.");
		}
		else if (!_safeMode)
		{
			_hotkeyError = RegisterAllBindings(_settings);
			Status(_hotkeyError ?? "Đã bật lại phím tắt và chip Dịch.");
		}
	}

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UnregisterHotKey(nint window, int id);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool SetForegroundWindow(nint window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindow(nint window);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

	[DllImport("user32.dll")]
	private static extern uint GetClipboardSequenceNumber();

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int virtualKey);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint count, [In] KeyboardEvent[] inputs, int size);

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

	public MainWindow()
		: this(SettingsStore.Load(), SettingsStore.Save, AssistantClient.SendAsync, createTray: true)
	{
	}

	public MainWindow(AppSettings settings, Action<AppSettings> saveSettings, Func<AppSettings, AssistantRequest, CancellationToken, Task<AssistantResult>> sendRequest, bool createTray, IQuickDesktop? quickDesktop = null, Func<ChatWindowInfo, string, PixelRect?, (int X, int Y), AppSettings, CancellationToken, string, Task<ChatContextSnapshot>>? captureContext = null, IQuickInsertService? quickInsert = null, bool safeMode = false, Func<AppSettings, AssistantRequest, IProgress<string>, CancellationToken, Task<AssistantResult>>? sendStreaming = null)
	{
		_settings = settings.Clone();
		_quickDesktop = quickDesktop ?? new QuickDesktop();
		_quickInsert = quickInsert ?? new QuickInsertService();
		_captureContext = captureContext ?? new Func<ChatWindowInfo, string, PixelRect?, (int, int), AppSettings, CancellationToken, string, Task<ChatContextSnapshot>>(ConversationContextTracker.Shared.CaptureAsync);
		_settings.Normalize();
		_saveSettings = saveSettings;
		_sendRequest = sendRequest;
		_sendStreaming = sendStreaming;
		_readSession = new DraftSession
		{
			Source = (_settings.ReadSourceLanguage ?? "auto"),
			Target = _settings.ReadTarget,
			Tone = _settings.Tone
		};
		_writeSession = new DraftSession
		{
			Source = _settings.WriteSourceLanguage,
			Target = _settings.WriteTarget,
			Tone = _settings.Tone
		};
		InitializeComponent();
		ApplyCompactMode();
		SourceCombo.ItemsSource = new Language[1] { LanguageCatalog.Auto }.Concat(LanguageCatalog.All).ToList();
		TargetCombo.ItemsSource = LanguageCatalog.All;
		ToneCombo.ItemsSource = new ToneChoice[3]
		{
			new ToneChoice("natural", "Tự nhiên"),
			new ToneChoice("casual", "Thân mật"),
			new ToneChoice("polite", "Lịch sự")
		};
		SourceCombo.SelectedValue = LanguageCatalog.Find(_settings.SourceLanguage).Code;
		ToneCombo.SelectedValuePath = "Code";
		ToneCombo.SelectedValue = _settings.Tone;
		if (ToneCombo.SelectedItem == null)
		{
			ToneCombo.SelectedIndex = 0;
		}
		InputCount.Text = "0/4.000";
		_trayIcon = (createTray ? CreateTrayIcon() : null);
		_createCompanion = createTray;
		_safeMode = safeMode;
		_quickMonitor.Tick += QuickMonitor_Tick;
		SetMode(readMode: true);
		RefreshShortcutHints();
		_initializing = false;
		UpdateButtons();
	}

	private NotifyIcon CreateTrayIcon()
	{
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
		contextMenuStrip.Items.Add("Mở MSTrans", null, delegate
		{
			base.Dispatcher.Invoke(ShowWindowManually);
		});
		contextMenuStrip.Items.Add("Cài đặt…", null, delegate
		{
			base.Dispatcher.Invoke(delegate
			{
				if (!_busy && !_capturing && !_quickBusy && !_quickApplying && !_settingsOpen)
				{
					ShowWindowManually();
					OpenSettings();
				}
			});
		});
		contextMenuStrip.Items.Add("Thoát", null, delegate
		{
			base.Dispatcher.Invoke(ExitApp);
		});
		ToolStripMenuItem pause = new ToolStripMenuItem("Tạm dừng phím tắt / chip Dịch (phiên này)")
		{
			CheckOnClick = true
		};
		pause.CheckedChanged += delegate
		{
			base.Dispatcher.Invoke(delegate
			{
				SetAutomationPaused(pause.Checked);
			});
		};
		contextMenuStrip.Items.Insert(2, pause);
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("Tối ưu & chi phí (bật/tắt)");
		List<(ToolStripMenuItem Item, OptimizationOptions.Option Option)> optionItems = new List<(ToolStripMenuItem, OptimizationOptions.Option)>();
		ToolStripMenuItem costLine = new ToolStripMenuItem("")
		{
			Enabled = false
		};
		toolStripMenuItem.DropDownItems.Add(costLine);
		toolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
		foreach (OptimizationOptions.Option option in OptimizationOptions.All.Where((OptimizationOptions.Option x) => x.InTray))
		{
			ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem(option.Label)
			{
				ToolTipText = option.Cost
			};
			toolStripMenuItem2.Click += delegate
			{
				base.Dispatcher.Invoke(delegate
				{
					SetOptimization(option, !option.Get(_settings), "tray_" + option.Key);
				});
			};
			toolStripMenuItem.DropDownItems.Add(toolStripMenuItem2);
			optionItems.Add((toolStripMenuItem2, option));
		}
		contextMenuStrip.Items.Insert(3, toolStripMenuItem);
		contextMenuStrip.Items.Insert(4, new ToolStripMenuItem("Xoá ngữ cảnh đã đọc", null, delegate
		{
			base.Dispatcher.Invoke(delegate
			{
				ConversationContextTracker.Shared.Clear();
				TranslationCache.Shared.Clear();
				Pretranslator.Shared.Clear();
				ContactMemory.Shared.ClearPending();
				Status("Đã xoá ngữ cảnh hội thoại đã đọc ngầm và các bản dịch lưu tạm.");
			});
		}));
		ToolStripMenuItem toolStripMenuItem3 = new ToolStripMenuItem("Nhớ theo người & dịch trước");
		ToolStripMenuItem currentChat = new ToolStripMenuItem("Chưa nhận ra cuộc chat")
		{
			Enabled = false
		};
		ToolStripMenuItem contactMemory = new ToolStripMenuItem("Nhớ dài hạn theo từng người (lưu mã hoá)");
		contactMemory.Click += delegate
		{
			base.Dispatcher.Invoke(ToggleContactMemory);
		};
		ToolStripMenuItem forgetContact = new ToolStripMenuItem("Quên người đang chat", null, delegate
		{
			base.Dispatcher.Invoke(ForgetCurrentContact);
		});
		ToolStripMenuItem value = new ToolStripMenuItem("Xoá toàn bộ trí nhớ dài hạn", null, delegate
		{
			base.Dispatcher.Invoke(ForgetAllContacts);
		});
		ToolStripMenuItem pretranslate = new ToolStripMenuItem("Dịch trước tin đến của chat này");
		pretranslate.Click += delegate
		{
			base.Dispatcher.Invoke(TogglePretranslateCurrent);
		};
		toolStripMenuItem3.DropDownItems.Add(currentChat);
		toolStripMenuItem3.DropDownItems.Add(new ToolStripSeparator());
		toolStripMenuItem3.DropDownItems.Add(contactMemory);
		toolStripMenuItem3.DropDownItems.Add(forgetContact);
		toolStripMenuItem3.DropDownItems.Add(value);
		toolStripMenuItem3.DropDownItems.Add(new ToolStripSeparator());
		toolStripMenuItem3.DropDownItems.Add(pretranslate);
		contextMenuStrip.Items.Insert(5, toolStripMenuItem3);
		contextMenuStrip.Items.Insert(contextMenuStrip.Items.Count - 1, new ToolStripSeparator());
		contextMenuStrip.Opening += delegate
		{
			foreach (var item3 in optionItems)
			{
				ToolStripMenuItem item = item3.Item;
				OptimizationOptions.Option item2 = item3.Option;
				item.Checked = item2.Get(_settings);
			}
			costLine.Text = OptimizationOptions.CostSummary(_settings);
			ConversationContextTracker.ChatContact lastContact = ConversationContextTracker.Shared.LastContact;
			string text = (((object)lastContact == null) ? "" : MenuTitle(lastContact.Title));
			currentChat.Text = ((text.Length > 0) ? ("Đang chat: " + text) : "Chưa nhận ra tên cuộc chat (mở chat Zalo/WhatsApp trước)");
			contactMemory.Checked = _settings.ContactMemoryEnabled;
			forgetContact.Enabled = (object)lastContact != null;
			forgetContact.Text = ((text.Length > 0) ? ("Quên người đang chat: " + text) : "Quên người đang chat");
			pretranslate.Enabled = (object)lastContact != null && _settings.BackgroundContextEnabled && _settings.ContextEnabled;
			pretranslate.Checked = (object)lastContact != null && (_settings.PretranslateChats ?? new List<string>()).Contains(lastContact.Key);
			pretranslate.Text = ((text.Length > 0) ? ("Dịch trước tin đến: " + text) : "Dịch trước tin đến của chat này");
		};
		NotifyIcon notifyIcon = new NotifyIcon();
		notifyIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath) ?? SystemIcons.Information;
		notifyIcon.Text = "MSTrans - dịch tin nhắn";
		notifyIcon.Visible = true;
		notifyIcon.ContextMenuStrip = contextMenuStrip;
		notifyIcon.DoubleClick += delegate
		{
			base.Dispatcher.Invoke(ShowWindowManually);
		};
		return notifyIcon;
	}

	private static string MenuTitle(string title)
	{
		string text = (title ?? "").Replace("&", "&&").Trim();
		if (text.Length <= 32)
		{
			return text;
		}
		return text.Substring(0, 31) + "…";
	}

	private void SaveSettingsFrom(string source)
	{
		try
		{
			_saveSettings(_settings);
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("settings.save", error, "source=" + source);
		}
	}

	private void SetOptimization(OptimizationOptions.Option option, bool value, string source)
	{
		if (option.Get(_settings) != value)
		{
			option.Set(_settings, value);
			ApplyOptimizationSideEffects();
			SaveSettingsFrom(source);
			string text = (value ? "Đã bật: " : "Đã tắt: ") + option.Label;
			Status((option.Key == "economy" && value) ? (text + " · tối đa 5 tin ngữ cảnh, không gọi thêm AI ngoài lượt dịch.") : (text + " · " + option.Cost));
		}
	}

	private void ApplyOptimizationSideEffects()
	{
		ChatWindows.ExtraAppsEnabled = _settings.ExtraChatAppsEnabled;
		if (!_settings.BackgroundContextEnabled)
		{
			ConversationContextTracker.Shared.Clear();
			Pretranslator.Shared.Clear();
		}
		if (!_settings.ResultCacheEnabled)
		{
			TranslationCache.Shared.Clear();
		}
		if (_settings.EconomyMode || !_settings.ContactMemoryEnabled)
		{
			ContactMemory.Shared.ClearPending();
		}
		if (_settings.EconomyMode)
		{
			Pretranslator.Shared.Clear();
		}
	}

	private void ApplyQuickChecks(string source, string translation, bool read)
	{
		if (_settings.NumberCheckEnabled)
		{
			string text = MeaningCheck.Warning(source, translation);
			if (text != null)
			{
				QuickWindow.SetNote(text, warning: true);
				DiagnosticLog.Info("quick.numbers", "mismatch=true direction=" + (read ? "incoming" : "outgoing"));
			}
		}
		bool flag = !read && _settings.MeaningCheckEnabled && _settings.ConnectionMode != "gateway" && !string.IsNullOrWhiteSpace(translation);
		QuickWindow.SetCheckAvailable(flag);
		if (flag && _settings.UseMeaningCheckAuto)
		{
			CheckQuickMeaning();
		}
	}

	private async void CheckQuickMeaning()
	{
		string text = _quickSourceText ?? "";
		string translation = _quickText;
		if (_quickBusy || string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(translation))
		{
			return;
		}
		_meaningCancellation?.Cancel();
		CancellationTokenSource cancellation = (_meaningCancellation = new CancellationTokenSource());
		QuickWindow.SetCheckAvailable(visible: true, busy: true);
		QuickWindow.SetNote("Đang dịch ngược để kiểm tra nghĩa…", warning: false);
		try
		{
			MeaningCheckResult meaningCheckResult = await AssistantClient.CheckMeaningAsync(_settings.Clone(), text, translation, cancellation.Token);
			if (!cancellation.IsCancellationRequested && !(_quickText != translation))
			{
				string text2 = (string.IsNullOrWhiteSpace(meaningCheckResult.BackTranslation) ? "" : (" Dịch ngược: “" + meaningCheckResult.BackTranslation + "”"));
				QuickWindow.SetNote(meaningCheckResult.Ok ? ("✓ Nghĩa khớp với tin gốc." + text2) : ("⚠ " + string.Join(" · ", meaningCheckResult.Issues.DefaultIfEmpty("Có thể lệch nghĩa, xem bản dịch ngược.")) + text2), !meaningCheckResult.Ok);
				QuickWindow.SetCheckAvailable(visible: true);
			}
		}
		catch (OperationCanceledException)
		{
			if (_quickText == translation)
			{
				QuickWindow.SetNote(null, warning: false);
				QuickWindow.SetCheckAvailable(visible: true);
			}
		}
		catch (Exception ex2)
		{
			DiagnosticLog.Error("meaning.failed", ex2);
			if (_quickText == translation)
			{
				QuickWindow.SetNote((ex2 is HttpRequestException) ? "Không kết nối được để kiểm tra nghĩa." : ex2.Message, warning: true);
				QuickWindow.SetCheckAvailable(visible: true);
			}
		}
	}

	private void ToggleContactMemory()
	{
		if (!_settings.ContactMemoryEnabled)
		{
			if (System.Windows.MessageBox.Show("Bật nhớ dài hạn theo từng người?\n\n• MSTrans sẽ ghi một ghi chú ngắn cho mỗi người chat (cách xưng hô, tên, thuật ngữ, vài thông tin đã nói rõ) để lần dịch sau nhất quán hơn.\n• Ghi chú được tóm tắt từ chính các tin bạn đã dịch (gửi thêm một yêu cầu nhỏ tới OpenAI sau khoảng 6 lượt dịch) và lưu trên máy này, mã hoá theo tài khoản Windows, tự xoá sau 90 ngày không dùng.\n• Không lưu số điện thoại, số tài khoản, mã OTP, mật khẩu.\n• Có thể \"Quên người đang chat\" hoặc \"Xoá toàn bộ\" bất cứ lúc nào.\n\nChỉ hoạt động với kết nối OpenAI trực tiếp và khi bật đọc ngầm ngữ cảnh.", "MSTrans · Nhớ theo người", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
			{
				_settings.ContactMemoryEnabled = true;
				SaveSettingsFrom("tray_contact_memory");
				Status((_settings.ConnectionMode == "gateway") ? "Đã bật nhớ theo người, nhưng tính năng chỉ chạy với kết nối OpenAI trực tiếp." : "Đã bật nhớ dài hạn theo từng người (lưu mã hoá trên máy).");
			}
		}
		else
		{
			_settings.ContactMemoryEnabled = false;
			ContactMemory.Shared.ClearPending();
			SaveSettingsFrom("tray_contact_memory");
			Status("Đã tắt nhớ theo người. Ghi chú đã lưu vẫn giữ (mã hoá); dùng \"Xoá toàn bộ trí nhớ dài hạn\" nếu muốn xoá.");
		}
	}

	private void ForgetCurrentContact()
	{
		ConversationContextTracker.ChatContact lastContact = ConversationContextTracker.Shared.LastContact;
		if ((object)lastContact == null)
		{
			Status("Chưa nhận ra cuộc chat nào để quên.");
			return;
		}
		bool flag = ContactMemory.Shared.Delete(lastContact.Key);
		Status(flag ? "Đã xoá trí nhớ dài hạn của người đang chat." : "Người đang chat chưa có trí nhớ dài hạn nào.");
	}

	private void ForgetAllContacts()
	{
		if (System.Windows.MessageBox.Show("Xoá toàn bộ ghi chú dài hạn của mọi người chat trên máy này?", "MSTrans · Nhớ theo người", MessageBoxButton.YesNo, MessageBoxImage.Exclamation) == MessageBoxResult.Yes)
		{
			int value = ContactMemory.Shared.DeleteAll();
			Status($"Đã xoá {value} ghi chú dài hạn.");
		}
	}

	private void TogglePretranslateCurrent()
	{
		ConversationContextTracker.ChatContact lastContact = ConversationContextTracker.Shared.LastContact;
		if ((object)lastContact == null)
		{
			Status("Chưa nhận ra tên cuộc chat. Mở cuộc chat Zalo/WhatsApp rồi thử lại.");
			return;
		}
		List<string> list = (_settings.PretranslateChats ?? new List<string>()).ToList();
		if (list.Contains(lastContact.Key))
		{
			list.Remove(lastContact.Key);
			Pretranslator.Shared.Forget(lastContact.Key);
			_settings.PretranslateChats = list;
			SaveSettingsFrom("tray_pretranslate");
			Status("Đã tắt dịch trước tin đến cho chat này.");
		}
		else if (list.Count >= 50)
		{
			Status("Đã bật dịch trước cho 50 chat; tắt bớt chat khác trước.");
		}
		else
		{
			list.Add(lastContact.Key);
			_settings.PretranslateChats = list;
			SaveSettingsFrom("tray_pretranslate");
			Status("Đã bật dịch trước tin đến cho chat này · mỗi tin mới đến sẽ được gửi dịch ngay (tối đa 15 tin/phút).");
		}
	}

	private void Window_Loaded(object sender, RoutedEventArgs e)
	{
		double? left = _settings.Left;
		if (left.HasValue)
		{
			double valueOrDefault = left.GetValueOrDefault();
			left = _settings.Top;
			if (left.HasValue)
			{
				double valueOrDefault2 = left.GetValueOrDefault();
				if (double.IsFinite(valueOrDefault) && double.IsFinite(valueOrDefault2))
				{
					base.Left = valueOrDefault;
					base.Top = valueOrDefault2;
					goto IL_00cb;
				}
			}
		}
		Rect workArea = SystemParameters.WorkArea;
		base.Left = Math.Max(workArea.Left + 12.0, workArea.Right - base.ActualWidth - 20.0);
		base.Top = Math.Max(workArea.Top + 12.0, workArea.Bottom - base.Height - 20.0);
		goto IL_00cb;
		IL_00cb:
		ChatWindows.FitWindow(this, _settings.CompactMode ? 450 : 510, _settings.CompactMode ? 500 : 560);
		RefreshShortcutHints();
		Status(_safeMode ? "Chế độ an toàn · automation và phím tắt tạm dừng trong phiên này." : (_hotkeyError ?? ((!_settings.IsConfigured) ? "Mở Cài đặt → Kết nối AI để nhập OpenAI API key." : (_settings.SmartTranslateEnabled ? ("Smart Translate sẵn sàng · " + _settings.SmartShortcut.Display) : "Đã cấu hình AI. Chọn một tin nhắn trong app chat và nhấn phím tắt."))));
		string loadNotice = SettingsStore.LoadNotice;
		if (loadNotice != null)
		{
			Status(loadNotice);
		}
	}

	private void Window_SourceInitialized(object? sender, EventArgs e)
	{
		nint handle = new WindowInteropHelper(this).Handle;
		int value = 1;
		DwmSetWindowAttribute(handle, 20, ref value, 4);
		HwndSource.FromHwnd(handle)?.AddHook(WindowMessageHook);
		if (_safeMode)
		{
			_hotkeyError = "Chế độ an toàn đang bật; phím tắt và thao tác trực tiếp với app chat đã tạm dừng.";
			return;
		}
		_hotkeyError = RegisterAllBindings(_settings);
		ChatWindows.ExtraAppsEnabled = _settings.ExtraChatAppsEnabled;
		if (!_createCompanion)
		{
			return;
		}
		_selectionService = new SelectionTranslateService(() => _settings, delegate
		{
			if (!_automationPaused && !_busy && !_capturing && !_quickBusy && !_quickApplying && !_settingsOpen && !_exiting && !ConversationBusy)
			{
				ConversationWindow conversationWindow = _conversationWindow;
				if (conversationWindow == null || !conversationWindow.IsVisible)
				{
					return !(_quickWindow?.IsVisible ?? false);
				}
			}
			return false;
		}, delegate(ChatTextCapture selection)
		{
			TranslateQuickAsync(selection.Chat, !selection.IsOutgoing, selection.Text, selection.Bounds, selection);
		}, delegate(ChatWindowInfo chat, PixelRect anchor, bool outgoing)
		{
			// No text yet: TranslateQuickAsync copies the selection with Ctrl+C, exactly like the read hotkey.
			TranslateQuickAsync(chat, !outgoing, null, anchor);
		});
		ConversationContextTracker.Shared.Start(() => _settings, () => !_automationPaused && !_exiting && !_settingsOpen, delegate
		{
			AssistantClient.WarmUp(_settings);
		});
		ContactMemory.Shared.Start(() => _settings, AssistantClient.UpdateContactProfileAsync);
		Pretranslator.Shared.Start(() => _settings, () => !_automationPaused && !_exiting && !_settingsOpen, ConversationContextTracker.Shared.ContextBefore);
	}

	private nint WindowMessageHook(nint window, int message, nint wParam, nint lParam, ref bool handled)
	{
		if (message == (int)App.ShowAppMessage)
		{
			handled = true;
			if (!_settingsOpen)
			{
				base.Dispatcher.BeginInvoke(new Action(ShowWindowManually));
			}
			return IntPtr.Zero;
		}
		if (message != 786)
		{
			return IntPtr.Zero;
		}
		handled = true;
		if (_settingsOpen || _automationPaused)
		{
			return IntPtr.Zero;
		}
		if (_quickBusy || _quickApplying || ConversationBusy)
		{
			return IntPtr.Zero;
		}
		if (_busy || _capturing)
		{
			ShowWindow();
			Status("Đang xử lý tin nhắn. Vui lòng đợi kết quả.");
			return IntPtr.Zero;
		}
		_returnWindow = GetForegroundWindow();
		if (_returnWindow == new WindowInteropHelper(this).Handle)
		{
			_returnWindow = IntPtr.Zero;
		}
		GetWindowThreadProcessId(_returnWindow, out _returnProcess);
		_attachedChat = (ChatWindows.TryGet(_returnWindow, out ChatWindowInfo info) ? info : null);
		UpdateContext();
		BackButton.Content = ((_returnWindow == IntPtr.Zero) ? "Sao chép & thu gọn" : (((object)_attachedChat == null) ? "Sao chép & trở lại chat" : ("Sao chép & trở lại " + _attachedChat.Label)));
		nint num = wParam;
		int num2 = ((IntPtr)num).ToInt32();
		if (num2 == 4)
		{
			if (_settings.ConversationTranslateEnabled && (object)_attachedChat != null)
			{
				OpenConversationAsync(_attachedChat);
			}
			else
			{
				ShowWindow();
				Status("Đặt Zalo hoặc WhatsApp phía trước rồi nhấn phím dịch hội thoại.");
			}
			return IntPtr.Zero;
		}
		_conversationWindow?.Close();
		if (num2 == 3)
		{
			if (_settings.SmartTranslateEnabled && _settings.QuickTranslateEnabled && (object)_attachedChat != null)
			{
				TranslateSmartAsync(_attachedChat);
			}
			else
			{
				ShowWindow();
				Status(((object)_attachedChat == null) ? "Smart Translate hoạt động khi Zalo hoặc WhatsApp đang ở phía trước." : "Bật Dịch nhanh trong Cài đặt để dùng Smart Translate.");
			}
			return IntPtr.Zero;
		}
		if (_settings.QuickTranslateEnabled && (object)_attachedChat != null)
		{
			TranslateQuickAsync(_attachedChat, num2 == 1);
			return IntPtr.Zero;
		}
		switch (num2)
		{
		case 1:
			CaptureSelectionAndTranslateAsync(_returnWindow);
			break;
		case 2:
			ShowWindow();
			SetMode(readMode: false);
			InputBox.Focus();
			break;
		}
		return IntPtr.Zero;
	}

	private void UnregisterBindings()
	{
		nint handle = new WindowInteropHelper(this).Handle;
		if (_readHotkeyRegistered)
		{
			UnregisterHotKey(handle, 1);
		}
		if (_writeHotkeyRegistered)
		{
			UnregisterHotKey(handle, 2);
		}
		if (_smartHotkeyRegistered)
		{
			UnregisterHotKey(handle, 3);
		}
		if (_conversationHotkeyRegistered)
		{
			UnregisterHotKey(handle, 4);
		}
		_conversationHotkeyRegistered = false;
		_readHotkeyRegistered = false;
		_writeHotkeyRegistered = false;
		_smartHotkeyRegistered = false;
	}

	private string? RegisterBindings(ShortcutBinding read, ShortcutBinding write, ShortcutBinding smart, bool smartEnabled)
	{
		UnregisterBindings();
		if (!read.TryGetNative(out uint modifiers, out uint virtualKey, out string error))
		{
			return "Phím đọc tin: " + error;
		}
		if (!write.TryGetNative(out uint modifiers2, out uint virtualKey2, out string error2))
		{
			return "Phím soạn tin: " + error2;
		}
		uint modifiers3 = 0u;
		uint virtualKey3 = 0u;
		if (smartEnabled && !smart.TryGetNative(out modifiers3, out virtualKey3, out string error3))
		{
			return "Smart Translate: " + error3;
		}
		if (modifiers == modifiers2 && virtualKey == virtualKey2)
		{
			return "Phím Đọc tin và Soạn tin cần khác nhau.";
		}
		if (smartEnabled && ((modifiers3 == modifiers && virtualKey3 == virtualKey) || (modifiers3 == modifiers2 && virtualKey3 == virtualKey2)))
		{
			return "Smart Translate cần một tổ hợp phím riêng.";
		}
		nint handle = new WindowInteropHelper(this).Handle;
		_readHotkeyRegistered = RegisterHotKey(handle, 1, modifiers, virtualKey);
		_writeHotkeyRegistered = RegisterHotKey(handle, 2, modifiers2, virtualKey2);
		_smartHotkeyRegistered = smartEnabled && RegisterHotKey(handle, 3, modifiers3, virtualKey3);
		List<string> list = new List<string>();
		if (!_readHotkeyRegistered)
		{
			list.Add(read.Display);
		}
		if (!_writeHotkeyRegistered)
		{
			list.Add(write.Display);
		}
		if (smartEnabled && !_smartHotkeyRegistered)
		{
			list.Add(smart.Display + " (Smart)");
		}
		if (list.Count != 0)
		{
			return "Phím " + string.Join(", ", list) + " đang được Windows hoặc app khác sử dụng. Mở Cài đặt để đổi; các phím còn lại vẫn dùng được.";
		}
		return null;
	}

	private static bool ShortcutModifiersDown()
	{
		if (!IsDown(17) && !IsDown(18) && !IsDown(16) && !IsDown(91))
		{
			return IsDown(92);
		}
		return true;
	}

	private static bool IsDown(int key)
	{
		return (GetAsyncKeyState(key) & 0x8000) != 0;
	}

	private static KeyboardEvent KeyEvent(ushort key, bool up)
	{
		return new KeyboardEvent
		{
			Type = 1u,
			Data = new KeyboardEventData
			{
				Keyboard = new KeyboardInput
				{
					VirtualKey = key,
					Flags = (up ? 2u : 0u)
				}
			}
		};
	}

	private Task<string?> CaptureTextAsync(nint chatWindow)
	{
		return CaptureTextAsync(chatWindow, CancellationToken.None);
	}

	private async Task<string?> CaptureTextAsync(nint chatWindow, CancellationToken cancellationToken, Action<PixelRect>? selectionBounds = null)
	{
		string captured = null;
		if (_settings.CaptureMode != "clipboard" && _settings.WhatsAppSelectionEnabled && chatWindow != IntPtr.Zero && ChatWindows.TryGet(chatWindow, out ChatWindowInfo whatsApp) && whatsApp.AppId == "whatsapp")
		{
			// Read the selection through UIA3 so the user's clipboard keeps its content; Ctrl+C below is the fallback.
			Stopwatch timer = Stopwatch.StartNew();
			Task<WhatsAppWebReader.Selection?> read = Task.Run(() => _whatsAppSelection.ReadSelection(whatsApp));
			bool done = await Task.WhenAny(read, Task.Delay(500, cancellationToken)) == read;
			WhatsAppWebReader.Selection? selection = (done && read.IsCompletedSuccessfully) ? read.Result : null;
			DiagnosticLog.Info("capture.whatsapp.uia", $"result={((selection != null) ? "text" : (!done ? "timeout" : (read.IsFaulted ? read.Exception!.GetBaseException().GetType().Name : "none")))} chars={selection?.Text.Length ?? 0} ms={timer.ElapsedMilliseconds}");
			if (selection != null)
			{
				selectionBounds?.Invoke(selection.Bounds);
				return selection.Text;
			}
		}
		if (_settings.CaptureMode == "clipboard")
		{
			cancellationToken.ThrowIfCancellationRequested();
			try
			{
				if (System.Windows.Clipboard.ContainsText())
				{
					captured = System.Windows.Clipboard.GetText().Trim();
				}
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("clipboard.read.failed", error, "mode=manual");
			}
		}
		else if (chatWindow != IntPtr.Zero)
		{
			for (int i = 0; i < 40; i++)
			{
				if (!ShortcutModifiersDown())
				{
					break;
				}
				await Task.Delay(25, cancellationToken);
			}
			cancellationToken.ThrowIfCancellationRequested();
			if (!ShortcutModifiersDown() && GetForegroundWindow() == chatWindow)
			{
				uint before = GetClipboardSequenceNumber();
				KeyboardEvent[] array = new KeyboardEvent[4]
				{
					KeyEvent(17, up: false),
					KeyEvent(67, up: false),
					KeyEvent(67, up: true),
					KeyEvent(17, up: true)
				};
				if (SendInput((uint)array.Length, array, Marshal.SizeOf<KeyboardEvent>()) == (uint)array.Length)
				{
					for (int i = 0; i < 20; i++)
					{
						await Task.Delay(40, cancellationToken);
						if (GetForegroundWindow() != chatWindow)
						{
							break;
						}
						if (GetClipboardSequenceNumber() == before)
						{
							continue;
						}
						try
						{
							if (System.Windows.Clipboard.ContainsText())
							{
								captured = System.Windows.Clipboard.GetText().Trim();
								break;
							}
						}
						catch (Exception error2)
						{
							if (i == 19)
							{
								DiagnosticLog.Error("clipboard.read.failed", error2, "mode=selection");
							}
						}
					}
				}
				else
				{
					DiagnosticLog.Warn("capture.sendinput.failed", $"win32={Marshal.GetLastWin32Error()}");
					KeyboardEvent[] inputs = new KeyboardEvent[1] { KeyEvent(17, up: true) };
					SendInput(1u, inputs, Marshal.SizeOf<KeyboardEvent>());
				}
			}
		}
		return captured;
	}

	private async Task CaptureSelectionAndTranslateAsync(nint chatWindow)
	{
		_capturing = true;
		UpdateButtons();
		try
		{
			string captured = await CaptureTextAsync(chatWindow);
			ChatContextSnapshot context = ChatContextSnapshot.Empty;
			if (!string.IsNullOrWhiteSpace(captured) && ChatWindows.TryGet(chatWindow, out ChatWindowInfo info) && (object)info != null)
			{
				context = await _captureContext(info, captured, null, ChatWindows.Cursor(), _settings, CancellationToken.None, "incoming");
			}
			ShowWindow();
			SetMode(readMode: true);
			if (string.IsNullOrWhiteSpace(captured))
			{
				Status((_settings.CaptureMode == "clipboard") ? "Clipboard chưa có tin nhắn. Sao chép tin trong app chat rồi gọi lại phím tắt." : "Không lấy được đoạn đã chọn. Bôi đen tin hoặc sao chép rồi bấm Dán & dịch.");
				return;
			}
			InputBox.Text = MessageText.Limit(captured);
			InputBox.CaretIndex = InputBox.Text.Length;
			CurrentSession.Context = context;
			_inputTruncated = MessageText.Count(captured) > 4000;
			if (_inputTruncated)
			{
				Status("Tin dài hơn 4.000 ký tự; đã lấy phần đầu. Hãy xem lại trước khi bấm Dịch tin.");
			}
			else if (_settings.AutoTranslateOnCapture)
			{
				_capturing = false;
				await RunActionAsync("translate");
			}
			else
			{
				Status("Đã lấy đoạn đang chọn. Kiểm tra nội dung rồi bấm Dịch tin hoặc Gợi ý trả lời.");
			}
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("capture.selection.failed", error);
			ShowWindow();
			Status("Không lấy được tin nhắn từ ứng dụng chat. Hãy sao chép rồi bấm Dán clipboard.");
		}
		finally
		{
			_capturing = false;
			UpdateButtons();
		}
	}

	private void ShowWindow()
	{
		if (!base.IsVisible)
		{
			Show();
		}
		if (base.WindowState == WindowState.Minimized)
		{
			base.WindowState = WindowState.Normal;
		}
		base.Topmost = false;
		if ((object)_attachedChat != null && ChatWindows.TryGet(_attachedChat.Handle, out ChatWindowInfo info) && info.WindowProcessId == _attachedChat.WindowProcessId)
		{
			_attachedChat = info;
			PixelRect toolbar = CompanionPlacement.Toolbar(info, new ToolbarPosition(), 154.0, 40.0);
			base.MinWidth = Math.Min(_settings.CompactMode ? 450 : 510, Math.Max(260.0, (double)info.WorkArea.Width / info.Scale - 16.0));
			base.MinHeight = Math.Min(_settings.CompactMode ? 500 : 560, Math.Max(260.0, (double)info.WorkArea.Height / info.Scale - 16.0));
			ChatWindows.Place(new WindowInteropHelper(this).Handle, CompanionPlacement.Panel(info, toolbar, base.Width, base.Height));
			base.Topmost = true;
		}
		else if ((object)_attachedChat != null)
		{
			_attachedChat = null;
			UpdateContext();
		}
		if ((object)_attachedChat == null)
		{
			ChatWindows.FitWindow(this, _settings.CompactMode ? 450 : 510, _settings.CompactMode ? 500 : 560);
		}
		Activate();
	}

	private void ShowWindowManually()
	{
		DismissQuick();
		_returnWindow = IntPtr.Zero;
		_returnProcess = 0u;
		_attachedChat = null;
		base.Topmost = false;
		UpdateContext();
		BackButton.Content = "Sao chép & thu gọn";
		ShowWindow();
	}

	private async Task TranslateSmartAsync(ChatWindowInfo chat)
	{
		if (_quickBusy || _quickApplying || _busy || _capturing || _settingsOpen)
		{
			return;
		}
		(int X, int Y) cursor = _quickDesktop.Cursor;
		ChatTextCapture capture = null;
		if (_smartProbeGate.Wait(0))
		{
			Task<ChatTextCapture> probe = Task.Run(() => ChatSurfaceReader.ReadSmart(chat, cursor));
			if (await Task.WhenAny(probe, Task.Delay(650)) == probe)
			{
				try
				{
					capture = await probe;
				}
				catch (Exception error)
				{
					DiagnosticLog.Error("uia.smart.failed", error, "app=" + chat.AppId);
					capture = null;
				}
				finally
				{
					_smartProbeGate.Release();
				}
			}
			else
			{
				DiagnosticLog.Warn("uia.smart.timeout", "app=" + chat.AppId);
				probe.ContinueWith(delegate(Task<ChatTextCapture> t)
				{
					_ = t.Exception;
					_smartProbeGate.Release();
				}, TaskScheduler.Default);
			}
		}
		if ((object)capture != null)
		{
			await TranslateQuickAsync(chat, !capture.IsOutgoing, capture.Text, capture.Bounds, capture);
		}
		else
		{
			await TranslateQuickAsync(chat, read: true);
		}
	}

	private static string QuickContextLabel(ChatContextSnapshot context)
	{
		if (!context.HasUsableContext)
		{
			return "Không dùng ngữ cảnh hội thoại";
		}
		string value = ((context.Confidence == "high") ? "tin cậy cao" : "tin cậy vừa");
		return $"{context.Messages.Count} tin ngữ cảnh · {value}" + ((context.Source == "background_buffer") ? " · đọc ngầm" : "") + ((context.Profile != null) ? " · nhớ người này" : "");
	}

	private async Task TranslateQuickAsync(ChatWindowInfo chat, bool read, string? selection = null, PixelRect? selectionBounds = null, ChatTextCapture? surfaceCapture = null)
	{
		bool forceRefresh = _quickForceRefresh;
		_quickForceRefresh = false;
		if (_automationPaused || _quickBusy || _quickApplying || _busy || _capturing || _settingsOpen || ConversationBusy || _quickDesktop.Foreground != chat.Handle || !_quickDesktop.IsCurrent(chat))
		{
			return;
		}
		if (!_settings.IsConfigured)
		{
			ShowWindowManually();
			OpenSettings();
			return;
		}
		Stopwatch quickTimer = Stopwatch.StartNew();
		string quickDirection = (read ? "incoming" : "outgoing");
		DiagnosticLog.Info("quick.start", $"app={chat.AppId} direction={quickDirection} origin={surfaceCapture?.Origin.ToString() ?? "fallback"}");
		_quickBusy = true;
		_quickCancellation = new CancellationTokenSource();
		CancellationToken cancellation = _quickCancellation.Token;
		_selectionService?.Hide();
		_quickChat = chat;
		_returnWindow = chat.Handle;
		_returnProcess = chat.WindowProcessId;
		_attachedChat = chat;
		_quickCursor = _quickDesktop.Cursor;
		_quickTarget = (read ? _settings.ReadTarget : _settings.WriteTarget);
		_quickRead = read;
		_quickCapture = surfaceCapture;
		_quickAnchor = (((object)surfaceCapture != null) ? new PixelRect?(surfaceCapture.Bounds) : selectionBounds);
		_quickSourceText = surfaceCapture?.Text ?? selection;
		_quickSourceBounds = (((object)surfaceCapture != null) ? new PixelRect?(surfaceCapture.Bounds) : selectionBounds);
		_quickText = "";
		_quickContextLabel = "";
		_quickExpires = DateTime.MaxValue;
		if (base.IsVisible)
		{
			Hide();
		}
		UpdateButtons();
		UpdateContext();
		_quickMonitor.Start();
		bool fastStart = _settings.QuickFastStartEnabled;
		if (fastStart)
		{
			// Overlap the TLS warm-up and a context refresh with the Ctrl+C copy instead of running them after it.
			AssistantClient.WarmUp(_settings);
			ConversationContextTracker.Shared.Prefetch();
		}
		try
		{
			// The copy starts (Ctrl+C is sent synchronously) before the popup is shown, so showing it costs no time.
			// WhatsApp reads the selection through UIA3 first; its Ctrl+C fallback lands after the (non-activating) popup.
			Task<string?> textTask = (surfaceCapture?.Text ?? selection) is string known ? Task.FromResult<string?>(known) : CaptureTextAsync(chat.Handle, cancellation, delegate(PixelRect bounds)
				{
					// F1 has no anchor yet: place the popup and locate the message by the selection.
					_quickAnchor ??= bounds;
					_quickSourceBounds ??= bounds;
				});
			if (fastStart)
			{
				QuickWindow.SetState(_quickTarget, "", "Đang lấy nội dung để dịch…", busy: true, canEdit: false, canApply: false, "", showRetry: false, !read);
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
			}
			string text3 = await textTask;
			cancellation.ThrowIfCancellationRequested();
			if (_quickDesktop.Foreground != chat.Handle || !_quickDesktop.IsCurrent(chat))
			{
				return;
			}
			if (string.IsNullOrWhiteSpace(text3))
			{
				QuickWindow.SetState(_quickTarget, "", (_settings.CaptureMode == "clipboard") ? "Clipboard chưa có văn bản. Sao chép tin rồi gọi lại." : "Chưa lấy được đoạn cần dịch. Hãy bôi đen tin nhắn; nếu đang ở ô soạn, đặt con trỏ trong ô rồi dùng Smart Translate.", busy: false, canEdit: false, canApply: false, "", showRetry: true, !read);
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
				return;
			}
			if (MessageText.Count(text3) > 4000)
			{
				QuickWindow.SetState(_quickTarget, "", "Đoạn quá dài để dịch nhanh. Chọn dưới 4.000 ký tự rồi thử lại.", busy: false, canEdit: false, canApply: false, "", showRetry: false, !read);
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
				return;
			}
			_quickSourceText = text3;
			uint clipboardSequence = _quickDesktop.ClipboardSequence;
			AppSettings requestSettings = _settings.Clone();
			string text4 = (read ? (_settings.ReadSourceLanguage ?? "auto") : _settings.WriteSourceLanguage);
			string cacheKey = TranslationCache.KeyFor(chat.Handle, chat.AppId, "translate", text3, text4, _quickTarget, requestSettings.Tone, read ? "incoming" : "outgoing", requestSettings.GlossaryText);
			TranslationCache.Entry cached = ((forceRefresh || !requestSettings.ResultCacheEnabled) ? null : TranslationCache.Shared.TryGet(cacheKey));
			if ((object)cached == null && !forceRefresh && read)
			{
				cached = Pretranslator.Shared.TryMatch(chat, text3, text4, _quickTarget, requestSettings.Tone, requestSettings.GlossaryText);
				Task<TranslationCache.Entry> task = (((object)cached == null) ? Pretranslator.Shared.InflightFor(chat, text3, text4, _quickTarget, requestSettings.Tone, requestSettings.GlossaryText) : null);
				if (task != null)
				{
					QuickWindow.SetState(_quickTarget, "", "Đang dịch sẵn tin này…", busy: true, canEdit: false, canApply: false, "", showRetry: false, !read);
					QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
					try
					{
						cached = await task.WaitAsync(TimeSpan.FromSeconds(12.0), cancellation);
					}
					catch (TimeoutException)
					{
						cached = null;
					}
				}
			}
			ChatContextSnapshot chatContextSnapshot;
			if ((object)cached != null)
			{
				chatContextSnapshot = cached.Context;
			}
			else
			{
				QuickWindow.SetState(_quickTarget, "", "Đang lấy nội dung để dịch…", busy: true, canEdit: false, canApply: false, "", showRetry: false, !read);
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
				chatContextSnapshot = await _captureContext(chat, text3, _quickSourceBounds, _quickCursor, requestSettings, cancellation, read ? "incoming" : "outgoing");
			}
			cancellation.ThrowIfCancellationRequested();
			if (_quickDesktop.Foreground != chat.Handle || !_quickDesktop.IsCurrent(chat))
			{
				return;
			}
			_quickContextLabel = (((object)cached == null) ? QuickContextLabel(chatContextSnapshot) : (cached.Pretranslated ? (QuickContextLabel(cached.Context) + " · dịch sẵn khi tin đến") : (string.IsNullOrWhiteSpace(cached.ContextLabel) ? "Đã dịch trước" : (cached.ContextLabel + " · đã dịch trước"))));
			DiagnosticLog.Info("quick.context", $"app={chat.AppId} direction={quickDirection} source={chatContextSnapshot.Source} confidence={chatContextSnapshot.Confidence} count={chatContextSnapshot.Messages.Count} profile={((chatContextSnapshot.Profile != null) ? "yes" : "no")} cache={(((object)cached == null) ? (forceRefresh ? "bypass" : "miss") : (cached.Pretranslated ? "pretranslated" : "hit"))}");
			SetMode(read);
			InputBox.Text = text3;
			CurrentSession.Context = chatContextSnapshot;
			SourceCombo.SelectedValue = text4;
			TargetCombo.SelectedValue = _quickTarget;
			ToneCombo.SelectedValue = _settings.Tone;
			AssistantRequest arg = new AssistantRequest("translate", text3, text4, _quickTarget, "auto", _settings.Tone, chatContextSnapshot, read ? "incoming" : "outgoing");
			AssistantResult assistantResult;
			if ((object)cached != null)
			{
				assistantResult = cached.Result;
			}
			else
			{
				string waitingStatus = (chatContextSnapshot.HasUsableContext ? "Đang dịch với ngữ cảnh hội thoại…" : "Đang dịch…");
				QuickWindow.SetState(_quickTarget, "", waitingStatus, busy: true, canEdit: false, canApply: false, _quickContextLabel, showRetry: false, !read);
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
				if (_sendStreaming != null && requestSettings.StreamingEnabled && requestSettings.ConnectionMode != "gateway")
				{
					bool streamFinished = false;
					Progress<string> arg2 = new Progress<string>(delegate(string text6)
					{
						if (!streamFinished && !cancellation.IsCancellationRequested && _quickBusy && _quickChat == chat)
						{
							QuickWindow.SetPartial(text6, waitingStatus);
						}
					});
					try
					{
						assistantResult = await _sendStreaming(requestSettings, arg, arg2, cancellation);
					}
					finally
					{
						streamFinished = true;
					}
				}
				else
				{
					assistantResult = await _sendRequest(requestSettings, arg, cancellation);
				}
				cancellation.ThrowIfCancellationRequested();
				if (requestSettings.ResultCacheEnabled)
				{
					TranslationCache.Shared.Put(cacheKey, new TranslationCache.Entry(assistantResult, chatContextSnapshot, _quickContextLabel));
				}
			}
			cancellation.ThrowIfCancellationRequested();
			_quickText = assistantResult.Result;
			if (requestSettings.UseTranslationMemory)
			{
				ConversationContextTracker.Shared.RecordTranslation(chat, text3, assistantResult.Result, read ? "incoming" : "outgoing");
			}
			if (requestSettings.UseContactMemory)
			{
				ConversationContextTracker.ChatContact chatContact = ConversationContextTracker.Shared.ContactFor(chat);
				if ((object)chatContact != null)
				{
					ContactMemory.Shared.Record(chatContact.Key, new ContactExchange(read ? "incoming" : "outgoing", text3, assistantResult.Result));
				}
			}
			ResultBox.Text = assistantResult.Result;
			ResultLabel.Text = "Bản dịch";
			_detectedLanguage = assistantResult.DetectedLanguage;
			DetectedText.Text = ((_detectedLanguage == "und") ? "" : ("Nguồn: " + LanguageCatalog.Find(_detectedLanguage).Name));
			ShowReplies(Array.Empty<string>());
			SaveCurrentSession();
			bool flag = !read && (_quickCapture?.CanReplace ?? false);
			bool showApply = flag;
			bool flag2 = clipboardSequence == _quickDesktop.ClipboardSequence;
			int num;
			if (flag)
			{
				ChatTextCapture quickCapture = _quickCapture;
				num = (((object)quickCapture != null && quickCapture.Origin == ChatTextOrigin.Draft) ? 1 : 0);
			}
			else
			{
				num = 0;
			}
			bool flag3 = (byte)num != 0;
			string status;
			if (_settings.FastReplaceOutgoing && flag3 && flag2 && _quickDesktop.Foreground == chat.Handle && _quickDesktop.IsCurrent(chat))
			{
				QuickInsertResult quickInsertResult = await _quickInsert.TryReplaceAsync(_quickCapture, _quickText, cancellation);
				DiagnosticLog.Info("quick.insert.auto", $"app={chat.AppId} result={quickInsertResult} origin={_quickCapture.Origin}");
				showApply = false;
				status = InsertStatus(quickInsertResult, automatic: true);
				if (quickInsertResult != QuickInsertResult.Replaced && quickInsertResult != QuickInsertResult.TextChanged && quickInsertResult != QuickInsertResult.FocusChanged && _settings.AutoCopyQuickResult && clipboardSequence == _quickDesktop.ClipboardSequence)
				{
					status = ((await WriteQuickClipboardAsync(cancellation, clipboardSequence, chat)) ? (status + " · Đã sao chép để bạn có thể Ctrl+V.") : status);
				}
			}
			else
			{
				QuickCopyDecision quickCopyDecision = QuickCopyPolicy.Decide(_settings.AutoCopyQuickResult, cancellation.IsCancellationRequested, chat.Handle, _quickDesktop.Foreground, clipboardSequence, _quickDesktop.ClipboardSequence);
				string text5 = ((quickCopyDecision == QuickCopyDecision.Copy && _quickDesktop.IsCurrent(chat)) ? ((await WriteQuickClipboardAsync(cancellation, clipboardSequence, chat)) ? "Đã sao chép · Ctrl+V để dán" : "Chưa sao chép được. Bấm Sao chép.") : (quickCopyDecision switch
				{
					QuickCopyDecision.ClipboardChanged => "Clipboard vừa thay đổi nên MSTrans giữ nguyên nội dung bạn mới sao chép.", 
					QuickCopyDecision.FocusChanged => "Đã dịch; cửa sổ chat đã đổi nên MSTrans không tự chèn hoặc sửa clipboard.", 
					_ => flag ? "Đã dịch · có thể thay trực tiếp vào ô chat hoặc sao chép." : "Đã dịch · bấm Sao chép để dán.", 
				}));
				status = text5;
			}
			QuickWindow.SetState(_quickTarget, _quickText, status, busy: false, canEdit: true, showApply, _quickContextLabel, showRetry: false, !read);
			ApplyQuickChecks(text3, _quickText, read);
			if (_quickDesktop.Foreground == chat.Handle && _quickDesktop.IsCurrent(chat))
			{
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
			}
			Status(status);
		}
		catch (OperationCanceledException error)
		{
			DiagnosticLog.Error("quick.cancelled", error, $"app={chat.AppId} direction={quickDirection} user_cancelled={cancellation.IsCancellationRequested}");
			QuickWindow.SetState(_quickTarget, "", cancellation.IsCancellationRequested ? "Đã hủy dịch." : "Dịch vụ hết thời gian chờ. Bấm Thử lại.", busy: false, canEdit: false, canApply: false, _quickContextLabel, !cancellation.IsCancellationRequested, !read);
		}
		catch (Exception ex2)
		{
			DiagnosticLog.Error("quick.failed", ex2, "app=" + chat.AppId + " direction=" + quickDirection);
			QuickWindow.SetState(_quickTarget, "", (ex2 is HttpRequestException) ? "Không kết nối được. Kiểm tra Internet rồi bấm Thử lại." : ex2.Message, busy: false, canEdit: false, canApply: false, _quickContextLabel, showRetry: true, !read);
			if (NeedsSettings(ex2))
			{
				QuickWindow.ShowSettingsAction();
			}
			if (_quickDesktop.Foreground == chat.Handle && _quickDesktop.IsCurrent(chat))
			{
				QuickWindow.ShowAt(chat, _quickCursor, _quickAnchor);
			}
		}
		finally
		{
			_quickCancellation?.Dispose();
			_quickCancellation = null;
			_quickBusy = false;
			_quickExpires = DateTime.UtcNow.AddSeconds(18.0);
			UpdateButtons();
			QuickResultWindow quickWindow = _quickWindow;
			if (quickWindow == null || !quickWindow.IsVisible)
			{
				_quickMonitor.Stop();
			}
			DiagnosticLog.Info("quick.end", $"app={chat.AppId} direction={quickDirection} ms={quickTimer.ElapsedMilliseconds} has_result={!string.IsNullOrWhiteSpace(_quickText)}");
		}
	}

	private static string InsertStatus(QuickInsertResult result, bool automatic)
	{
		return result switch
		{
			QuickInsertResult.Replaced => automatic ? "Đã thay bản dịch vào ô chat · chưa gửi" : "Đã thay vào ô chat · MSTrans không tự gửi", 
			QuickInsertResult.TextChanged => "Bạn đã sửa nội dung trong lúc dịch nên MSTrans không thay text cũ.", 
			QuickInsertResult.FocusChanged => "Ô chat đã đổi focus nên MSTrans không chèn để tránh sửa nhầm.", 
			QuickInsertResult.Unsupported => "App chat không cho thay trực tiếp an toàn; dùng Sao chép rồi Ctrl+V.", 
			QuickInsertResult.ClipboardBusy => "Clipboard đang bận; chưa thể thay đoạn đã chọn.", 
			QuickInsertResult.ClipboardChanged => "Clipboard vừa thay đổi; MSTrans đã dừng để tránh dán nhầm nội dung.", 
			_ => "Chưa thay được vào ô chat; dùng Sao chép rồi Ctrl+V.", 
		};
	}

	private async Task<bool> WriteQuickClipboardAsync(CancellationToken token, uint? expected = null, ChatWindowInfo? chat = null)
	{
		for (int attempt = 0; attempt < 4; attempt++)
		{
			token.ThrowIfCancellationRequested();
			if (string.IsNullOrWhiteSpace(_quickText))
			{
				return false;
			}
			if (expected.HasValue && (expected.GetValueOrDefault() != _quickDesktop.ClipboardSequence || (object)chat == null || _quickDesktop.Foreground != chat.Handle || !_quickDesktop.IsCurrent(chat)))
			{
				return false;
			}
			try
			{
				_quickDesktop.SetClipboardText(_quickText);
				return true;
			}
			catch (Exception error)
			{
				if (attempt == 3)
				{
					DiagnosticLog.Error("clipboard.write.failed", error, "surface=quick");
				}
				if (attempt < 3)
				{
					await Task.Delay(40, token);
				}
			}
		}
		return false;
	}

	private async void CopyQuick()
	{
		if (!_quickBusy && !string.IsNullOrWhiteSpace(_quickText))
		{
			bool flag = await WriteQuickClipboardAsync(CancellationToken.None);
			if (!_exiting)
			{
				_quickWindow?.SetStatus(flag ? "Đã sao chép · Ctrl+V để dán" : "Clipboard đang bận. Hãy thử lại.");
				_quickExpires = DateTime.UtcNow.AddSeconds(18.0);
			}
		}
	}

	private async void ApplyQuick()
	{
		if (_quickBusy || _quickApplying || string.IsNullOrWhiteSpace(_quickText))
		{
			return;
		}
		ChatTextCapture quickCapture = _quickCapture;
		if ((object)quickCapture == null || !quickCapture.CanReplace)
		{
			return;
		}
		_quickApplying = true;
		_quickApplyCancellation = new CancellationTokenSource();
		CancellationToken token = _quickApplyCancellation.Token;
		QuickWindow.SetApplyBusy(busy: true, "Đang xác minh ô soạn trước khi thay…");
		try
		{
			QuickInsertResult quickInsertResult = await _quickInsert.TryReplaceAsync(_quickCapture, _quickText, token);
			token.ThrowIfCancellationRequested();
			DiagnosticLog.Info("quick.insert", $"app={_quickCapture.Chat.AppId} result={quickInsertResult} origin={_quickCapture.Origin}");
			bool keepAvailable = (uint)(quickInsertResult - 4) <= 2u;
			if (_quickWindow?.IsVisible ?? false)
			{
				string status = ((quickInsertResult == QuickInsertResult.Replaced && _quickCapture.Origin == ChatTextOrigin.Selection) ? "Đã thay đoạn chọn · bản dịch đang ở clipboard · chưa gửi" : InsertStatus(quickInsertResult, automatic: false));
				QuickWindow.SetApplyStatus(status, keepAvailable);
			}
			_quickExpires = DateTime.UtcNow.AddSeconds((quickInsertResult == QuickInsertResult.Replaced) ? 8 : 18);
		}
		catch (OperationCanceledException)
		{
			DiagnosticLog.Info("quick.insert.cancelled");
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("quick.insert.failed", error);
			if (_quickWindow?.IsVisible ?? false)
			{
				_quickWindow.SetApplyStatus("Không thể thay trực tiếp lúc này. Bản dịch vẫn còn để bạn Sao chép.", keepAvailable: true);
			}
			_quickExpires = DateTime.UtcNow.AddSeconds(18.0);
		}
		finally
		{
			_quickApplyCancellation?.Dispose();
			_quickApplyCancellation = null;
			_quickApplying = false;
		}
	}

	private void RetryQuick()
	{
		if (!_quickBusy && (object)_quickChat != null && _quickDesktop.Foreground == _quickChat.Handle && _quickDesktop.IsCurrent(_quickChat))
		{
			ChatWindowInfo quickChat = _quickChat;
			bool quickRead = _quickRead;
			string quickSourceText = _quickSourceText;
			PixelRect? quickSourceBounds = _quickSourceBounds;
			ChatTextCapture quickCapture = _quickCapture;
			_quickWindow?.Hide();
			_quickForceRefresh = true;
			if (!string.IsNullOrWhiteSpace(quickSourceText))
			{
				TranslateQuickAsync(quickChat, quickRead, quickSourceText, quickSourceBounds, quickCapture);
			}
			else
			{
				TranslateQuickAsync(quickChat, quickRead);
			}
		}
	}

	private void QuickMonitor_Tick(object? sender, EventArgs e)
	{
		if ((object)_quickChat == null || _quickDesktop.Foreground != _quickChat.Handle || !_quickDesktop.IsCurrent(_quickChat))
		{
			_quickWindow?.Hide();
			if (!_quickBusy)
			{
				_quickMonitor.Stop();
			}
			return;
		}
		QuickResultWindow quickWindow = _quickWindow;
		if (quickWindow != null && quickWindow.IsMouseOver)
		{
			if (!_quickBusy)
			{
				_quickExpires = DateTime.UtcNow.AddSeconds(4.0);
			}
		}
		else if (DateTime.UtcNow >= _quickExpires)
		{
			_quickWindow?.Hide();
			if (!_quickBusy)
			{
				_quickMonitor.Stop();
			}
		}
	}

	private void DismissQuick()
	{
		_quickCancellation?.Cancel();
		_meaningCancellation?.Cancel();
		_quickApplyCancellation?.Cancel();
		_quickWindow?.Hide();
		if (!_quickBusy)
		{
			_quickMonitor.Stop();
		}
	}

	private void UpdateContext()
	{
		ContextText.Text = (((object)_attachedChat == null) ? ("Dịch khi nhắn tin · v" + AppIdentity.DisplayVersion) : ("Đang dùng với " + _attachedChat.Label + " · v" + AppIdentity.DisplayVersion));
	}

	private void ApplyCompactMode()
	{
		bool compactMode = _settings.CompactMode;
		base.MinWidth = (compactMode ? 450 : 510);
		base.MinHeight = (compactMode ? 500 : 560);
		base.Width = (compactMode ? _settings.CompactWidth : _settings.Width);
		base.Height = (compactMode ? _settings.CompactHeight : _settings.Height);
		MainRoot.Margin = (compactMode ? new Thickness(12.0) : new Thickness(18.0, 16.0, 18.0, 16.0));
		ShortcutCard.Visibility = (compactMode ? Visibility.Collapsed : Visibility.Visible);
		ModeHint.Visibility = (compactMode ? Visibility.Collapsed : Visibility.Visible);
		ModeHint.ToolTip = ModeHint.Text;
		ReadTabButton.ToolTip = "Bôi đen hoặc sao chép tin trong app chat rồi gọi thanh dịch / phím tắt.";
		WriteTabButton.ToolTip = "Viết bản nháp, xem bản dịch rồi sao chép trở lại chat.";
		Border inputCard = InputCard;
		Thickness thickness = (ResultCard.Padding = new Thickness(compactMode ? 10 : 14));
		Thickness padding = thickness;
		inputCard.Padding = padding;
		InputCard.Margin = new Thickness(0.0, 0.0, 0.0, compactMode ? 8 : 13);
		InputBox.Height = (compactMode ? 75 : 95);
		ResultBox.Height = (compactMode ? 85 : 95);
		CompactButton.Content = (compactMode ? "Mở rộng" : "Thu gọn");
	}

	private void Compact_Click(object sender, RoutedEventArgs args)
	{
		SavePlacement();
		if (base.WindowState == WindowState.Maximized)
		{
			base.WindowState = WindowState.Normal;
		}
		_settings.CompactMode = !_settings.CompactMode;
		ApplyCompactMode();
		SavePreferences();
		if ((object)_attachedChat != null)
		{
			ShowWindow();
		}
	}

	private void SetMode(bool readMode)
	{
		if (!_modeInitialized || _readMode != readMode)
		{
			if (_modeInitialized)
			{
				SaveCurrentSession();
			}
			_switchingMode = true;
			try
			{
				_readMode = readMode;
				_modeInitialized = true;
				DraftSession currentSession = CurrentSession;
				SourceCombo.SelectedValue = currentSession.Source;
				TargetCombo.SelectedValue = currentSession.Target;
				ToneCombo.SelectedValue = currentSession.Tone;
				InputBox.Text = currentSession.Input;
				ResultBox.Text = currentSession.Result;
				ResultLabel.Text = currentSession.Label;
				_detectedLanguage = currentSession.Detected;
				DetectedText.Text = ((currentSession.Detected == "und") ? "" : ("Nguồn: " + LanguageCatalog.Find(currentSession.Detected).Name));
				ShowReplies(currentSession.Suggestions);
			}
			finally
			{
				_switchingMode = false;
			}
			ReadTabButton.Background = (readMode ? ((System.Windows.Media.Brush)FindResource("AccentBrush")) : ((System.Windows.Media.Brush)FindResource("CardBrush")));
			WriteTabButton.Background = (readMode ? ((System.Windows.Media.Brush)FindResource("CardBrush")) : ((System.Windows.Media.Brush)FindResource("AccentBrush")));
			ReadTabButton.Foreground = (readMode ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(8, 32, 24)) : ((System.Windows.Media.Brush)FindResource("InkBrush")));
			WriteTabButton.Foreground = (readMode ? ((System.Windows.Media.Brush)FindResource("InkBrush")) : new SolidColorBrush(System.Windows.Media.Color.FromRgb(8, 32, 24)));
			InputLabel.Text = (readMode ? "Tin nhắn nhận được" : "Nội dung bạn muốn gửi");
			RewriteButton.Visibility = (readMode ? Visibility.Collapsed : Visibility.Visible);
			SuggestButton.Visibility = ((!readMode) ? Visibility.Collapsed : Visibility.Visible);
			RefreshShortcutHints();
			UpdateButtons();
		}
	}

	private void SaveCurrentSession()
	{
		DraftSession currentSession = CurrentSession;
		currentSession.Input = InputBox.Text;
		currentSession.Result = ResultBox.Text;
		currentSession.Source = (SourceCombo.SelectedItem as Language)?.Code ?? "auto";
		currentSession.Target = (TargetCombo.SelectedItem as Language)?.Code ?? (_readMode ? "vi" : "en");
		currentSession.Tone = (ToneCombo.SelectedItem as ToneChoice)?.Code ?? "natural";
		currentSession.Label = ResultLabel.Text;
		currentSession.Detected = _detectedLanguage;
		currentSession.Suggestions = (from x in ReplyList.Children.OfType<System.Windows.Controls.Button>()
			select (string)x.Tag).ToArray();
	}

	private void RefreshShortcutHints()
	{
		ShortcutHintText.Text = (_settings.SmartTranslateEnabled ? $"Smart  {_settings.SmartShortcut.Display}\nĐọc riêng  {_settings.ReadShortcut.Display}   •   Soạn riêng  {_settings.WriteShortcut.Display}" : ("Đọc  " + _settings.ReadShortcut.Display + "   •   Soạn  " + _settings.WriteShortcut.Display));
		if (_settings.ConversationTranslateEnabled)
		{
			TextBlock shortcutHintText = ShortcutHintText;
			shortcutHintText.Text = shortcutHintText.Text + "\nHội thoại  " + _settings.ConversationShortcut.Display;
		}
		ConnectionBadgeText.Text = (_settings.IsConfigured ? "API key đã lưu" : "Chưa cấu hình AI");
		PasteButton.Content = ((_readMode && _settings.AutoTranslateOnCapture) ? "Dán & dịch" : "Dán clipboard");
		ModeHint.Text = (_readMode ? ((_settings.CaptureMode == "clipboard") ? ("Sao chép tin nhắn trong app chat rồi nhấn " + _settings.ReadShortcut.Display + ".") : ("Bôi đen tin nhắn trong app chat rồi nhấn " + _settings.ReadShortcut.Display + ". Hoặc dùng nút Dán & dịch với tin đã sao chép.")) : (_settings.SmartTranslateEnabled ? $"Đặt con trỏ trong ô soạn rồi nhấn {_settings.SmartShortcut.Display}; MSTrans tự nhận diện tin đi. Hoặc dùng {_settings.WriteShortcut.Display}." : ("Nhấn " + _settings.WriteShortcut.Display + " từ app chat, viết bản nháp rồi dịch. Bản nháp được giữ khi đổi qua lại.")));
	}

	private void ReadTab_Click(object sender, RoutedEventArgs e)
	{
		SetMode(readMode: true);
	}

	private void WriteTab_Click(object sender, RoutedEventArgs e)
	{
		SetMode(readMode: false);
	}

	private void Language_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (_initializing || _switchingMode)
		{
			return;
		}
		if (SourceCombo.SelectedItem is Language language)
		{
			if (_readMode)
			{
				_settings.ReadSourceLanguage = language.Code;
			}
			else
			{
				_settings.WriteSourceLanguage = language.Code;
			}
		}
		if (TargetCombo.SelectedItem is Language language2)
		{
			if (_readMode)
			{
				_settings.ReadTarget = language2.Code;
			}
			else
			{
				_settings.WriteTarget = language2.Code;
			}
		}
		SavePreferences();
		ClearResult();
	}

	private void Tone_SelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_initializing && !_switchingMode && ToneCombo.SelectedItem is ToneChoice toneChoice)
		{
			_settings.Tone = toneChoice.Code;
			SavePreferences();
			ClearResult();
		}
	}

	private void SavePreferences()
	{
		try
		{
			_saveSettings(_settings);
		}
		catch
		{
			Status("Không lưu được cài đặt trên máy. Kiểm tra quyền ghi của tài khoản Windows.");
		}
	}

	private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (InputCount == null)
		{
			return;
		}
		if (MessageText.Count(InputBox.Text) > 4000)
		{
			int caretIndex = InputBox.CaretIndex;
			InputBox.Text = MessageText.Limit(InputBox.Text);
			InputBox.CaretIndex = Math.Min(caretIndex, InputBox.Text.Length);
			_inputTruncated = true;
			Status("Giới hạn 4.000 ký tự. Hãy chia tin nhắn dài thành các phần.");
			return;
		}
		InputCount.Text = $"{MessageText.Count(InputBox.Text)}/4.000";
		if (!_switchingMode)
		{
			_inputTruncated = false;
			CurrentSession.Input = InputBox.Text;
			CurrentSession.Context = ChatContextSnapshot.Empty;
			ClearResult();
			UpdateButtons();
		}
	}

	private void ResultBox_TextChanged(object sender, TextChangedEventArgs e)
	{
		if (!_switchingMode && ResultBox != null)
		{
			CurrentSession.Result = ResultBox.Text;
		}
		UpdateButtons();
	}

	private bool PasteClipboard()
	{
		try
		{
			if (!System.Windows.Clipboard.ContainsText())
			{
				Status("Clipboard chưa có tin nhắn văn bản. Hãy sao chép tin nhắn trước.");
				return false;
			}
			string text = System.Windows.Clipboard.GetText().Trim();
			if (text.Length == 0)
			{
				Status("Clipboard chưa có tin nhắn văn bản.");
				return false;
			}
			InputBox.Text = MessageText.Limit(text);
			InputBox.CaretIndex = InputBox.Text.Length;
			_inputTruncated = MessageText.Count(text) > 4000;
			if (_inputTruncated)
			{
				Status("Tin dài hơn 4.000 ký tự; đã lấy phần đầu. Xem lại trước khi dịch.");
			}
			return true;
		}
		catch
		{
			Status("Không đọc được clipboard lúc này. Hãy thử sao chép lại.");
			return false;
		}
	}

	private void Paste_Click(object sender, RoutedEventArgs e)
	{
		if (PasteClipboard() && _readMode && _settings.AutoTranslateOnCapture && !_inputTruncated)
		{
			RunActionAsync("translate");
		}
	}

	private void Clear_Click(object sender, RoutedEventArgs e)
	{
		InputBox.Clear();
		InputBox.Focus();
	}

	private void Translate_Click(object sender, RoutedEventArgs e)
	{
		RunActionAsync("translate");
	}

	private void Rewrite_Click(object sender, RoutedEventArgs e)
	{
		RunActionAsync("rewrite");
	}

	private void Suggest_Click(object sender, RoutedEventArgs e)
	{
		RunActionAsync("reply");
	}

	private async Task RunActionAsync(string action)
	{
		if (_busy || _capturing)
		{
			return;
		}
		string text = InputBox.Text.Trim();
		if (text.Length == 0)
		{
			Status("Hãy nhập hoặc dán tin nhắn trước.");
			InputBox.Focus();
			return;
		}
		if (!(SourceCombo.SelectedItem is Language language) || !(TargetCombo.SelectedItem is Language language2) || SourceCombo.Text != language.Name || TargetCombo.Text != language2.Name)
		{
			Status("Hãy chọn ngôn ngữ trong danh sách.");
			return;
		}
		if (!_settings.IsConfigured)
		{
			Status("Hãy nhập OpenAI API key trong Cài đặt.");
			OpenSettings();
			return;
		}
		string text2 = (LanguageCatalog.All.Any((Language x) => x.Code == _detectedLanguage) ? _detectedLanguage : language.Code);
		if (text2 == "auto" || text2 == "und")
		{
			text2 = "auto";
		}
		string direction = (_readMode ? "incoming" : "outgoing");
		AssistantRequest arg = new AssistantRequest(action, text, language.Code, language2.Code, text2, (ToneCombo.SelectedItem as ToneChoice)?.Code ?? "natural", CurrentSession.Context, direction);
		_busy = true;
		_requestCancellation = new CancellationTokenSource();
		UpdateButtons();
		Status((action == "reply") ? "Đang tạo câu trả lời…" : "Đang xử lý tin nhắn…");
		try
		{
			AssistantResult assistantResult = await _sendRequest(_settings, arg, _requestCancellation.Token);
			_requestCancellation.Token.ThrowIfCancellationRequested();
			if (action == "reply" && assistantResult.Suggestions.Count != 3)
			{
				throw new InvalidOperationException("AI chưa tạo đủ ba câu trả lời. Hãy thử lại.");
			}
			_detectedLanguage = assistantResult.DetectedLanguage;
			ResultBox.Text = assistantResult.Result;
			TextBlock resultLabel = ResultLabel;
			string text3 = ((action == "reply") ? "Câu trả lời đã chọn" : ((!(action == "rewrite")) ? "Bản dịch" : "Bản viết lại"));
			resultLabel.Text = text3;
			DetectedText.Text = ((_detectedLanguage == "und") ? "" : ("Nguồn: " + LanguageCatalog.Find(_detectedLanguage).Name));
			MainWindow mainWindow = this;
			IReadOnlyList<string> suggestions = ((action == "reply") ? assistantResult.Suggestions : Array.Empty<string>());
			mainWindow.ShowReplies(suggestions);
			SaveCurrentSession();
			base.Dispatcher.BeginInvoke((Action)delegate
			{
				BodyScroll.ScrollToEnd();
			});
			Status("Đã xong. Ứng dụng không tự gửi tin nhắn.");
		}
		catch (OperationCanceledException)
		{
			Status((_requestCancellation?.IsCancellationRequested ?? false) ? "Đã hủy yêu cầu. Bạn có thể sửa nội dung và thử lại." : "Dịch vụ chưa trả lời trong thời gian chờ. Hãy thử lại; key vẫn được lưu.");
		}
		catch (Exception ex2)
		{
			bool flag = ((ex2 is HttpRequestException || ex2 is TaskCanceledException) ? true : false);
			Status(flag ? "Không kết nối được dịch vụ AI. Kiểm tra Internet và thử lại." : ex2.Message);
		}
		finally
		{
			_requestCancellation?.Dispose();
			_requestCancellation = null;
			_busy = false;
			UpdateButtons();
		}
	}

	private void ShowReplies(IReadOnlyList<string> suggestions)
	{
		ReplyList.Children.Clear();
		ReplyArea.Visibility = ((suggestions.Count == 0) ? Visibility.Collapsed : Visibility.Visible);
		foreach (string suggestion in suggestions)
		{
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = new TextBlock
				{
					Text = suggestion,
					TextWrapping = TextWrapping.Wrap,
					MaxWidth = 430.0
				},
				HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
				Margin = new Thickness(0.0, 0.0, 0.0, 7.0),
				Tag = suggestion,
				MaxWidth = 460.0
			};
			button.Click += delegate
			{
				ResultBox.Text = (string)button.Tag;
				Status("Đã chọn câu trả lời. Hãy đọc lại trước khi gửi.");
			};
			ReplyList.Children.Add(button);
		}
	}

	private void ClearResult()
	{
		if (ResultBox != null && ReplyArea != null)
		{
			ResultBox.Clear();
			DetectedText.Text = "";
			_detectedLanguage = "und";
			ReplyArea.Visibility = Visibility.Collapsed;
			ReplyList.Children.Clear();
			CurrentSession.Result = "";
			CurrentSession.Detected = "und";
			CurrentSession.Suggestions = Array.Empty<string>();
			UpdateButtons();
		}
	}

	private void UpdateButtons()
	{
		if (TranslateButton != null && InputBox != null && ResultBox != null && CopyButton != null && BackButton != null && SettingsButton != null)
		{
			bool flag = _busy || _capturing || _quickBusy;
			bool flag2 = !string.IsNullOrWhiteSpace(InputBox.Text);
			TranslateButton.IsEnabled = !flag && flag2;
			RewriteButton.IsEnabled = !flag && flag2;
			SuggestButton.IsEnabled = !flag && flag2;
			CopyButton.IsEnabled = !flag && !string.IsNullOrWhiteSpace(ResultBox.Text);
			BackButton.IsEnabled = CopyButton.IsEnabled;
			ReadTabButton.IsEnabled = !flag;
			WriteTabButton.IsEnabled = !flag;
			SourceCombo.IsEnabled = !flag;
			TargetCombo.IsEnabled = !flag;
			ToneCombo.IsEnabled = !flag;
			InputBox.IsEnabled = !flag;
			ResultBox.IsEnabled = !flag;
			PasteButton.IsEnabled = !flag;
			ClearButton.IsEnabled = !flag;
			SettingsButton.IsEnabled = !flag;
			ReplyList.IsEnabled = !flag;
			if (BusyProgress != null)
			{
				BusyProgress.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			}
			if (CancelButton != null)
			{
				CancelButton.Visibility = ((!_busy) ? Visibility.Collapsed : Visibility.Visible);
			}
		}
	}

	private bool CopyResult()
	{
		if (string.IsNullOrWhiteSpace(ResultBox.Text))
		{
			return false;
		}
		try
		{
			System.Windows.Clipboard.SetText(ResultBox.Text);
			Status("Đã sao chép. Dán vào ô chat và tự quyết định gửi.");
			return true;
		}
		catch
		{
			Status("Không ghi được clipboard. Hãy thử lại.");
			return false;
		}
	}

	private void Copy_Click(object sender, RoutedEventArgs e)
	{
		CopyResult();
	}

	private void Back_Click(object sender, RoutedEventArgs e)
	{
		if (!CopyResult())
		{
			return;
		}
		nint returnWindow = _returnWindow;
		SavePlacement();
		Hide();
		if (returnWindow != IntPtr.Zero)
		{
			GetWindowThreadProcessId(returnWindow, out var processId);
			if (!IsWindow(returnWindow) || processId != _returnProcess || !SetForegroundWindow(returnWindow))
			{
				ShowWindow();
				Status("Đã sao chép. Windows chưa cho trở lại cửa sổ chat; dùng Alt+Tab rồi Ctrl+V.");
			}
		}
	}

	private void Settings_Click(object sender, RoutedEventArgs e)
	{
		OpenSettings();
	}

	// Errors that only a settings change can fix (key, quota, gateway, model access): offer Settings instead of Retry.
	private static bool NeedsSettings(Exception error)
	{
		if (error is not InvalidOperationException)
		{
			return false;
		}
		string message = error.Message;
		return message.Contains("API key", StringComparison.OrdinalIgnoreCase) || message.Contains("Cài đặt", StringComparison.Ordinal) || message.Contains("hạn mức", StringComparison.Ordinal) || message.Contains("quyền", StringComparison.Ordinal);
	}

	private void OpenSettings()
	{
		if (_settingsOpen || _busy || _capturing || _quickBusy || _quickApplying || ConversationBusy)
		{
			return;
		}
		_conversationWindow?.Close();
		DismissQuick();
		SavePlacement();
		_settingsOpen = true;
		try
		{
			UnregisterBindings();
			Func<ShortcutBinding, ShortcutBinding, ShortcutBinding, bool, string> activateShortcuts = (_safeMode ? ((Func<ShortcutBinding, ShortcutBinding, ShortcutBinding, bool, string>)((ShortcutBinding _, ShortcutBinding _, ShortcutBinding _, bool _) => (string)null)) : new Func<ShortcutBinding, ShortcutBinding, ShortcutBinding, bool, string>(RegisterBindings));
			SettingsWindow obj = new SettingsWindow(_settings, activateShortcuts, _saveSettings, null, UnregisterBindings, _safeMode ? ((Func<AppSettings, string>)((AppSettings _) => (string)null)) : new Func<AppSettings, string>(RegisterAllBindings))
			{
				Owner = this
			};
			bool valueOrDefault = obj.ShowDialog() == true;
			AppSettings savedSettings = obj.SavedSettings;
			if (savedSettings != null)
			{
				bool num = _settings.CompactMode != savedSettings.CompactMode;
				_settings = savedSettings;
				ApplyOptimizationSideEffects();
				if (num)
				{
					ApplyCompactMode();
				}
				RefreshShortcutHints();
				Status(_settings.IsConfigured ? "API key đã lưu. Lần sau mở app sẽ tự dùng lại." : "Đã lưu cài đặt. Mở Kết nối AI để nhập API key khi cần dịch.");
			}
			_hotkeyError = (_safeMode ? "Chế độ an toàn đang bật; khởi động lại bình thường để dùng phím tắt/Smart Translate." : (valueOrDefault ? null : RegisterAllBindings(_settings)));
			if (_hotkeyError != null)
			{
				Status(_hotkeyError);
			}
		}
		finally
		{
			_settingsOpen = false;
		}
	}

	private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			if (_busy)
			{
				_requestCancellation?.Cancel();
			}
			else
			{
				SavePlacement();
				Hide();
			}
			e.Handled = true;
		}
		else if (e.Key == Key.Return && Keyboard.Modifiers == ModifierKeys.Control)
		{
			RunActionAsync("translate");
			e.Handled = true;
		}
	}

	private void Window_Closing(object sender, CancelEventArgs e)
	{
		if (!_exiting)
		{
			SavePlacement();
			e.Cancel = true;
			Hide();
		}
	}

	private void ExitApp()
	{
		_exiting = true;
		_requestCancellation?.Cancel();
		_quickCancellation?.Cancel();
		_quickMonitor.Stop();
		_selectionService?.Dispose();
		ConversationContextTracker.Shared.Dispose();
		Pretranslator.Shared.Dispose();
		ContactMemory.Shared.Dispose();
		TranslationCache.Shared.Clear();
		_quickWindow?.Close();
		_conversationWindow?.Close();
		SavePlacement();
		UnregisterBindings();
		if (_trayIcon != null)
		{
			_trayIcon.Visible = false;
			_trayIcon.Dispose();
		}
		Close();
		System.Windows.Application.Current.Shutdown();
	}

	private void Status(string message)
	{
		StatusText.Text = message;
	}

	private void Cancel_Click(object sender, RoutedEventArgs e)
	{
		_requestCancellation?.Cancel();
		_quickCancellation?.Cancel();
	}

	private void SavePlacement()
	{
		if (base.IsLoaded && !(base.ActualWidth <= 0.0) && base.WindowState == WindowState.Normal)
		{
			if ((object)_attachedChat == null)
			{
				_settings.Left = base.Left;
				_settings.Top = base.Top;
			}
			if (_settings.CompactMode)
			{
				_settings.CompactWidth = base.ActualWidth;
				_settings.CompactHeight = base.ActualHeight;
			}
			else
			{
				_settings.Width = base.ActualWidth;
				_settings.Height = base.ActualHeight;
			}
			SavePreferences();
		}
	}

}
