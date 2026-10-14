using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TransLinguaWindows;

public sealed class ContactMemory : IDisposable
{
	public delegate Task<ContactProfile?> ProfileUpdater(AppSettings settings, ContactProfile? current, IReadOnlyList<ContactExchange> exchanges, CancellationToken cancellationToken);

	private sealed class Pending
	{
		public readonly List<ContactExchange> Items = new List<ContactExchange>();

		public DateTime LastAddedUtc;
	}

	public static readonly TimeSpan Lifetime = TimeSpan.FromDays(90.0);

	public const int UpdateAfterExchanges = 6;

	public const int IdleMinimumExchanges = 2;

	public static readonly TimeSpan IdleUpdateAfter = TimeSpan.FromMinutes(2.0);

	private static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(10.0);

	private const int MaxPending = 12;

	private const int MaxLoaded = 64;

	private static readonly Regex ValidKey = new Regex("^[0-9a-f]{8,64}$", RegexOptions.Compiled);

	private readonly object _gate = new object();

	private readonly Dictionary<string, ContactProfile?> _loaded = new Dictionary<string, ContactProfile>(StringComparer.Ordinal);

	private readonly Dictionary<string, Pending> _pending = new Dictionary<string, Pending>(StringComparer.Ordinal);

	private readonly HashSet<string> _updating = new HashSet<string>(StringComparer.Ordinal);

	private readonly string? _directory;

	private readonly Func<string, string> _protect;

	private readonly Func<string, string> _unprotect;

	private readonly Func<DateTime> _clock;

	private Func<AppSettings>? _settings;

	private ProfileUpdater? _updater;

	private Timer? _timer;

	private CancellationTokenSource _stop = new CancellationTokenSource();

	private DateTime _retryAfterUtc = DateTime.MinValue;

	public static ContactMemory Shared { get; } = new ContactMemory();

	public string Directory => _directory ?? Path.Combine(AppDataPaths.RootDirectory, "Profiles");

	public int Count
	{
		get
		{
			try
			{
				return System.IO.Directory.Exists(Directory) ? System.IO.Directory.EnumerateFiles(Directory, "*.bin").Count() : 0;
			}
			catch
			{
				return 0;
			}
		}
	}

	public ContactMemory(string? directory = null, Func<string, string>? protect = null, Func<string, string>? unprotect = null, Func<DateTime>? clock = null)
	{
		_directory = directory;
		_protect = protect ?? new Func<string, string>(TransLinguaWindows.SecretProtector.Protect);
		_unprotect = unprotect ?? new Func<string, string>(TransLinguaWindows.SecretProtector.Unprotect);
		_clock = clock ?? ((Func<DateTime>)(() => DateTime.UtcNow));
	}

	public static bool IsValidKey(string? key)
	{
		if (!string.IsNullOrEmpty(key))
		{
			return ValidKey.IsMatch(key);
		}
		return false;
	}

	public void Start(Func<AppSettings> settings, ProfileUpdater updater, bool timer = true)
	{
		_settings = settings;
		_updater = updater;
		if (!timer || _timer != null)
		{
			return;
		}
		_timer = new Timer(delegate
		{
			try
			{
				Tick();
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("contact.tick", error);
			}
		}, null, TimeSpan.FromSeconds(30.0), TimeSpan.FromSeconds(30.0));
		Task.Run(delegate
		{
			try
			{
				int num = SweepExpired();
				if (num > 0)
				{
					DiagnosticLog.Info("contact.expired", $"count={num}");
				}
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("contact.sweep", error);
			}
		});
	}

	private string PathFor(string key)
	{
		return Path.Combine(Directory, key + ".bin");
	}

	public ContactProfile? Get(string key)
	{
		if (!IsValidKey(key))
		{
			return null;
		}
		lock (_gate)
		{
			if (!_loaded.TryGetValue(key, out ContactProfile value))
			{
				value = Load(key);
				if (_loaded.Count >= 64)
				{
					_loaded.Clear();
				}
				_loaded[key] = value;
			}
			if (value != null && _clock() - value.UpdatedUtc > Lifetime)
			{
				DeleteFile(key);
				_loaded[key] = null;
				return null;
			}
			return value;
		}
	}

