using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace TransLinguaWindows;

public sealed class Pretranslator : IDisposable
{
	public delegate Task<AssistantResult> Sender(AppSettings settings, AssistantRequest request, CancellationToken cancellationToken);

	public delegate ChatContextSnapshot ContextProvider(ChatWindowInfo chat, string text, AppSettings settings, string contactKey);

	private sealed class Job
	{
		public ChatWindowInfo Chat;

		public string ContactKey = "";

		public string Text = "";

		public DateTime DueUtc;

		public DateTime OfferedUtc;
	}

	private sealed class Done
	{
		public nint Handle;

		public string AppId = "";

		public string SettingsKey = "";

		public string Text = "";

		public TranslationCache.Entry Entry;

		public DateTime CreatedUtc;
	}

	private sealed class Inflight
	{
		public nint Handle;

		public string AppId = "";

		public string SettingsKey = "";

		public string Text = "";

		public Task<TranslationCache.Entry?> Task;
	}

	public const int MaxPerMinute = 15;

	public const int MaxQueue = 10;

	public const int MaxPerOffer = 5;

	public static readonly TimeSpan StableDelay = TimeSpan.FromSeconds(1.5);

	private static readonly TimeSpan JobLifetime = TimeSpan.FromMinutes(3.0);

	private static readonly TimeSpan NetworkPause = TimeSpan.FromMinutes(1.0);

	private static readonly TimeSpan FailurePause = TimeSpan.FromMinutes(2.0);

	private const int MaxDone = 100;

	private const int MaxSeen = 600;

	private readonly object _gate = new object();

	private readonly List<Job> _queue = new List<Job>();

	private readonly List<Done> _done = new List<Done>();

	private readonly List<DateTime> _sent = new List<DateTime>();

