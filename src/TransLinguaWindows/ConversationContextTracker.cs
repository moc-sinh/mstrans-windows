using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

namespace TransLinguaWindows;

public sealed class ConversationContextTracker : IDisposable
{
	private sealed class TrackedMessage
	{
		public string Speaker = "unknown";

		public string Text = "";

		public string Key = "";
	}

	private sealed class ConversationBuffer
	{
		public readonly List<TrackedMessage> Messages = new List<TrackedMessage>();

		public readonly List<TranslationMemoryEntry> Memory = new List<TranslationMemoryEntry>();

		public string AppId = "";

		public string Title = "";

		public string ContactKey = "";

		public nint Handle;

		public DateTime LastReadUtc;

		public DateTime LastUsedUtc;
	}

	private sealed record VisibleMessage(string Speaker, string Text, string Key);

	public sealed record ChatContact(nint Handle, string AppId, string Title, string Key);

	public const string SourceName = "background_buffer";

	private const int IdleIntervalMs = 1000;

	private const int BaseIntervalMs = 1500;

	private const int MaxIntervalMs = 6000;

	private const int MaxBufferMessages = 120;

	private const int MaxConversations = 8;

	private const int MaxMemoryEntries = 6;

	private const int MaxRowText = 1300;

	private const int MaxNodesPerRow = 400;

	private static readonly TimeSpan ConversationTtl = TimeSpan.FromHours(2.0);

	private static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(3.0);

	private static readonly TimeSpan RefreshBudget = TimeSpan.FromMilliseconds(500.0);

	// With the per-bubble cache a periodic full read only re-confirms what is cached; keep it as a rare safety net.
	private static readonly TimeSpan FullReadEvery = TimeSpan.FromSeconds(60.0);

	private static readonly TimeSpan IdleAfter = TimeSpan.FromSeconds(10.0);

	private DateTime _lastChangeUtc;

	private int _statPolls;

	private long _statPollMs;

	private int _statFull;

	private DateTime _statSince = DateTime.UtcNow;

	private static readonly Regex StatusLine = new Regex("^(đã xem|đã nhận|đã gửi|đang gửi|seen|delivered|sent|sending|read|typing…?|typing\\.\\.\\.|đang soạn tin.*|is typing.*|hôm nay|hôm qua|today|yesterday|tin nhắn mới|new messages?|\\d+ tin nhắn chưa đọc|\\d+ unread messages?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled);

	private readonly object _gate = new object();

	private readonly List<ConversationBuffer> _conversations = new List<ConversationBuffer>();

	private readonly AutoResetEvent _wake = new AutoResetEvent(initialState: false);

	private Thread? _thread;

	private volatile bool _stopping;

	private Func<AppSettings>? _settings;

	private Func<bool>? _available;

	private Action? _chatFocused;

	private TaskCompletionSource<bool>? _refreshRequest;

	private ConversationBuffer? _current;

	private AutomationElement? _container;

	private nint _containerWindow;

	private string _lastSignature = "";

	private DateTime _lastFullReadUtc;

	private nint _lastForeground;

	private ChatWindowInfo? _lastChat;

	private bool _lastTitleFound;

	// Incremental reading (1.10): Chromium UIA costs ~17 ms per node on Zalo, so re-reading the whole
	// message list (hundreds of nodes) took 10-30 s per pass. Each bubble's text is read once and kept
	// by its UIA runtime id; a pass only reads bubbles that are new or changed height.
	private sealed record RowRead(string Text, Rect UnionOffset, double Height);

	private readonly Dictionary<string, RowRead> _rows = new Dictionary<string, RowRead>(StringComparer.Ordinal);

	private HashSet<string> _lastRowKeys = new HashSet<string>(StringComparer.Ordinal);

	private string _titleCache = "";

	private bool _incomplete;

	private string _lastScreenFailure = "";

	private string _readStats = "";

	private readonly WhatsAppWebReader _whatsApp = new WhatsAppWebReader();

	private const int MaxCachedRows = 800;

	private static readonly TimeSpan ReadBudget = TimeSpan.FromMilliseconds(2500.0);

	public static ConversationContextTracker Shared { get; } = new ConversationContextTracker();

	public bool IsRunning
	{
		get
		{
			Thread thread = _thread;
			if (thread != null && thread.IsAlive)
			{
				return !_stopping;
			}
			return false;
		}
	}

	public ChatContact? LastContact
	{
		get
		{
			lock (_gate)
			{
				ConversationBuffer current = _current;
				if (current == null || current.ContactKey.Length == 0)
				{
					return null;
				}
				return new ChatContact(current.Handle, current.AppId, current.Title, current.ContactKey);
			}
		}
	}

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int key);

	public void Start(Func<AppSettings> settings, Func<bool> available, Action? chatFocused = null)
	{
		lock (_gate)
		{
			if (_thread != null)
			{
				return;
			}
			_settings = settings;
			_available = available;
			_chatFocused = chatFocused;
			_stopping = false;
			_thread = new Thread(Run)
			{
				IsBackground = true,
				Name = "MSTrans.ContextTracker",
				Priority = ThreadPriority.BelowNormal
			};
			_thread.SetApartmentState(ApartmentState.MTA);
			_thread.Start();
		}
		DiagnosticLog.Info("context.background.start");
	}

	public void Clear()
	{
		lock (_gate)
		{
			_conversations.Clear();
			_current = null;
		}
		_lastSignature = "";
	}

	public void Dispose()
	{
		_stopping = true;
		_wake.Set();
		Clear();
		TaskCompletionSource<bool> refreshRequest;
		lock (_gate)
		{
			refreshRequest = _refreshRequest;
			_refreshRequest = null;
		}
		refreshRequest?.TrySetResult(result: false);
	}