	private ContactProfile? Load(string key)
	{
		string path = PathFor(key);
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			string text = _unprotect(File.ReadAllText(path));
			if (string.IsNullOrWhiteSpace(text))
			{
				DeleteFile(key);
				return null;
			}
			return JsonSerializer.Deserialize<ContactProfile>(text)?.Normalized();
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("contact.load", error);
			DeleteFile(key);
			return null;
		}
	}

	public void Save(string key, ContactProfile profile)
	{
		if (!IsValidKey(key))
		{
			throw new ArgumentException("invalid contact key", "key");
		}
		ContactProfile contactProfile = profile.Normalized();
		lock (_gate)
		{
			if (contactProfile.IsEmpty)
			{
				DeleteFile(key);
				_loaded[key] = null;
				return;
			}
			System.IO.Directory.CreateDirectory(Directory);
			string text = PathFor(key);
			string text2 = text + ".tmp";
			File.WriteAllText(text2, _protect(JsonSerializer.Serialize(contactProfile)));
			File.Move(text2, text, overwrite: true);
			_loaded[key] = contactProfile;
		}
	}

	public bool Delete(string key)
	{
		if (!IsValidKey(key))
		{
			return false;
		}
		lock (_gate)
		{
			_pending.Remove(key);
			_updating.Remove(key);
			_loaded[key] = null;
			return DeleteFile(key);
		}
	}

	public int DeleteAll()
	{
		lock (_gate)
		{
			_pending.Clear();
			_updating.Clear();
			_loaded.Clear();
			int num = 0;
			try
			{
				if (System.IO.Directory.Exists(Directory))
				{
					string[] array = System.IO.Directory.EnumerateFiles(Directory, "*.bin*").ToArray();
					foreach (string path in array)
					{
						try
						{
							File.Delete(path);
							num++;
						}
						catch
						{
						}
					}
				}
			}
			catch (Exception error)
			{
				DiagnosticLog.Error("contact.delete_all", error);
			}
			return num;
		}
	}

	public int SweepExpired()
	{
		int num = 0;
		lock (_gate)
		{
			if (!System.IO.Directory.Exists(Directory))
			{
				return 0;
			}
			string[] array = System.IO.Directory.EnumerateFiles(Directory, "*.bin").ToArray();
			for (int i = 0; i < array.Length; i++)
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(array[i]);
				if (IsValidKey(fileNameWithoutExtension))
				{
					ContactProfile contactProfile = Load(fileNameWithoutExtension);
					if (contactProfile != null && _clock() - contactProfile.UpdatedUtc > Lifetime && DeleteFile(fileNameWithoutExtension))
					{
						_loaded.Remove(fileNameWithoutExtension);
						num++;
					}
				}
			}
			return num;
		}
	}

	private bool DeleteFile(string key)
	{
		try
		{
			string path = PathFor(key);
			if (File.Exists(path))
			{
				File.Delete(path);
				return true;
			}
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("contact.delete", error);
		}
		return false;
	}

	public void ClearPending()
	{
		lock (_gate)
		{
			_pending.Clear();
			_updating.Clear();
		}
	}

	public int PendingCount(string key)
	{
		lock (_gate)
		{
			Pending value;
			return _pending.TryGetValue(key, out value) ? value.Items.Count : 0;
		}
	}

	public void Record(string key, ContactExchange exchange)
	{
		AppSettings appSettings = _settings?.Invoke();
		if (appSettings == null || !appSettings.UseContactMemory || appSettings.ConnectionMode == "gateway" || !IsValidKey(key) || string.IsNullOrWhiteSpace(exchange.Source) || string.IsNullOrWhiteSpace(exchange.Translation))
		{
			return;
		}
		ContactExchange item = new ContactExchange((exchange.Direction == "outgoing") ? "outgoing" : "incoming", Trim(exchange.Source, 400), Trim(exchange.Translation, 400));
		bool flag;
		lock (_gate)
		{
			if (!_pending.TryGetValue(key, out Pending value))
			{
				Pending pending = (_pending[key] = new Pending());
				value = pending;
			}
			value.Items.RemoveAll((ContactExchange x) => string.Equals(x.Source, item.Source, StringComparison.Ordinal));
			value.Items.Add(item);
			if (value.Items.Count > 12)
			{
				value.Items.RemoveRange(0, value.Items.Count - 12);
			}
			value.LastAddedUtc = _clock();
			flag = value.Items.Count >= 6 && !_updating.Contains(key) && _clock() >= _retryAfterUtc;
		}
		if (flag)
		{
			UpdateAsync(key, _stop.Token);
		}
	}

	public void Tick()
	{
		string[] array;
		lock (_gate)
		{
			if (_clock() < _retryAfterUtc)
			{
				return;
			}
			DateTime now = _clock();
			array = _pending.Where<KeyValuePair<string, Pending>>(delegate(KeyValuePair<string, Pending> x)
			{
				KeyValuePair<string, Pending> keyValuePair = x;
				if (keyValuePair.Value.Items.Count >= 2)
				{
					DateTime dateTime = now;
					keyValuePair = x;
					if (dateTime - keyValuePair.Value.LastAddedUtc >= IdleUpdateAfter)
					{
						HashSet<string> updating = _updating;
						keyValuePair = x;
						return !updating.Contains(keyValuePair.Key);
					}
				}
				return false;
			}).Select(delegate(KeyValuePair<string, Pending> x)
			{
				KeyValuePair<string, Pending> keyValuePair = x;
				return keyValuePair.Key;
			}).ToArray();
		}
		string[] array2 = array;
		foreach (string key in array2)
		{
			UpdateAsync(key, _stop.Token);
		}
	}

	public async Task<bool> UpdateAsync(string key, CancellationToken cancellationToken = default(CancellationToken))
	{
		AppSettings appSettings = _settings?.Invoke();
		ProfileUpdater updater = _updater;
		if (appSettings == null || updater == null || !appSettings.UseContactMemory || appSettings.ConnectionMode == "gateway")
		{
			ClearPending();
			return false;
		}
		ContactExchange[] exchanges;
		lock (_gate)
		{
			if (_updating.Contains(key) || !_pending.TryGetValue(key, out Pending value) || value.Items.Count == 0)
			{
				return false;
			}
			exchanges = value.Items.ToArray();
			value.Items.Clear();
			_updating.Add(key);
		}
		try
		{
			ContactProfile current = Get(key);
			ContactProfile contactProfile = await updater(appSettings.Clone(), current, exchanges, cancellationToken);
			AppSettings appSettings2 = _settings?.Invoke();
			if (appSettings2 == null || !appSettings2.UseContactMemory)
			{
				return false;
			}
			lock (_gate)
			{
				if (!_updating.Contains(key))
				{
					return false;
				}
			}
			if (contactProfile == null)
			{
				return false;
			}
			ContactProfile contactProfile2 = contactProfile.Normalized();
			if (contactProfile2.IsEmpty)
			{
				DiagnosticLog.Info("contact.update", $"result=empty exchanges={exchanges.Length}");
				return false;
			}
			contactProfile2.UpdatedUtc = _clock();
			Save(key, contactProfile2);
			DiagnosticLog.Info("contact.update", $"result=saved exchanges={exchanges.Length} chars={contactProfile2.CharacterCount}");
			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("contact.update", error, $"exchanges={exchanges.Length}");
			lock (_gate)
			{
				_retryAfterUtc = _clock() + FailureBackoff;
				if (_updating.Contains(key))
				{
					if (!_pending.TryGetValue(key, out Pending value2))
					{
						Pending pending = (_pending[key] = new Pending());
						value2 = pending;
					}
					ContactExchange[] collection = exchanges.Where((ContactExchange x) => !value2.Items.Any((ContactExchange y) => y.Source == x.Source)).ToArray();
					value2.Items.InsertRange(0, collection);
					if (value2.Items.Count > 12)
					{
						value2.Items.RemoveRange(0, value2.Items.Count - 12);
					}
					value2.LastAddedUtc = _clock();
				}
			}
			return false;
		}
		finally
		{
			lock (_gate)
			{
				_updating.Remove(key);
			}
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
		ClearPending();
	}

	private static string Trim(string text, int max)
	{
		string text2 = text.Trim();
		if (text2.Length <= max)
		{
			return text2;
		}
		int num = max;
		if (char.IsHighSurrogate(text2[num - 1]))
		{
			num--;
		}
		return text2.Substring(0, num);
	}
}
