using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

public sealed class TranslationCache
{
	public sealed record Entry(AssistantResult Result, ChatContextSnapshot Context, string ContextLabel, bool Pretranslated = false);

	private sealed class Node
	{
		public string Key = "";

		public Entry Value;

		public DateTime CreatedUtc;
	}

	public const int DefaultCapacity = 300;

	public static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(30.0);

	private const string Version = "1.9.5";

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled);

	private readonly object _gate = new object();

	private readonly Dictionary<string, LinkedListNode<Node>> _map = new Dictionary<string, LinkedListNode<Node>>(StringComparer.Ordinal);

	private readonly LinkedList<Node> _order = new LinkedList<Node>();

	private readonly int _capacity;

	private readonly TimeSpan _lifetime;

	private readonly Func<DateTime> _clock;

	public static TranslationCache Shared { get; } = new TranslationCache();

	public int Count
	{
		get
		{
			lock (_gate)
			{
				return _map.Count;
			}
		}
	}

	public TranslationCache(int capacity = 300, TimeSpan? lifetime = null, Func<DateTime>? clock = null)
	{
		_capacity = Math.Max(1, capacity);
		_lifetime = lifetime ?? DefaultLifetime;
		_clock = clock ?? ((Func<DateTime>)(() => DateTime.UtcNow));
	}

	public static string KeyFor(nint chatHandle, string appId, string action, string text, string sourceLanguage, string targetLanguage, string tone, string direction, string? glossary)
	{
		string s = string.Join("\u001f", "1.9.5", appId ?? "", ((long)chatHandle).ToString(), action ?? "", Normalize(text), sourceLanguage ?? "", targetLanguage ?? "", tone ?? "", direction ?? "", (glossary ?? "").Trim());
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
	}

	public Entry? TryGet(string key)
	{
		lock (_gate)
		{
			if (!_map.TryGetValue(key, out LinkedListNode<Node> value))
			{
				return null;
			}
			if (_clock() - value.Value.CreatedUtc >= _lifetime)
			{
				_order.Remove(value);
				_map.Remove(key);
				return null;
			}
			_order.Remove(value);
			_order.AddFirst(value);
			return value.Value.Value;
		}
	}

	public void Put(string key, Entry entry)
	{
		if (string.IsNullOrEmpty(key) || entry?.Result == null || string.IsNullOrWhiteSpace(entry.Result.Result))
		{
			return;
		}
		lock (_gate)
		{
			if (_map.TryGetValue(key, out LinkedListNode<Node> value))
			{
				_order.Remove(value);
				_map.Remove(key);
			}
			LinkedListNode<Node> value2 = _order.AddFirst(new Node
			{
				Key = key,
				Value = entry,
				CreatedUtc = _clock()
			});
			_map[key] = value2;
			while (_map.Count > _capacity && _order.Last != null)
			{
				_map.Remove(_order.Last.Value.Key);
				_order.RemoveLast();
			}
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_map.Clear();
			_order.Clear();
		}
	}

	private static string Normalize(string? text)
	{
		return Spaces.Replace(text ?? "", " ").Trim();
	}
}
