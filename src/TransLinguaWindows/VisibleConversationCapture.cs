using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Tesseract;

namespace TransLinguaWindows;

public static class VisibleConversationCapture
{
	private static readonly SemaphoreSlim OcrGate = new SemaphoreSlim(1, 1);

	private static readonly TimeSpan OcrEngineIdleRelease = TimeSpan.FromMinutes(5.0);

	private static TesseractEngine? _ocrEngine;

	private static string _ocrEngineKey = "";

	private static Timer? _ocrEngineIdleTimer;

	public static readonly IReadOnlyList<(string Code, string Name)> OcrLanguages = new(string, string)[6]
	{
		("eng+vie+chi_sim+chi_tra", "Anh · Việt · Trung"),
		("eng+rus", "Nga · Anh"),
		("eng+lit", "Litva · Anh"),
		("eng+jpn", "Nhật · Anh"),
		("eng+kor", "Hàn · Anh"),
		("eng+tha", "Thái · Anh")
	};

	private static TesseractEngine OcrEngineFor(string root, string language)
	{
		string text = root + "|" + language;
		if (_ocrEngine != null && string.Equals(_ocrEngineKey, text, StringComparison.Ordinal))
		{
			return _ocrEngine;
		}
		DisposeOcrEngine();
		Stopwatch stopwatch = Stopwatch.StartNew();
		TesseractEnviornment.CustomSearchPath = root;
		_ocrEngine = new TesseractEngine(Path.Combine(root, "tessdata"), language, EngineMode.LstmOnly);
		_ocrEngineKey = text;
		DiagnosticLog.Info("ocr.engine.created", $"language={language} ms={stopwatch.ElapsedMilliseconds}");
		return _ocrEngine;
	}

	private static void DisposeOcrEngine()
	{
		TesseractEngine ocrEngine = _ocrEngine;
		_ocrEngine = null;
		_ocrEngineKey = "";
		try
		{
			ocrEngine?.Dispose();
		}
		catch
		{
		}
	}

