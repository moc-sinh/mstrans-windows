using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace TransLinguaWindows;

public static class OcrStore
{
	private static readonly object Gate = new object();

	private static string? _verifiedRoot;

	private static (string Path, long Length, DateTime WriteUtc)[] _verifiedFiles = Array.Empty<(string, long, DateTime)>();

	public static string EnsureRoot()
	{
		lock (Gate)
		{
			if (_verifiedRoot != null && StillValid())
			{
				return _verifiedRoot;
			}
			_verifiedRoot = null;
			List<string> files;
			string text = EnsureRootFull(out files);
			_verifiedFiles = files.Select(delegate(string x)
			{
				FileInfo fileInfo = new FileInfo(x);
				return (x: x, Length: fileInfo.Length, LastWriteTimeUtc: fileInfo.LastWriteTimeUtc);
			}).ToArray();
			_verifiedRoot = text;
			return text;
		}
	}

	private static bool StillValid()
	{
		try
		{
			(string, long, DateTime)[] verifiedFiles = _verifiedFiles;
			(string, long, DateTime)[] array = verifiedFiles;
			for (int i = 0; i < array.Length; i++)
			{
				(string, long, DateTime) tuple = array[i];
				FileInfo fileInfo = new FileInfo(tuple.Item1);
				if (!fileInfo.Exists || fileInfo.Length != tuple.Item2 || fileInfo.LastWriteTimeUtc != tuple.Item3 || (fileInfo.Attributes & FileAttributes.ReparsePoint) != FileAttributes.None)
				{
					return false;
				}
			}
			return verifiedFiles.Length != 0;
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static string EnsureRootFull(out List<string> files)
	{
		files = new List<string>();
		using Stream stream = typeof(OcrStore).Assembly.GetManifestResourceStream("MSTrans.OcrPack.zip") ?? throw new InvalidOperationException("Bản app thiếu bộ OCR tích hợp. Tải lại MSTrans 1.10.3.");
		string text = Convert.ToHexString(SHA256.HashData(stream));
		stream.Position = 0L;
		using ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
		using Stream utf8Json = zipArchive.GetEntry("manifest.json")?.Open() ?? throw new InvalidOperationException("Bộ OCR tích hợp không hợp lệ. Tải lại app.");
		Dictionary<string, string> dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(utf8Json) ?? throw new InvalidOperationException("Không đọc được thông tin bộ OCR.");
		if (dictionary.Count < 13 || dictionary.Count > 32)
		{
			throw new InvalidOperationException("Bộ OCR không đầy đủ.");
		}
		string text2 = Path.Combine(AppDataPaths.RootDirectory, "OCR", "pack-" + text.Substring(0, 20));
		Directory.CreateDirectory(text2);
		foreach (KeyValuePair<string, string> item in dictionary)
		{
			if (!SafeEntry(item.Key))
			{
				throw new InvalidOperationException("Đường dẫn bộ OCR không hợp lệ.");
			}
			string fullPath = Path.GetFullPath(Path.Combine(text2, item.Key.Replace('/', Path.DirectorySeparatorChar)));
			if (!fullPath.StartsWith(text2 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException("Đường dẫn bộ OCR không hợp lệ.");
			}
			string? directoryName = Path.GetDirectoryName(fullPath);
			Directory.CreateDirectory(directoryName);
			string text3 = directoryName;
			while (text3.Length >= text2.Length)
			{
				if ((File.GetAttributes(text3) & FileAttributes.ReparsePoint) != FileAttributes.None)
				{
					throw new InvalidOperationException("Thư mục OCR bị chuyển hướng. Đóng app và chọn thư mục dữ liệu thông thường.");
				}
				text3 = Path.GetDirectoryName(text3);
			}
			files.Add(fullPath);
			if (Valid(fullPath, item.Value))
			{
				continue;
			}
			ZipArchiveEntry zipArchiveEntry = zipArchive.GetEntry(item.Key) ?? throw new InvalidOperationException("Bộ OCR thiếu dữ liệu.");
			if (zipArchiveEntry.Length <= 0 || zipArchiveEntry.Length > 15000000)
			{
				throw new InvalidOperationException("Dữ liệu OCR không hợp lệ.");
			}
			string text4 = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
			try
			{
				using (Stream stream2 = zipArchiveEntry.Open())
				{
					using FileStream fileStream = new FileStream(text4, FileMode.CreateNew, FileAccess.Write, FileShare.None);
					stream2.CopyTo(fileStream);
					fileStream.Flush(flushToDisk: true);
				}
				if (!Valid(text4, item.Value))
				{
					throw new InvalidOperationException("Bộ OCR hỏng. Tải lại app.");
				}
				File.Move(text4, fullPath, overwrite: true);
			}
			finally
			{
				if (File.Exists(text4))
				{
					File.Delete(text4);
				}
			}
		}
		DiagnosticLog.Info("ocr.dependencies.ready", $"files={dictionary.Count}");
		RemoveStalePacks(text2);
		return text2;
	}

	private static void RemoveStalePacks(string current)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(current);
			if (directoryName == null || !Directory.Exists(directoryName))
			{
				return;
			}
			int num = 0;
			foreach (string item in Directory.EnumerateDirectories(directoryName, "pack-*"))
			{
				if (!string.Equals(Path.GetFullPath(item), Path.GetFullPath(current), StringComparison.OrdinalIgnoreCase) && (File.GetAttributes(item) & FileAttributes.ReparsePoint) == 0)
				{
					try
					{
						Directory.Delete(item, recursive: true);
						num++;
					}
					catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
					{
					}
				}
			}
			if (num > 0)
			{
				DiagnosticLog.Info("ocr.dependencies.cleaned", $"packs={num}");
			}
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("ocr.dependencies.clean", error);
		}
	}

	private static bool SafeEntry(string name)
	{
		if (!Path.IsPathRooted(name) && !name.Contains('\\') && !name.Contains(':'))
		{
			return !name.Split('/').Any((string x) => ((x != null && x.Length == 0) || x == "." || x == "..") ? true : false);
		}
		return false;
	}

	private static bool Valid(string path, string expected)
	{
		if (!File.Exists(path))
		{
			return false;
		}
		if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != FileAttributes.None)
		{
			throw new InvalidOperationException("File OCR bị chuyển hướng. Đóng app và kiểm tra thư mục OCR.");
		}
		using FileStream source = File.OpenRead(path);
		return string.Equals(Convert.ToHexString(SHA256.HashData(source)), expected, StringComparison.OrdinalIgnoreCase);
	}
}