	private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);

	private readonly Sender _sender;

	private readonly Func<DateTime> _clock;

	private readonly TranslationCache _cache;

	private Func<AppSettings>? _settings;

	private Func<bool>? _available;

	private ContextProvider? _context;

	private Timer? _timer;

	private Inflight? _inflight;

	private int _processing;

	private DateTime _pausedUntilUtc = DateTime.MinValue;

	private CancellationTokenSource _stop = new CancellationTokenSource();

	public static Pretranslator Shared { get; } = new Pretranslator();

	public int QueueCount
	{
		get
		{
			lock (_gate)
			{
				return _queue.Count;
			}
		}
	}

	public int SentInLastMinute
	{
		get
		{
			lock (_gate)
			{
				DateTime now = _clock();
				return _sent.Count((DateTime x) => now - x < TimeSpan.FromMinutes(1.0));
			}
		}
	}

	public DateTime PausedUntilUtc
	{
		get
		{
			lock (_gate)
			{
				return _pausedUntilUtc;
			}
		}
	}

	public Pretranslator(Sender? sender = null, Func<DateTime>? clock = null, TranslationCache? cache = null)
	{
		_sender = sender ?? new Sender(AssistantClient.SendAsync);
		_clock = clock ?? ((Func<DateTime>)(() => DateTime.UtcNow));
		_cache = cache ?? TranslationCache.Shared;
	}

	public void Start(Func<AppSettings> settings, Func<bool> available, ContextProvider context, bool timer = true)
	{
		_settings = settings;
		_available = available;
		_context = context;
		if (timer && _timer == null)
		{
			_timer = new Timer(delegate
			{
				ProcessDueAsync();
			}, null, TimeSpan.FromMilliseconds(500.0), TimeSpan.FromMilliseconds(500.0));
		}
	}

	public static bool IsEnabledFor(AppSettings? settings, string? contactKey)
	{
		if (settings != null && !string.IsNullOrEmpty(contactKey) && settings.PretranslateChats != null && settings.IsConfigured && settings.ContextEnabled && settings.BackgroundContextEnabled && !settings.EconomyMode)
		{
			return settings.PretranslateChats.Contains(contactKey);
		}
		return false;
	}

	public int Offer(ChatWindowInfo chat, string contactKey, IReadOnlyList<string> incoming)
	{
		AppSettings appSettings = _settings?.Invoke();
		if (incoming.Count == 0 || !IsEnabledFor(appSettings, contactKey))
		{
			return 0;
		}
		int num = 0;
		lock (_gate)
		{
			DateTime dateTime = _clock();
			foreach (string item2 in incoming.TakeLast(5))
			{
				string value = PretranslatePolicy.NormalizeForMatch(item2);
				if (!PretranslatePolicy.ShouldTranslate(item2) || PretranslatePolicy.LooksLikeLanguage(item2, appSettings.ReadTarget))
				{
					continue;
				}
				string item = $"{chat.Handle}|{chat.AppId}|{value}";
				if (!_seen.Contains(item))
				{
					if (_seen.Count >= 600)
					{
						_seen.Clear();
					}
					_seen.Add(item);
					_queue.Add(new Job
					{
						Chat = chat,
						ContactKey = contactKey,
						Text = item2.Trim(),
						OfferedUtc = dateTime,
						DueUtc = dateTime + StableDelay
					});
					num++;
				}
			}
			if (_queue.Count > 10)
			{
				_queue.RemoveRange(0, _queue.Count - 10);
			}
		}
		if (num > 0)
		{
			DiagnosticLog.Info("pretranslate.offer", $"app={chat.AppId} queued={num}");
		}
		return num;
	}

	public async Task<int> ProcessDueAsync()
	{
		if (Interlocked.Exchange(ref _processing, 1) == 1)
		{
			return 0;
		}
		int done = 0;
		try
		{
			while (!_stop.IsCancellationRequested)
			{
				Job job = NextJob();
				if (job != null)
				{
					if (await RunAsync(job))
					{
						done++;
					}
					continue;
				}
				break;
			}
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("pretranslate.loop", error);
		}
		finally
		{
			Interlocked.Exchange(ref _processing, 0);
		}
		return done;
	}

	private Job? NextJob()
	{
		AppSettings appSettings = _settings?.Invoke();
		Func<bool> available = _available;
		lock (_gate)
		{
			DateTime now = _clock();
			_queue.RemoveAll((Job x) => now - x.OfferedUtc > JobLifetime || !IsEnabledFor(appSettings, x.ContactKey));
			if (_queue.Count == 0 || now < _pausedUntilUtc || (available != null && !available()))
			{
				return null;
			}
			_sent.RemoveAll((DateTime x) => now - x >= TimeSpan.FromMinutes(1.0));
			if (_sent.Count >= 15)
			{
				return null;
			}
			Job job = _queue.FirstOrDefault((Job x) => x.DueUtc <= now);
			if (job == null)
			{
				return null;
			}
			_queue.Remove(job);
			return job;
		}
	}

	private async Task<bool> RunAsync(Job job)
	{
		AppSettings appSettings = _settings?.Invoke();
		ContextProvider context = _context;
		if (appSettings == null || context == null || !IsEnabledFor(appSettings, job.ContactKey))
		{
			return false;
		}
		AppSettings appSettings2 = appSettings.Clone();
		string sourceLanguage = appSettings2.ReadSourceLanguage ?? "auto";
		string readTarget = appSettings2.ReadTarget;
		string cacheKey = TranslationCache.KeyFor(job.Chat.Handle, job.Chat.AppId, "translate", job.Text, sourceLanguage, readTarget, appSettings2.Tone, "incoming", appSettings2.GlossaryText);
		if ((object)_cache.TryGet(cacheKey) != null)
		{
			return false;
		}
		string settingsKey = PretranslatePolicy.SettingsKey(sourceLanguage, readTarget, appSettings2.Tone, appSettings2.GlossaryText);
		TaskCompletionSource<TranslationCache.Entry?> completion = new TaskCompletionSource<TranslationCache.Entry>(TaskCreationOptions.RunContinuationsAsynchronously);
		lock (_gate)
		{
			_inflight = new Inflight
			{
				Handle = job.Chat.Handle,
				AppId = job.Chat.AppId,
				SettingsKey = settingsKey,
				Text = job.Text,
				Task = completion.Task
			};
		}
		TranslationCache.Entry entry = null;
		lock (_gate)
		{
			_sent.Add(_clock());
		}
		try
		{
			ChatContextSnapshot chatContextSnapshot = context(job.Chat, job.Text, appSettings2, job.ContactKey);
			AssistantRequest request = new AssistantRequest("translate", job.Text, sourceLanguage, readTarget, "auto", appSettings2.Tone, chatContextSnapshot, "incoming");
			AssistantResult assistantResult = await _sender(appSettings2, request, _stop.Token);
			if (string.IsNullOrWhiteSpace(assistantResult.Result))
			{
				return false;
			}
			entry = new TranslationCache.Entry(assistantResult, chatContextSnapshot, "", Pretranslated: true);
			_cache.Put(cacheKey, entry);
			lock (_gate)
			{
				_done.Insert(0, new Done
				{
					Handle = job.Chat.Handle,
					AppId = job.Chat.AppId,
					SettingsKey = settingsKey,
					Text = job.Text,
					Entry = entry,
					CreatedUtc = _clock()
				});
				if (_done.Count > 100)
				{
					_done.RemoveRange(100, _done.Count - 100);
				}
			}
			DiagnosticLog.Info("pretranslate.done", $"app={job.Chat.AppId} context={chatContextSnapshot.Messages.Count}");
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (Exception ex2)
		{
			TimeSpan duration = ((ex2 is HttpRequestException) ? NetworkPause : FailurePause);
			PauseFor(duration);
			DiagnosticLog.Error("pretranslate.failed", ex2, $"app={job.Chat.AppId} pause_s={(int)duration.TotalSeconds}");
			return false;
		}
		finally
		{
			completion.TrySetResult(entry);
			lock (_gate)
			{
				if (_inflight != null && _inflight.Task == completion.Task)
				{
					_inflight = null;
				}
			}
		}
	}

	public TranslationCache.Entry? TryMatch(ChatWindowInfo chat, string text, string sourceLanguage, string targetLanguage, string tone, string? glossary)
	{
		string settingsKey = PretranslatePolicy.SettingsKey(sourceLanguage, targetLanguage, tone, glossary);
		lock (_gate)
		{
			DateTime now = _clock();
			_done.RemoveAll((Done x) => now - x.CreatedUtc >= TranslationCache.DefaultLifetime);
			return _done.FirstOrDefault((Done x) => x.Handle == chat.Handle && x.AppId == chat.AppId && x.SettingsKey == settingsKey && PretranslatePolicy.IsMatch(x.Text, text))?.Entry;
		}
	}

	public Task<TranslationCache.Entry?>? InflightFor(ChatWindowInfo chat, string text, string sourceLanguage, string targetLanguage, string tone, string? glossary)
	{
		string text2 = PretranslatePolicy.SettingsKey(sourceLanguage, targetLanguage, tone, glossary);
		lock (_gate)
		{
			Inflight inflight = _inflight;
			if (inflight != null && inflight.Handle == chat.Handle && inflight.AppId == chat.AppId && inflight.SettingsKey == text2 && PretranslatePolicy.IsMatch(inflight.Text, text))
			{
				return inflight.Task;
			}
			return null;
		}
	}

	public void PauseFor(TimeSpan duration)
	{
		lock (_gate)
		{
			DateTime dateTime = _clock() + duration;
			if (dateTime > _pausedUntilUtc)
			{
				_pausedUntilUtc = dateTime;
			}
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_queue.Clear();
			_done.Clear();
			_seen.Clear();
		}
	}

	public void Forget(string contactKey)
	{
		lock (_gate)
		{
			_queue.RemoveAll((Job x) => x.ContactKey == contactKey);
		}
	}

	public void Dispose()
	{
		_timer?.Dispose();
		_timer = null;
		try
		{
			_stop.Cancel();
		}
		catch
		{
		}
		Clear();
	}
}
