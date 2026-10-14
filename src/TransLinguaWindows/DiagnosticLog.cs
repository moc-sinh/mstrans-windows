using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace TransLinguaWindows;

public static class DiagnosticLog
{
	private const long MaxFileBytes = 2097152L;

	private const int RetentionDays = 7;

	private const int MaxFiles = 8;

	private static readonly object Gate = new object();

	private static bool _initialized;

	private static readonly ConcurrentQueue<string> Pending = new ConcurrentQueue<string>();

	private static int _flushScheduled;

	public static string DirectoryPath => AppDataPaths.LogsDirectory;

	public static void Initialize()
	{
		lock (Gate)
		{
			if (_initialized)
			{
				return;
			}
			_initialized = true;
			try
			{
				Directory.CreateDirectory(DirectoryPath);
				CleanupLocked();
				AppDomain.CurrentDomain.ProcessExit += delegate
				{
					Flush();
				};
			}
			catch
			{
			}
		}
	}

	public static void Info(string eventName, string? detail = null)
	{
		Write("INFO", eventName, detail);
	}

	public static void Warn(string eventName, string? detail = null)
	{
		Write("WARN", eventName, detail);
	}

	public static void Error(string eventName, Exception? error = null, string? detail = null)
	{
		string text = error?.GetType().Name;
		string text2 = ((error == null) ? null : $"0x{error.HResult:X8}");
		string detail2 = string.Join(" ", from x in new string[3] { detail, text, text2 }
			where !string.IsNullOrWhiteSpace(x)
			select (x));
		Write("ERROR", eventName, detail2);
	}

	public static string VersionLabel()
	{
		try
		{
			return AppIdentity.DisplayVersion;
		}
		catch
		{
			return "unknown";
		}
	}

	private static void Write(string level, string eventName, string? detail)
	{
		try
		{
			Initialize();
			string value = Sanitize(eventName, 96);
			string text = Sanitize(detail, 700);
			Pending.Enqueue($"{DateTimeOffset.UtcNow:O}\t{level}\tpid={Environment.ProcessId}\t{value}" + ((text.Length == 0) ? "" : ("\t" + text)) + Environment.NewLine);
			if (level != "INFO")
			{
				Flush();
			}
			else if (Interlocked.Exchange(ref _flushScheduled, 1) == 0)
			{
				ThreadPool.QueueUserWorkItem(delegate
				{
					Thread.Sleep(250);
					Interlocked.Exchange(ref _flushScheduled, 0);
					Flush();
				});
			}
		}
		catch
		{
		}
	}

	public static void Flush()
	{
		try
		{
			lock (Gate)
			{
				StringBuilder stringBuilder = new StringBuilder();
				string result;
				while (Pending.TryDequeue(out result))
				{
					stringBuilder.Append(result);
				}
				if (stringBuilder.Length != 0)
				{
					string text = stringBuilder.ToString();
					Directory.CreateDirectory(DirectoryPath);
					string text2 = CurrentPath();
					if (!File.Exists(text2) || new FileInfo(text2).Length + Encoding.UTF8.GetByteCount(text) <= 2097152)
					{
						File.AppendAllText(text2, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
					}
				}
			}
		}
		catch
		{
		}
	}

	private static string CurrentPath()
	{
		return Path.Combine(DirectoryPath, $"mstrans-{DateTime.UtcNow:yyyyMMdd}.log");
	}

	private static string Sanitize(string? value, int max)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return "";
		}
		string text = value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
			.Trim();
		while (text.Contains("  ", StringComparison.Ordinal))
		{
			text = text.Replace("  ", " ", StringComparison.Ordinal);
		}
		if (text.Length > max)
		{
			return text.Substring(0, max);
		}
		return text;
	}

	private static void CleanupLocked()
	{
		try
		{
			DateTime cutoff = DateTime.UtcNow.AddDays(-7.0);
			FileInfo[] array = (from x in (from x in new DirectoryInfo(DirectoryPath).GetFiles("mstrans-*.log")
					orderby x.LastWriteTimeUtc descending
					select x).ToList()
				where x.LastWriteTimeUtc < cutoff
				select x).ToArray();
			foreach (FileInfo fileInfo in array)
			{
				try
				{
					fileInfo.Delete();
				}
				catch
				{
				}
			}
			foreach (FileInfo item in (from x in new DirectoryInfo(DirectoryPath).GetFiles("mstrans-*.log")
				orderby x.LastWriteTimeUtc descending
				select x).ToList().Skip(8))
			{
				try
				{
					item.Delete();
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}
}