	private static void ScheduleOcrEngineRelease()
	{
		if (_ocrEngineIdleTimer == null)
		{
			_ocrEngineIdleTimer = new Timer(ReleaseIdleOcrEngine, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}
		_ocrEngineIdleTimer.Change(OcrEngineIdleRelease, Timeout.InfiniteTimeSpan);
	}

	private static void ReleaseIdleOcrEngine(object? state)
	{
		if (!OcrGate.Wait(0))
		{
			return;
		}
		try
		{
			if (_ocrEngine != null)
			{
				DisposeOcrEngine();
				DiagnosticLog.Info("ocr.engine.released", "reason=idle");
			}
		}
		finally
		{
			OcrGate.Release();
		}
	}

	private static void Observe(Task task)
	{
		task.ContinueWith(delegate(Task t)
		{
			_ = t.Exception;
		}, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
	}

	public static async Task<ConversationSnapshot> ReadOcrAsync(byte[] pixels, string language, CancellationToken token)
	{
		if (!OcrLanguages.Any(((string Code, string Name) x) => x.Code == language))
		{
			throw new InvalidOperationException("Bộ nhận diện chữ không hợp lệ.");
		}
		if (!(await OcrGate.WaitAsync(0, token)))
		{
			throw new InvalidOperationException("Bộ nhận diện chữ đang xử lý. Chờ một chút rồi thử lại.");
		}
		Task<ConversationSnapshot> task = Task.Run(delegate
		{
			bool flag = false;
			try
			{
				TesseractEngine tesseractEngine = OcrEngineFor(OcrStore.EnsureRoot(), language);
				using Pix image = Pix.LoadFromMemory(NormalizeContrast(pixels));
				using Page page = tesseractEngine.Process(image, PageSegMode.SparseText);
				using ResultIterator resultIterator = page.GetIterator();
				List<(Tesseract.Rect, string)> list = new List<(Tesseract.Rect, string)>();
				resultIterator.Begin();
				do
				{
					string text = resultIterator.GetText(PageIteratorLevel.TextLine)?.Trim();
					if (!string.IsNullOrWhiteSpace(text) && resultIterator.TryGetBoundingBox(PageIteratorLevel.TextLine, out var bounds))
					{
						list.Add((bounds, text));
					}
				}
				while (resultIterator.Next(PageIteratorLevel.TextLine));
				flag = true;
				string[] lines = list.OrderBy(x => x.Item1.Y1).ThenBy(x => x.Item1.X1).Select(x => x.Item2).ToArray();
				ConversationPolicy.Validate(lines);
				return new ConversationSnapshot(lines, "Nhận diện chữ trên máy (OCR)", page.GetMeanConfidence() * 100f);
			}
			catch (DllNotFoundException)
			{
				throw new InvalidOperationException("Không mở được thư viện OCR. Cài Microsoft Visual C++ 2015–2022 x64 rồi mở lại app.");
			}
			catch (TargetInvocationException ex4) when (((Func<bool>)delegate
			{
				// Could not convert BlockContainer to single expression
				TargetInvocationException ex5 = ex4;
				return ((Func<bool>)delegate
				{
					Exception baseException = ex5.GetBaseException();
					return ((baseException is DllNotFoundException || baseException is BadImageFormatException) ? 1 : 0) != 0;
				})();
			}).Invoke())
			{
				throw new InvalidOperationException("Không tải được thư viện OCR trên máy. Kiểm tra Visual C++ x64 và dùng đúng bản MSTrans x64.");
			}
			catch (TesseractException)
			{
				throw new InvalidOperationException("Bộ OCR chưa khởi động được. Đóng app và mở lại; nếu vẫn lỗi, dùng chức năng kiểm tra OCR trong gói tải.");
			}
			catch (UnauthorizedAccessException)
			{
				throw new InvalidOperationException("Windows không cho ghi bộ OCR vào thư mục dữ liệu MSTrans. Kiểm tra quyền ghi hoặc bảo vệ thư mục.");
			}
			catch (IOException)
			{
				throw new InvalidOperationException("Không chuẩn bị được bộ OCR trên ổ đĩa. Kiểm tra dung lượng và quyền ghi, rồi mở lại app.");
			}
			finally
			{
				if (!flag)
				{
					DisposeOcrEngine();
				}
				else if (_ocrEngine != null)
				{
					ScheduleOcrEngineRelease();
				}
				OcrGate.Release();
			}
		});
		try
		{
			return await task.WaitAsync(TimeSpan.FromSeconds(20.0), token);
		}
		catch (TimeoutException)
		{
			Observe(task);
			throw new InvalidOperationException("Đọc chữ quá lâu. Chọn vùng nhỏ hơn rồi thử lại.");
		}
		catch (OperationCanceledException)
		{
			Observe(task);
			throw;
		}
	}

	// Text lines with their boxes (in bitmap pixels) for screen-read chat context. Shares the engine and gate
	// with F4; returns null when the engine stays busy longer than waitMs or OCR fails.
	internal static List<ChatScreen.Line>? OcrLines(Bitmap prepared, string language, int waitMs)
	{
		if (!OcrGate.Wait(waitMs))
		{
			return null;
		}
		bool ok = false;
		try
		{
			TesseractEngine engine = OcrEngineFor(OcrStore.EnsureRoot(), language);
			using MemoryStream stream = new MemoryStream();
			prepared.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
			using Pix image = Pix.LoadFromMemory(stream.ToArray());
			using Page page = engine.Process(image, PageSegMode.SparseText);
			using ResultIterator iterator = page.GetIterator();
			List<ChatScreen.Line> lines = new List<ChatScreen.Line>();
			iterator.Begin();
			do
			{
				string text = iterator.GetText(PageIteratorLevel.TextLine)?.Trim();
				if (!string.IsNullOrWhiteSpace(text) && iterator.TryGetBoundingBox(PageIteratorLevel.TextLine, out var box))
				{
					lines.Add(new ChatScreen.Line(box.X1, box.Y1, box.X2, box.Y2, text));
				}
			}
			while (iterator.Next(PageIteratorLevel.TextLine));
			ok = true;
			return lines;
		}
		catch (Exception error)
		{
			DiagnosticLog.Error("ocr.lines.failed", error);
			return null;
		}
		finally
		{
			if (!ok)
			{
				DisposeOcrEngine();
			}
			else if (_ocrEngine != null)
			{
				ScheduleOcrEngineRelease();
			}
			OcrGate.Release();
		}
	}

	private static byte[] NormalizeContrast(byte[] pixels)
	{
		using MemoryStream stream = new MemoryStream(pixels);
		using Bitmap bitmap = new Bitmap(stream);
		long num = 0L;
		int num2 = 0;
		for (int i = 0; i < bitmap.Height; i += Math.Max(1, bitmap.Height / 32))
		{
			for (int j = 0; j < bitmap.Width; j += Math.Max(1, bitmap.Width / 32))
			{
				Color pixel = bitmap.GetPixel(j, i);
				num += (299 * pixel.R + 587 * pixel.G + 114 * pixel.B) / 1000;
				num2++;
			}
		}
		if (num / Math.Max(1, num2) >= 140)
		{
			return pixels;
		}
		using Bitmap bitmap2 = new Bitmap(bitmap.Width, bitmap.Height);
		using ImageAttributes imageAttributes = new ImageAttributes();
		imageAttributes.SetColorMatrix(new ColorMatrix(new float[5][]
		{
			new float[5] { -1f, 0f, 0f, 0f, 0f },
			new float[5] { 0f, -1f, 0f, 0f, 0f },
			new float[5] { 0f, 0f, -1f, 0f, 0f },
			new float[5] { 0f, 0f, 0f, 1f, 0f },
			new float[5] { 1f, 1f, 1f, 0f, 1f }
		}));
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.DrawImage(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, imageAttributes);
		}
		using MemoryStream memoryStream = new MemoryStream();
		bitmap2.Save(memoryStream, System.Drawing.Imaging.ImageFormat.Png);
		return memoryStream.ToArray();
	}
}