	public async Task<ChatContextSnapshot> CaptureAsync(ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds, (int X, int Y) cursor, AppSettings settings, CancellationToken cancellationToken, string direction = "unknown")
	{
		bool screen = UsesScreen(chat.AppId, settings);
		if (!IsRunning || !settings.ContextEnabled || (!settings.BackgroundContextEnabled && !screen) || settings.ContextMessageLimit <= 0 || string.IsNullOrWhiteSpace(selectedText) || !ChatWindows.IsCurrent(chat) || ChatWindows.GetForegroundWindow() != chat.Handle)
		{
			return await ChatContextCapture.CaptureAsync(chat, selectedText, selectedBounds, cursor, settings, cancellationToken, direction);
		}
		int limit = ChatContextPolicy.EffectiveMessageLimit(settings);
		int maxCharacters = ChatContextPolicy.EffectiveMaxCharacters(settings);
		Stopwatch timer = Stopwatch.StartNew();
		bool located = false;
		// An incoming message already in the buffer needs no fresh read: its context is what came before it.
		ChatContextSnapshot snapshot = (direction == "outgoing") ? null : FromBuffer(chat, selectedText, direction, limit, out located);
		if (!located && !IsFresh(chat, (direction == "outgoing") ? TimeSpan.FromSeconds(1.5) : FreshFor))
		{
			await RefreshAsync(cancellationToken, screen ? ScreenRefreshBudget : RefreshBudget);
		}
		if (!located)
		{
			snapshot = FromBuffer(chat, selectedText, direction, limit, out located);
		}
		if (!located && !screen && direction != "outgoing" && timer.ElapsedMilliseconds < 250)
		{
			await RefreshAsync(cancellationToken);
			snapshot = FromBuffer(chat, selectedText, direction, limit, out located);
		}
		cancellationToken.ThrowIfCancellationRequested();
		IReadOnlyList<TranslationMemoryEntry> readOnlyList2;
		if (!settings.UseTranslationMemory)
		{
			IReadOnlyList<TranslationMemoryEntry> readOnlyList = Array.Empty<TranslationMemoryEntry>();
			readOnlyList2 = readOnlyList;
		}
		else
		{
			readOnlyList2 = MemoryFor(chat);
		}
		IReadOnlyList<TranslationMemoryEntry> memory = readOnlyList2;
		ContactProfile profile = ProfileFor(chat, settings);
		if ((object)snapshot != null && (located || direction == "outgoing"))
		{
			DiagnosticLog.Info("context.background.hit", $"app={chat.AppId} direction={direction} located={located.ToString().ToLowerInvariant()} count={snapshot.Messages.Count} ms={timer.ElapsedMilliseconds}");
			return ChatContextPolicy.Normalize(snapshot with
			{
				Memory = memory,
				Profile = profile
			}, limit, maxCharacters);
		}
		// The screen reader never falls back to asking Zalo's UI tree: that is what made Zalo stutter.
		ChatContextSnapshot chatContextSnapshot = screen ? new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "selection_only", "low", SpeakerReliable: false) : await ChatContextCapture.CaptureAsync(chat, selectedText, selectedBounds, cursor, settings, cancellationToken, direction);
		if (chatContextSnapshot.HasUsableContext)
		{
			DiagnosticLog.Info("context.background.fallback", $"app={chat.AppId} direction={direction} result=live ms={timer.ElapsedMilliseconds}");
			return chatContextSnapshot with
			{
				Memory = memory,
				Profile = profile
			};
		}
		if ((object)snapshot != null && snapshot.Messages.Count > 0)
		{
			DiagnosticLog.Info("context.background.fallback", $"app={chat.AppId} direction={direction} result=tail ms={timer.ElapsedMilliseconds}");
			return ChatContextPolicy.Normalize(snapshot with
			{
				Confidence = "medium",
				Memory = memory,
				Profile = profile
			}, limit, maxCharacters);
		}
		return chatContextSnapshot with
		{
			Memory = memory,
			Profile = profile
		};
	}

	// Starts a read pass now (e.g. while the selection is being copied) so CaptureAsync finds a fresh buffer.
	public void Prefetch()
	{
		if (IsRunning)
		{
			_ = RefreshAsync(CancellationToken.None);
		}
	}

	public ChatContact? ContactFor(ChatWindowInfo chat)
	{
		lock (_gate)
		{
			ConversationBuffer current = _current;
			if (current == null || current.Handle != chat.Handle || current.ContactKey.Length == 0)
			{
				return null;
			}
			return new ChatContact(current.Handle, current.AppId, current.Title, current.ContactKey);
		}
	}

	private ContactProfile? ProfileFor(ChatWindowInfo chat, AppSettings settings)
	{
		if (!settings.UseContactMemory || settings.ConnectionMode == "gateway")
		{
			return null;
		}
		ChatContact chatContact = ContactFor(chat);
		if ((object)chatContact == null)
		{
			return null;
		}
		try
		{
			ContactProfile contactProfile = ContactMemory.Shared.Get(chatContact.Key);
			return (contactProfile == null || contactProfile.IsEmpty) ? null : contactProfile;
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("contact.get", error);
			return null;
		}
	}

	public ChatContextSnapshot ContextBefore(ChatWindowInfo chat, string text, AppSettings settings, string contactKey)
	{
		ContactProfile contactProfile = null;
		if (settings.UseContactMemory && settings.ConnectionMode != "gateway" && contactKey.Length > 0)
		{
			try
			{
				contactProfile = ContactMemory.Shared.Get(contactKey);
				if (contactProfile != null && contactProfile.IsEmpty)
				{
					contactProfile = null;
				}
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("contact.get", error);
			}
		}
		int num = ChatContextPolicy.EffectiveMessageLimit(settings);
		int maxCharacters = ChatContextPolicy.EffectiveMaxCharacters(settings);
		IReadOnlyList<TranslationMemoryEntry> memory = Array.Empty<TranslationMemoryEntry>();
		ChatContextSnapshot chatContextSnapshot = null;
		lock (_gate)
		{
			ConversationBuffer conversationBuffer = _conversations.FirstOrDefault((ConversationBuffer x) => x.Handle == chat.Handle && x.ContactKey.Length > 0 && x.ContactKey == contactKey);
			if (conversationBuffer != null)
			{
				if (settings.UseTranslationMemory)
				{
					memory = conversationBuffer.Memory.TakeLast(4).ToArray();
				}
				if (settings.ContextEnabled && settings.ContextMessageLimit > 0 && conversationBuffer.Messages.Count > 0)
				{
					chatContextSnapshot = SnapshotFrom(conversationBuffer, text, num, out var located);
					if (!located)
					{
						chatContextSnapshot = null;
					}
				}
			}
		}
		ChatContextSnapshot obj = chatContextSnapshot ?? ChatContextSnapshot.Empty;
		return ChatContextPolicy.Normalize(obj with
		{
			Memory = memory,
			Profile = contactProfile
		}, num, maxCharacters);
	}

	public void RecordTranslation(ChatWindowInfo chat, string source, string translation, string direction)
	{
		if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(translation))
		{
			return;
		}
		lock (_gate)
		{
			ConversationBuffer current = _current;
			if (current != null && current.Handle == chat.Handle)
			{
				TranslationMemoryEntry item = new TranslationMemoryEntry(direction, Truncate(ChatContextPolicy.CleanMessage(source), 400), Truncate(ChatContextPolicy.CleanMessage(translation), 400));
				current.Memory.RemoveAll((TranslationMemoryEntry x) => string.Equals(x.Source, item.Source, StringComparison.Ordinal));
				current.Memory.Add(item);
				if (current.Memory.Count > 6)
				{
					current.Memory.RemoveRange(0, current.Memory.Count - 6);
				}
				current.LastUsedUtc = DateTime.UtcNow;
			}
		}
	}

	public IReadOnlyList<TranslationMemoryEntry> MemoryFor(ChatWindowInfo chat)
	{
		lock (_gate)
		{
			ConversationBuffer current = _current;
			if (current == null || current.Handle != chat.Handle || current.Memory.Count == 0)
			{
				return Array.Empty<TranslationMemoryEntry>();
			}
			return current.Memory.TakeLast(4).ToArray();
		}
	}

	private bool HasBuffer(ChatWindowInfo chat)
	{
		lock (_gate)
		{
			ConversationBuffer current = _current;
			return current != null && current.Handle == chat.Handle && current.Messages.Count > 0;
		}
	}

	private bool IsFresh(ChatWindowInfo chat, TimeSpan within)
	{
		lock (_gate)
		{
			ConversationBuffer current = _current;
			return current != null && current.Handle == chat.Handle && DateTime.UtcNow - current.LastReadUtc < within;
		}
	}

	// OCR of the message column takes ~0.3-0.6 s; give the screen reader room to finish before translating.
	private static readonly TimeSpan ScreenRefreshBudget = TimeSpan.FromMilliseconds(1500.0);

	private Task RefreshAsync(CancellationToken cancellationToken)
	{
		return RefreshAsync(cancellationToken, RefreshBudget);
	}

	private async Task RefreshAsync(CancellationToken cancellationToken, TimeSpan budget)
	{
		TaskCompletionSource<bool> refreshRequest;
		lock (_gate)
		{
			if (_refreshRequest == null)
			{
				_refreshRequest = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			}
			refreshRequest = _refreshRequest;
		}
		_wake.Set();
		await Task.WhenAny(refreshRequest.Task, Task.Delay(budget, cancellationToken));
		cancellationToken.ThrowIfCancellationRequested();
	}

	private ChatContextSnapshot? FromBuffer(ChatWindowInfo chat, string selectedText, string direction, int limit, out bool located)
	{
		located = false;
		lock (_gate)
		{
			ConversationBuffer current = _current;
			if (current == null || current.Handle != chat.Handle || current.Messages.Count == 0)
			{
				return null;
			}
			return SnapshotFrom(current, selectedText, limit, out located);
		}
	}

	private static ChatContextSnapshot SnapshotFrom(ConversationBuffer current, string selectedText, int limit, out bool located)
	{
		int num = FindLast(current.Messages, selectedText);
		located = num >= 0;
		IEnumerable<TrackedMessage> source;
		if (!located)
		{
			IEnumerable<TrackedMessage> messages = current.Messages;
			source = messages;
		}
		else
		{
			source = current.Messages.Take(num);
		}
		ChatContextMessage[] array = (from x in source.TakeLast(limit)
			select new ChatContextMessage(x.Speaker, x.Text)).ToArray();
		int num2 = array.Count((ChatContextMessage x) => x.Speaker != "unknown");
		string confidence = ((array.Length == 0) ? "low" : ((num2 > 0) ? "high" : "medium"));
		current.LastUsedUtc = DateTime.UtcNow;
		return new ChatContextSnapshot(array, "background_buffer", confidence, array.Length != 0 && num2 >= Math.Max(1, array.Length / 2));
	}

	private static int FindLast(List<TrackedMessage> messages, string selectedText)
	{
		string text = Collapse(selectedText);
		if (text.Length == 0)
		{
			return -1;
		}
		for (int num = messages.Count - 1; num >= 0; num--)
		{
			if (string.Equals(Collapse(messages[num].Text), text, StringComparison.OrdinalIgnoreCase))
			{
				return num;
			}
		}
		for (int num2 = messages.Count - 1; num2 >= 0; num2--)
		{
			if (TransLinguaWindows.ChatContextAdapter.ContainsSelection(messages[num2].Text, text))
			{
				return num2;
			}
		}
		for (int num3 = messages.Count - 1; num3 >= 0; num3--)
		{
			string text2 = Collapse(messages[num3].Text);
			if (text2.Length >= 10 && text.Contains(text2, StringComparison.OrdinalIgnoreCase))
			{
				int num4;
				for (num4 = num3; num4 > 0; num4--)
				{
					string text3 = Collapse(messages[num4 - 1].Text);
					if (text3.Length < 2 || !text.Contains(text3, StringComparison.OrdinalIgnoreCase))
					{
						break;
					}
				}
				return num4;
			}
		}
		return -1;
	}

	private void Run()
	{
		int millisecondsTimeout = 1000;
		while (!_stopping)
		{
			_wake.WaitOne(millisecondsTimeout);
			if (_stopping)
			{
				break;
			}
			TaskCompletionSource<bool> refreshRequest;
			lock (_gate)
			{
				refreshRequest = _refreshRequest;
				_refreshRequest = null;
			}
			bool read = false;
			try
			{
				millisecondsTimeout = Tick(refreshRequest != null, out read);
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("context.background.failed", error);
				ResetContainer();
				millisecondsTimeout = 6000;
			}
			refreshRequest?.TrySetResult(read);
		}
		DiagnosticLog.Info("context.background.stop");
	}

	private int Tick(bool forced, out bool read)
	{
		read = false;
		ExpireOld();
		AppSettings appSettings = _settings?.Invoke();
		Func<bool> available = _available;
		bool backgroundOff = appSettings != null && !appSettings.BackgroundContextEnabled;
		if (appSettings == null || !appSettings.ContextEnabled || (backgroundOff && !forced) || appSettings.ContextMessageLimit <= 0 || available == null || !available())
		{
			ResetContainer();
			_lastForeground = IntPtr.Zero;
			return 2000;
		}
		nint foregroundWindow = ChatWindows.GetForegroundWindow();
		if (!ChatWindows.TryGet(foregroundWindow, out ChatWindowInfo info, _lastChat) || (object)info == null)
		{
			_lastChat = null;
			_lastForeground = IntPtr.Zero;
			return 1000;
		}
		if (foregroundWindow != _lastForeground)
		{
			_lastForeground = foregroundWindow;
			// Coming back to the same chat window keeps the located container (validated by EnsureContainer);
			// only a different window needs the 2-5 s search again.
			if (foregroundWindow != _containerWindow)
			{
				ResetContainer();
			}
			try
			{
				_chatFocused?.Invoke();
			}
			catch
			{
			}
		}
		_lastChat = info;
		if (!forced && (GetAsyncKeyState(1) & 0x8000) != 0)
		{
			return 400;
		}
		if (UsesScreen(info.AppId, appSettings))
		{
			return TickScreen(info, forced, out read);
		}
		if (backgroundOff)
		{
			return 2000;
		}
		if (info.AppId == "whatsapp" && appSettings.WhatsAppDeepReadEnabled)
		{
			return TickWhatsApp(info, forced, out read);
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		AutomationElement automationElement = EnsureContainer(info);
		if ((object)automationElement == null)
		{
			return 3000;
		}
		try
		{
			// Cheap poll first (rect + runtime id, no live element references); the full children
			// request is fetched only when something changed. Polling every 1.5 s with the full
			// request kept MSTrans at ~14 % of a core while idle in Zalo.
			long pollStart = stopwatch.ElapsedMilliseconds;
			string text = TailSignature(automationElement);
			_statPolls++;
			_statPollMs += stopwatch.ElapsedMilliseconds - pollStart;
			if (DateTime.UtcNow - _statSince > TimeSpan.FromSeconds(30.0))
			{
				DiagnosticLog.Info("context.background.stats", $"app={info.AppId} polls={_statPolls} poll_avg_ms={_statPollMs / Math.Max(1, _statPolls)} full={_statFull}");
				_statPolls = 0;
				_statPollMs = 0;
				_statFull = 0;
				_statSince = DateTime.UtcNow;
			}
			if (!(text != _lastSignature) && !_incomplete && !(DateTime.UtcNow - _lastFullReadUtc >= FullReadEvery) && (!forced || HasBuffer(info)))
			{
				Touch(info);
				read = true;
				return (DateTime.UtcNow - _lastChangeUtc > IdleAfter && UserIdle(IdleAfter)) ? 4000 : 1500;
			}
			_lastChangeUtc = DateTime.UtcNow;
			_statFull++;
			AutomationElement children = automationElement.GetUpdatedCache(ChildrenRequest());
			IReadOnlyList<VisibleMessage> readOnlyList = ReadMessages(children, info, appSettings.AdaptiveSpeakerEnabled, out bool newChat);
			_lastSignature = text;
			_lastFullReadUtc = DateTime.UtcNow;
			if (readOnlyList.Count > 0 && (newChat || _titleCache.Length == 0))
			{
				_titleCache = ReadTitle(automationElement, info);
			}
			read = Publish(info, readOnlyList, _titleCache);
		}
		catch (ElementNotAvailableException)
		{
			DiagnosticLog.Info("context.background.reset", "app=" + info.AppId + " reason=element_gone ms=" + stopwatch.ElapsedMilliseconds);
			ResetContainer();
			return 300;
		}
		long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
		if (elapsedMilliseconds > 250)
		{
			DiagnosticLog.Info("context.background.slow", $"app={info.AppId} ms={elapsedMilliseconds} incomplete={_incomplete.ToString().ToLowerInvariant()} {_readStats}");
		}
		if (_incomplete)
		{
			return 200;
		}
		return (int)Math.Clamp(Math.Max(1500L, elapsedMilliseconds * 3), 1500L, 6000L);
	}

	internal static bool UsesScreen(string appId, AppSettings settings)
	{
		return appId == "zalo" && settings.ZaloScreenContextEnabled;
	}

	private static readonly Regex TrailingTime = new Regex("\\s+\\d{1,2}:\\d{2}\\s*$", RegexOptions.Compiled);

	private static readonly Regex LeadingSymbols = new Regex("^[^\\p{L}\\p{N}]+", RegexOptions.Compiled);

	// Zalo by screen pixels + OCR (ChatScreen): nothing is asked of Zalo, so it cannot stutter. Background passes
	// run only after 1 s without keyboard/mouse input, never while the user types or scrolls.
	private int TickScreen(ChatWindowInfo info, bool forced, out bool read)
	{
		read = false;
		if (!forced && !UserIdle(TimeSpan.FromSeconds(1.0)))
		{
			return 700;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<ChatScreen.Bubble> bubbles = ChatScreen.Read(info, _lastSignature, forced && !HasBuffer(info), out bool unchanged, out string signature, out string stats);
		if (unchanged)
		{
			Touch(info);
			read = true;
			return (DateTime.UtcNow - _lastChangeUtc > IdleAfter && UserIdle(IdleAfter)) ? 4000 : 1500;
		}
		if (bubbles == null)
		{
			if (stats != _lastScreenFailure)
			{
				_lastScreenFailure = stats;
				DiagnosticLog.Info("context.background.screen_failed", "app=" + info.AppId + " " + stats);
			}
			return 3000;
		}
		_lastScreenFailure = "";
		_lastChangeUtc = DateTime.UtcNow;
		_lastSignature = signature;
		_lastFullReadUtc = DateTime.UtcNow;
		List<VisibleMessage> visible = new List<VisibleMessage>(bubbles.Count);
		foreach (ChatScreen.Bubble bubble in bubbles)
		{
			string raw = string.Join("\n", from line in bubble.Text.Split('\n')
				let clean = TrailingTime.Replace(line, "")
				where !StatusLine.IsMatch(LeadingSymbols.Replace(clean, ""))
				select clean);
			string text = CleanRowText(raw);
			if (text != null && (visible.Count == 0 || visible[visible.Count - 1].Key != Key(text)))
			{
				visible.Add(new VisibleMessage(bubble.Speaker, text, Key(text)));
			}
		}
		read = Publish(info, visible, "");
		DiagnosticLog.Info("context.background.screen", $"app={info.AppId} bubbles={bubbles.Count} messages={visible.Count} known_speaker={visible.Count((VisibleMessage x) => x.Speaker != "unknown")} forced={forced.ToString().ToLowerInvariant()} ms={stopwatch.ElapsedMilliseconds} {stats}");
		return 1500;
	}

	// WhatsApp goes through UIA3 (WhatsAppWebReader): same poll / read-on-change / merge cycle as Zalo, but a
	// whole read costs tens of milliseconds, so there is no per-bubble cache or time budget.
	private int TickWhatsApp(ChatWindowInfo info, bool forced, out bool read)
	{
		read = false;
		// Like the screen reader: no background questions to WhatsApp while the user types or scrolls.
		if (!forced && !UserIdle(TimeSpan.FromSeconds(1.0)))
		{
			return 700;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		string signature = _whatsApp.Poll(info);
		if (signature == null)
		{
			return 3000;
		}
		if (signature == _lastSignature && DateTime.UtcNow - _lastFullReadUtc < FullReadEvery && (!forced || HasBuffer(info)))
		{
			Touch(info);
			read = true;
			return (DateTime.UtcNow - _lastChangeUtc > IdleAfter && UserIdle(IdleAfter)) ? 4000 : 1500;
		}
		_lastChangeUtc = DateTime.UtcNow;
		_lastSignature = signature;
		_lastFullReadUtc = DateTime.UtcNow;
		IReadOnlyList<WhatsAppWebReader.Row> rows = _whatsApp.Read(TransLinguaWindows.ChatContextAdapter.For(info.AppId), out string title);
		List<VisibleMessage> visible = new List<VisibleMessage>(rows.Count);
		foreach (WhatsAppWebReader.Row row in rows)
		{
			string text = CleanRowText(row.Text);
			if (text != null && (visible.Count == 0 || visible[visible.Count - 1].Key != Key(text)))
			{
				visible.Add(new VisibleMessage(row.Speaker, text, Key(text)));
			}
		}
		read = Publish(info, visible, title);
		DiagnosticLog.Info("context.background.whatsapp", $"rows={rows.Count} messages={visible.Count} known_speaker={visible.Count((VisibleMessage x) => x.Speaker != "unknown")} title={(title.Length > 0 ? "yes" : "no")} ms={stopwatch.ElapsedMilliseconds}");
		return 1500;
	}

	// Merges a read into the conversation buffers and offers new incoming messages to the pretranslator.
	private bool Publish(ChatWindowInfo info, IReadOnlyList<VisibleMessage> visible, string title)
	{
		if (visible.Count == 0)
		{
			lock (_gate)
			{
				if (_current != null && _current.Handle == info.Handle)
				{
					_current = null;
				}
			}
			return false;
		}
		IReadOnlyList<string> incoming = Merge(info, visible, title, out string contactKey);
		if (incoming.Count > 0 && contactKey.Length > 0)
		{
			try
			{
				Pretranslator.Shared.Offer(info, contactKey, incoming);
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("pretranslate.offer", error);
			}
		}
		return true;
	}

	// A bubble's raw text without timestamps, status lines and display metadata; null when nothing useful is left.
	private static string? CleanRowText(string raw)
	{
		string text = TransLinguaWindows.ChatContextAdapter.CleanBubbleText(raw);
		text = string.Join("\n", from x in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			where !StatusLine.IsMatch(x) && !ConversationPolicy.IsDisplayMetadata(x)
			select x);
		return TransLinguaWindows.ChatContextAdapter.IsUsefulContextLine(text, "") ? Truncate(text, 1300) : null;
	}

	private void ResetContainer()
	{
		_container = null;
		_containerWindow = IntPtr.Zero;
		_lastSignature = "";
		_lastRowKeys.Clear();
		_titleCache = "";
		_incomplete = false;
	}

	private void Touch(ChatWindowInfo chat)
	{
		lock (_gate)
		{
			if (_current != null && _current.Handle == chat.Handle)
			{
				_current.LastReadUtc = DateTime.UtcNow;
			}
		}
	}

	private void ExpireOld()
	{
		DateTime cutoff = DateTime.UtcNow - ConversationTtl;
		lock (_gate)
		{
			_conversations.RemoveAll((ConversationBuffer x) => x.LastReadUtc < cutoff && x.LastUsedUtc < cutoff);
			if (_current != null && !_conversations.Contains(_current))
			{
				_current = null;
			}
		}
	}

	private AutomationElement? EnsureContainer(ChatWindowInfo chat)
	{
		if ((object)_container != null && _containerWindow == chat.Handle)
		{
			try
			{
				Rect boundingRectangle = _container.Current.BoundingRectangle;
				if (!boundingRectangle.IsEmpty && boundingRectangle.Width > 0.0 && boundingRectangle.Height > 0.0 && Visible(chat.Bounds, boundingRectangle))
				{
					return _container;
				}
				DiagnosticLog.Info("context.background.reset", $"app={chat.AppId} reason=bounds rect={(int)boundingRectangle.Left},{(int)boundingRectangle.Top},{(int)boundingRectangle.Width}x{(int)boundingRectangle.Height}");
			}
			catch (Exception ex)
			{
				DiagnosticLog.Info("context.background.reset", "app=" + chat.AppId + " reason=" + ex.GetType().Name);
			}
		}
		_container = FindContainer(chat);
		_containerWindow = chat.Handle;
		_lastSignature = "";
		if ((object)_container != null)
		{
			DiagnosticLog.Info("context.background.container", "app=" + chat.AppId);
		}
		return _container;
	}

	// Change detection touches only the container and its last two bubbles (a handful of cross-process
	// calls, ~50-100 ms on Zalo). Enumerating all bubbles costs ~17 ms each, ~0.7 s per poll.
	// A new message, a scroll or a chat switch all change the tail; edits higher up are caught by FullReadEvery.
	private static string TailSignature(AutomationElement container)
	{
		CacheRequest request = PollRequest();
		TreeWalker walker = TreeWalker.ControlViewWalker;
		StringBuilder builder = new StringBuilder(96);
		Rect rect = container.Current.BoundingRectangle;
		builder.Append((int)rect.Top).Append(',').Append((int)rect.Height).Append('|');
		AutomationElement element = walker.GetLastChild(container, request);
		for (int i = 0; i < 2 && (object)element != null; i++)
		{
			Rect child = CachedRect(element);
			object id = element.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty);
			builder.Append((id is int[] array) ? string.Join(".", array) : "?").Append('@').Append(child.IsEmpty ? "e" : $"{(int)child.Top},{(int)child.Height}").Append(';');
			element = walker.GetPreviousSibling(element, request);
		}
		return builder.ToString();
	}

	private static CacheRequest PollRequest()
	{
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.TreeScope = TreeScope.Element;
		cacheRequest.TreeFilter = Automation.ControlViewCondition;
		cacheRequest.AutomationElementMode = AutomationElementMode.Full;
		cacheRequest.Add(AutomationElement.BoundingRectangleProperty);
		cacheRequest.Add(AutomationElement.RuntimeIdProperty);
		return cacheRequest;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct LastInputInfo
	{
		public uint Size;

		public uint Time;
	}

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInputInfo info);

	private static bool UserIdle(TimeSpan span)
	{
		LastInputInfo info = new LastInputInfo
		{
			Size = (uint)Marshal.SizeOf<LastInputInfo>()
		};
		return GetLastInputInfo(ref info) && (uint)Environment.TickCount - info.Time > span.TotalMilliseconds;
	}

	private static CacheRequest ChildrenRequest()
	{
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.TreeScope = TreeScope.Element | TreeScope.Children;
		cacheRequest.TreeFilter = Automation.ControlViewCondition;
		cacheRequest.AutomationElementMode = AutomationElementMode.Full;
		cacheRequest.Add(AutomationElement.BoundingRectangleProperty);
		cacheRequest.Add(AutomationElement.ControlTypeProperty);
		cacheRequest.Add(AutomationElement.ProcessIdProperty);
		cacheRequest.Add(AutomationElement.NameProperty);
		cacheRequest.Add(AutomationElement.RuntimeIdProperty);
		return cacheRequest;
	}

	private static CacheRequest SubtreeRequest()
	{
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.TreeScope = TreeScope.Subtree;
		cacheRequest.TreeFilter = Automation.ControlViewCondition;
		cacheRequest.AutomationElementMode = AutomationElementMode.None;
		cacheRequest.Add(AutomationElement.BoundingRectangleProperty);
		cacheRequest.Add(AutomationElement.ControlTypeProperty);
		cacheRequest.Add(AutomationElement.NameProperty);
		cacheRequest.Add(AutomationElement.IsPasswordProperty);
		return cacheRequest;
	}

	private static AutomationElement? FindContainer(ChatWindowInfo chat)
	{
		PixelRect bounds = chat.Bounds;
		(double, double)[] obj = new(double, double)[4]
		{
			(0.68, 0.55),
			(0.62, 0.38),
			(0.76, 0.7),
			(0.58, 0.62)
		};
		CacheRequest request = ChildrenRequest();
		AutomationElement result = null;
		int num = 0;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		TreeWalker controlViewWalker = TreeWalker.ControlViewWalker;
		(double, double)[] array = obj;
		for (int i = 0; i < array.Length; i++)
		{
			(double, double) tuple = array[i];
			Point pt = new Point((double)bounds.Left + (double)bounds.Width * tuple.Item1, (double)bounds.Top + (double)bounds.Height * tuple.Item2);
			AutomationElement automationElement;
			try
			{
				automationElement = AutomationElement.FromPoint(pt);
			}
			catch
			{
				continue;
			}
			for (int j = 0; j < 12; j++)
			{
				if ((object)automationElement == null)
				{
					break;
				}
				AutomationElement updatedCache;
				try
				{
					updatedCache = automationElement.GetUpdatedCache(request);
				}
				catch
				{
					break;
				}
				if (!BelongsCached(updatedCache, chat))
				{
					break;
				}
				Rect rect = CachedRect(updatedCache);
				string item = $"{rect.Left:0}:{rect.Top:0}:{rect.Width:0}:{rect.Height:0}";
				if (hashSet.Add(item))
				{
					int num2 = ScoreContainer(updatedCache, rect, chat);
					if (num2 > num)
					{
						num = num2;
						result = automationElement;
					}
				}
				try
				{
					automationElement = controlViewWalker.GetParent(automationElement);
				}
				catch
				{
					break;
				}
			}
			if (num >= 8)
			{
				break;
			}
		}
		if (num < 3)
		{
			return null;
		}
		return result;
	}

	private static int ScoreContainer(AutomationElement cached, Rect rect, ChatWindowInfo chat)
	{
		double num = chat.Bounds.Width;
		double num2 = chat.Bounds.Height;
		if (rect.IsEmpty || rect.Width < num * 0.28 || rect.Height < num2 * 0.3)
		{
			return 0;
		}
		if (rect.Left + rect.Width / 2.0 < (double)chat.Bounds.Left + num * 0.42)
		{
			return 0;
		}
		AutomationElementCollection cachedChildren;
		try
		{
			cachedChildren = cached.CachedChildren;
		}
		catch
		{
			return 0;
		}
		if (cachedChildren == null || cachedChildren.Count < 3 || cachedChildren.Count > 800)
		{
			return 0;
		}
		HashSet<int> hashSet = new HashSet<int>();
		int num3 = 0;
		foreach (AutomationElement item in cachedChildren)
		{
			if (CachedControlType(item) == ControlType.Edit)
			{
				num3++;
				continue;
			}
			Rect rect2 = CachedRect(item);
			if (!rect2.IsEmpty && !(rect2.Height < 8.0) && !(rect2.Width < 16.0) && !(rect2.Left < rect.Left - 4.0) && !(rect2.Right > rect.Right + 4.0))
			{
				hashSet.Add((int)Math.Round(rect2.Top / 4.0));
			}
		}
		return Math.Max(0, hashSet.Count - num3 * 4);
	}

	private static string Signature(AutomationElementCollection cachedChildren)
	{
		StringBuilder stringBuilder = new StringBuilder(cachedChildren.Count * 12);
		stringBuilder.Append(cachedChildren.Count).Append('|');
		foreach (AutomationElement item in cachedChildren)
		{
			Rect rect = CachedRect(item);
			string text = CachedName(item);
			stringBuilder.Append((int)(rect.Top / 4.0)).Append(',').Append((int)(rect.Height / 4.0))
				.Append(',')
				.Append(text.Length)
				.Append(';');
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString())));
	}

	// Off-screen bubbles report an empty rectangle (infinite size); give them a fixed height so they still hit the cache.
	private static double RowHeight(Rect rect)
	{
		return rect.IsEmpty ? -1.0 : rect.Height;
	}

	private static string RowKey(AutomationElement child)
	{
		try
		{
			if (child.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty) is int[] array && array.Length != 0)
			{
				return string.Join(".", array);
			}
		}
		catch
		{
		}
		return "";
	}

	private IReadOnlyList<VisibleMessage> ReadMessages(AutomationElement updated, ChatWindowInfo chat, bool adaptiveSpeakers, out bool newChat)
	{
		newChat = false;
		_incomplete = false;
		Rect rect = CachedRect(updated);
		if (rect.IsEmpty)
		{
			return Array.Empty<VisibleMessage>();
		}
		PixelRect area = ToPixel(rect);
		TransLinguaWindows.ChatContextAdapter chatContextAdapter = TransLinguaWindows.ChatContextAdapter.For(chat.AppId);
		List<AutomationElement> children = new List<AutomationElement>();
		foreach (AutomationElement cachedChild in updated.CachedChildren)
		{
			children.Add(cachedChild);
		}
		HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
		foreach (AutomationElement child in children)
		{
			string rowKey = RowKey(child);
			if (rowKey.Length > 0)
			{
				keys.Add(rowKey);
			}
		}
		newChat = _lastRowKeys.Count == 0 || !keys.Overlaps(_lastRowKeys);
		_lastRowKeys = keys;
		if (_rows.Count > MaxCachedRows)
		{
			_rows.Clear();
		}
		// Newest bubbles are at the bottom: read upward, stop at the time budget and keep only the
		// contiguous newest part so Align/Merge still see an unbroken run of messages.
		Stopwatch budget = Stopwatch.StartNew();
		(string Text, Rect Union)?[] rows = new (string, Rect)?[children.Count];
		int firstRead = children.Count;
		int freshReads = 0;
		int heightMisses = 0;
		for (int i = children.Count - 1; i >= 0; i--)
		{
			AutomationElement child = children[i];
			Rect childRect = CachedRect(child);
			string rowKey = RowKey(child);
			if (rowKey.Length > 0 && _rows.TryGetValue(rowKey, out RowRead cached) && Math.Abs(cached.Height - RowHeight(childRect)) < 2.0)
			{
				rows[i] = (cached.Text, (cached.UnionOffset.IsEmpty || childRect.IsEmpty) ? Rect.Empty : new Rect(childRect.X + cached.UnionOffset.X, childRect.Y + cached.UnionOffset.Y, cached.UnionOffset.Width, cached.UnionOffset.Height));
				firstRead = i;
				continue;
			}
			if (rowKey.Length > 0 && _rows.ContainsKey(rowKey))
			{
				heightMisses++;
			}
			if (freshReads > 0 && budget.Elapsed > ReadBudget)
			{
				_incomplete = true;
				break;
			}
			List<string> parts = new List<string>();
			Rect union = Rect.Empty;
			int nodes = 0;
			try
			{
				Collect(child.GetUpdatedCache(SubtreeRequest()), parts, ref union, ref nodes);
			}
			catch (ElementNotAvailableException)
			{
			}
			freshReads++;
			if (parts.Count == 0)
			{
				string name = CachedName(child);
				if (name.Length > 0)
				{
					parts.Add(name);
					union = childRect;
				}
			}
			string joined = string.Join("\n", parts);
			if (rowKey.Length > 0)
			{
				_rows[rowKey] = new RowRead(joined, (union.IsEmpty || childRect.IsEmpty) ? Rect.Empty : new Rect(union.X - childRect.X, union.Y - childRect.Y, union.Width, union.Height), RowHeight(childRect));
			}
			rows[i] = (joined, union);
			firstRead = i;
		}
		_readStats = $"rows={children.Count} keyed={keys.Count} fresh={freshReads} cached={children.Count - firstRead - freshReads} new_chat={newChat.ToString().ToLowerInvariant()} changed={heightMisses}";
		List<VisibleMessage> list = new List<VisibleMessage>();
		List<PixelRect?> list2 = new List<PixelRect?>();
		for (int i = firstRead; i < children.Count; i++)
		{
			if (!rows[i].HasValue || rows[i].Value.Text.Length == 0)
			{
				continue;
			}
			Rect union = rows[i].Value.Union;
			string text2 = CleanRowText(rows[i].Value.Text);
			if (text2 != null)
			{
				string speaker = (union.IsEmpty ? "unknown" : chatContextAdapter.SpeakerFor(ToPixel(union), area));
				string text3 = Key(text2);
				if (list.Count <= 0 || !(list[list.Count - 1].Key == text3))
				{
					list.Add(new VisibleMessage(speaker, text2, text3));
					list2.Add(union.IsEmpty ? ((PixelRect?)null) : new PixelRect?(ToPixel(union)));
				}
			}
		}
		if (adaptiveSpeakers && list.Count > 0)
		{
			string[] array = chatContextAdapter.ClassifyRows(list2, area);
			for (int num = 0; num < list.Count; num++)
			{
				list[num] = list[num] with
				{
					Speaker = array[num]
				};
			}
		}
		return list;
	}

	private static void Collect(AutomationElement element, List<string> parts, ref Rect union, ref int nodes)
	{
		if (++nodes > 400)
		{
			return;
		}
		ControlType controlType = CachedControlType(element);
		if (controlType == ControlType.Edit || controlType == ControlType.Button || controlType == ControlType.Image || controlType == ControlType.MenuItem || controlType == ControlType.Menu || controlType == ControlType.ToolTip || controlType == ControlType.ScrollBar || controlType == ControlType.CheckBox || controlType == ControlType.ProgressBar)
		{
			return;
		}
		try
		{
			if ((bool)element.GetCachedPropertyValue(AutomationElement.IsPasswordProperty))
			{
				return;
			}
		}
		catch
		{
		}
		AutomationElementCollection automationElementCollection = null;
		try
		{
			automationElementCollection = element.CachedChildren;
		}
		catch
		{
		}
		if (controlType == ControlType.Text || controlType == ControlType.Hyperlink || automationElementCollection == null || automationElementCollection.Count == 0)
		{
			string text = CachedName(element);
			if (text.Length > 0 && (parts.Count == 0 || parts[parts.Count - 1] != text))
			{
				parts.Add(text);
				Rect rect = CachedRect(element);
				if (!rect.IsEmpty)
				{
					union = (union.IsEmpty ? rect : Rect.Union(union, rect));
				}
			}
			return;
		}
		foreach (AutomationElement item in automationElementCollection)
		{
			Collect(item, parts, ref union, ref nodes);
		}
	}

	private IReadOnlyList<string> Merge(ChatWindowInfo chat, IReadOnlyList<VisibleMessage> visible, string title, out string contactKey)
	{
		lock (_gate)
		{
			DateTime utcNow = DateTime.UtcNow;
			ConversationBuffer conversationBuffer = null;
			int offset = 0;
			int num = 0;
			List<string> list = new List<string>();
			foreach (ConversationBuffer item2 in from x in _conversations
				where x.AppId == chat.AppId && (title.Length == 0 || x.Title.Length == 0 || x.Title == title)
				orderby x == _current descending, x.LastReadUtc descending
				select x)
			{
				var (num2, num3) = Align(item2.Messages, visible);
				if (num2 > num)
				{
					num = num2;
					offset = num3;
					conversationBuffer = item2;
					if (item2 == _current)
					{
						break;
					}
				}
			}
			if (conversationBuffer == null)
			{
				conversationBuffer = new ConversationBuffer
				{
					AppId = chat.AppId
				};
				conversationBuffer.Messages.AddRange(visible.Select((VisibleMessage x) => new TrackedMessage
				{
					Speaker = x.Speaker,
					Text = x.Text,
					Key = x.Key
				}));
				int num4 = visible.Count - 1;
				while (num4 >= 0 && visible[num4].Speaker == "them" && list.Count < 2)
				{
					list.Insert(0, visible[num4].Text);
					num4--;
				}
				_conversations.Insert(0, conversationBuffer);
				if (_conversations.Count > 8)
				{
					ConversationBuffer item = _conversations.OrderBy((ConversationBuffer x) => (!(x.LastReadUtc > x.LastUsedUtc)) ? x.LastUsedUtc : x.LastReadUtc).First();
					_conversations.Remove(item);
				}
			}
			else
			{
				list.AddRange(from x in Apply(conversationBuffer.Messages, visible, offset)
					where x.Speaker == "them"
					select x.Text);
			}
			if (title.Length > 0 && conversationBuffer.Title != title)
			{
				conversationBuffer.Title = title;
				conversationBuffer.ContactKey = ChatTitle.ContactKey(chat.AppId, title);
			}
			if (conversationBuffer.Messages.Count > 120)
			{
				conversationBuffer.Messages.RemoveRange(0, conversationBuffer.Messages.Count - 120);
			}
			conversationBuffer.Handle = chat.Handle;
			conversationBuffer.LastReadUtc = utcNow;
			_current = conversationBuffer;
			contactKey = conversationBuffer.ContactKey;
			return list;
		}
	}

	private static (int Score, int Offset) Align(List<TrackedMessage> buffer, IReadOnlyList<VisibleMessage> visible)
	{
		int count = buffer.Count;
		int count2 = visible.Count;
		if (count == 0 || count2 == 0)
		{
			return (Score: 0, Offset: 0);
		}
		int num = 0;
		int item = 0;
		for (int num2 = count - 1; num2 >= -(count2 - 1); num2--)
		{
			int num3 = Math.Max(0, -num2);
			int num4 = Math.Min(count2, count - num2);
			int num5 = num4 - num3;
			if (num5 > 0)
			{
				int num6 = 0;
				int num7 = 0;
				int num8 = 0;
				int num9 = num5 / 5;
				bool flag = true;
				for (int i = num3; i < num4; i++)
				{
					if (buffer[i + num2].Key == visible[i].Key)
					{
						num6++;
						num7 += Math.Min(40, visible[i].Key.Length);
						continue;
					}
					num8++;
					if (num8 > num9)
					{
						flag = false;
						break;
					}
				}
				if (flag && (num6 >= 3 || (num6 >= 1 && num7 >= 24)) && num7 > num)
				{
					num = num7;
					item = num2;
				}
			}
		}
		return (Score: num, Offset: item);
	}

	private static List<TrackedMessage> Apply(List<TrackedMessage> buffer, IReadOnlyList<VisibleMessage> visible, int offset)
	{
		int count = buffer.Count;
		List<TrackedMessage> list = new List<TrackedMessage>();
		List<TrackedMessage> list2 = new List<TrackedMessage>();
		for (int i = 0; i < visible.Count; i++)
		{
			int num = i + offset;
			VisibleMessage visibleMessage = visible[i];
			if (num < 0)
			{
				list.Add(new TrackedMessage
				{
					Speaker = visibleMessage.Speaker,
					Text = visibleMessage.Text,
					Key = visibleMessage.Key
				});
			}
			else if (num < count)
			{
				TrackedMessage trackedMessage = buffer[num];
				trackedMessage.Text = visibleMessage.Text;
				trackedMessage.Key = visibleMessage.Key;
				if (visibleMessage.Speaker != "unknown")
				{
					trackedMessage.Speaker = visibleMessage.Speaker;
				}
			}
			else
			{
				TrackedMessage item = new TrackedMessage
				{
					Speaker = visibleMessage.Speaker,
					Text = visibleMessage.Text,
					Key = visibleMessage.Key
				};
				buffer.Add(item);
				list2.Add(item);
			}
		}
		if (list.Count > 0)
		{
			buffer.InsertRange(0, list);
		}
		return list2;
	}

	private string ReadTitle(AutomationElement container, ChatWindowInfo chat)
	{
		try
		{
			Rect boundingRectangle = container.Current.BoundingRectangle;
			if (boundingRectangle.IsEmpty || boundingRectangle.Width <= 0.0)
			{
				return "";
			}
			TreeWalker controlViewWalker = TreeWalker.ControlViewWalker;
			CacheRequest request = ChildrenRequest();
			CacheRequest request2 = SubtreeRequest();
			List<(Rect, string)> list = new List<(Rect, string)>();
			AutomationElement element = container;
			for (int i = 0; i < 4; i++)
			{
				AutomationElement parent = controlViewWalker.GetParent(element);
				if ((object)parent == null)
				{
					break;
				}
				AutomationElement updatedCache = parent.GetUpdatedCache(request);
				if (!BelongsCached(updatedCache, chat))
				{
					break;
				}
				foreach (AutomationElement cachedChild in updatedCache.CachedChildren)
				{
					Rect rect = CachedRect(cachedChild);
					if (!rect.IsEmpty && !(rect.Height > 200.0) && InHeaderBand(rect, boundingRectangle))
					{
						AddTitleCandidate(cachedChild, list, boundingRectangle);
						try
						{
							int nodes = 0;
							CollectTitle(cachedChild.GetUpdatedCache(request2), list, boundingRectangle, ref nodes);
						}
						catch (ElementNotAvailableException)
						{
						}
					}
				}
				if (list.Count > 0)
				{
					break;
				}
				element = parent;
			}
			string text = list.OrderBy(x => x.Item1.Top).ThenBy(x => x.Item1.Left).Select(x => x.Item2).FirstOrDefault() ?? "";
			if (text.Length > 0 != _lastTitleFound)
			{
				_lastTitleFound = text.Length > 0;
				DiagnosticLog.Info("context.background.title", "app=" + chat.AppId + " found=" + _lastTitleFound.ToString().ToLowerInvariant());
			}
			return text;
		}
		catch (Exception ex2) when (ex2 is ElementNotAvailableException || ex2 is InvalidOperationException || ex2 is COMException)
		{
			return "";
		}
	}

	private static bool InHeaderBand(Rect rect, Rect container)
	{
		if (rect.Bottom <= container.Top + 8.0 && rect.Top >= container.Top - 150.0 && rect.Right > container.Left)
		{
			return rect.Left < container.Right;
		}
		return false;
	}

	private static void AddTitleCandidate(AutomationElement element, List<(Rect Rect, string Name)> candidates, Rect container)
	{
		ControlType controlType = CachedControlType(element);
		if (controlType == ControlType.Text || controlType == ControlType.Hyperlink)
		{
			Rect rect = CachedRect(element);
			string text = ChatTitle.Clean(CachedName(element));
			if (!rect.IsEmpty && InHeaderBand(rect, container) && ChatTitle.IsLikelyTitle(text))
			{
				candidates.Add((rect, text));
			}
		}
	}

	private static void CollectTitle(AutomationElement element, List<(Rect Rect, string Name)> candidates, Rect container, ref int nodes)
	{
		foreach (AutomationElement cachedChild in element.CachedChildren)
		{
			if (++nodes > 150)
			{
				break;
			}
			AddTitleCandidate(cachedChild, candidates, container);
			CollectTitle(cachedChild, candidates, container, ref nodes);
		}
	}

	private static bool BelongsCached(AutomationElement cached, ChatWindowInfo chat)
	{
		try
		{
			uint num = (uint)(int)cached.GetCachedPropertyValue(AutomationElement.ProcessIdProperty);
			return num == chat.ChatProcessId || num == chat.WindowProcessId;
		}
		catch
		{
			return false;
		}
	}

	private static Rect CachedRect(AutomationElement element)
	{
		try
		{
			if (element.GetCachedPropertyValue(AutomationElement.BoundingRectangleProperty) is Rect { IsEmpty: false, Width: >0.0, Height: >0.0 } result)
			{
				return result;
			}
		}
		catch
		{
		}
		return Rect.Empty;
	}

	private static ControlType? CachedControlType(AutomationElement element)
	{
		try
		{
			return element.GetCachedPropertyValue(AutomationElement.ControlTypeProperty) as ControlType;
		}
		catch
		{
			return null;
		}
	}

	private static string CachedName(AutomationElement element)
	{
		try
		{
			return ((element.GetCachedPropertyValue(AutomationElement.NameProperty) as string) ?? "").Trim();
		}
		catch
		{
			return "";
		}
	}

	// A scrolled message list is taller than the window and its centre can sit outside it;
	// keep the cached container while its horizontal centre is inside and it covers a third of the window height.
	private static bool Visible(PixelRect outer, Rect inner)
	{
		double centerX = inner.Left + inner.Width / 2.0;
		double overlap = Math.Min(inner.Bottom, outer.Bottom) - Math.Max(inner.Top, outer.Top);
		return centerX >= outer.Left && centerX <= outer.Right && overlap >= outer.Height / 3.0;
	}

	private static bool Inside(PixelRect outer, Rect inner)
	{
		double num = inner.Left + inner.Width / 2.0;
		double num2 = inner.Top + inner.Height / 2.0;
		if (num >= (double)outer.Left && num <= (double)outer.Right && num2 >= (double)outer.Top)
		{
			return num2 <= (double)outer.Bottom;
		}
		return false;
	}

	private static PixelRect ToPixel(Rect rect)
	{
		return new PixelRect((int)Math.Floor(rect.Left), (int)Math.Floor(rect.Top), (int)Math.Ceiling(rect.Right), (int)Math.Ceiling(rect.Bottom));
	}

	private static string Key(string text)
	{
		string text2 = Collapse(text).ToLowerInvariant();
		if (text2.Length <= 200)
		{
			return text2;
		}
		return text2.Substring(0, 200);
	}

	private static string Collapse(string? text)
	{
		return Spaces.Replace(text ?? "", " ").Trim();
	}

	private static string Truncate(string text, int max)
	{
		if (text.Length <= max)
		{
			return text;
		}
		int num = max;
		if (char.IsHighSurrogate(text[num - 1]))
		{
			num--;
		}
		return text.Substring(0, num) + "…";
	}
}
