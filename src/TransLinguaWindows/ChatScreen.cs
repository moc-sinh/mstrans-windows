using System;
using System.Collections.Generic;
using System.Linq;

namespace TransLinguaWindows;

// Reads a chat's message column from screen pixels only. Talking to Zalo's UI Automation tree blocks
// Zalo's own UI thread (~17 ms per node, 2 h per 4 h of use in real logs), which is what made it lag.
// Pixels come from the screen, so this never touches the chat app's process.
public static class ChatScreen
{
	public sealed record Line(int Left, int Top, int Right, int Bottom, string Text);

	public sealed record Bubble(int Left, int Top, int Right, int Bottom, string Speaker, string Text, int Lines);

	private static bool Same(int a, int b, int tolerance = 6)
	{
		return Math.Abs(((a >> 16) & 0xFF) - ((b >> 16) & 0xFF)) <= tolerance && Math.Abs(((a >> 8) & 0xFF) - ((b >> 8) & 0xFF)) <= tolerance && Math.Abs((a & 0xFF) - (b & 0xFF)) <= tolerance;
	}

	// The message area is the region around the seed whose dominant colour is the chat background.
	// Panels (conversation list, header, compose box, info panel) have another colour or a separator line.
	public static PixelRect? FindMessageArea(int[] px, int width, int height, int seedX, int seedY)
	{
		if (px.Length != width * height || width < 200 || height < 200 || seedX < 0 || seedY < 0 || seedX >= width || seedY >= height)
		{
			return null;
		}
		int background = Dominant(px, width, Math.Max(0, seedX - width / 5), Math.Max(0, seedY - height / 4), Math.Min(width, seedX + width / 5), Math.Min(height, seedY + height / 4));
		int y0 = (int)(height * 0.12), y1 = (int)(height * 0.88);
		int left = seedX, right = seedX;
		while (left > 0 && BackgroundShare(px, width, left - 1, y0, y1, background) > 0.03)
		{
			left--;
		}
		while (right < width - 1 && BackgroundShare(px, width, right + 1, y0, y1, background) > 0.03)
		{
			right++;
		}
		if (right - left < width * 0.2)
		{
			return null;
		}
		// Rows belong to the area while both side margins show the background; small interruptions
		// (date chips, avatars at the edge) are tolerated, a run of 5 foreign rows ends the area.
		int margin = Math.Max(3, (right - left) / 200);
		bool Row(int y)
		{
			int hits = 0, total = 0;
			for (int x = left + margin; x < left + margin + 6 && x < right; x++, total++)
			{
				if (Same(px[y * width + x], background)) hits++;
			}
			for (int x = right - margin - 6; x < right - margin; x++, total++)
			{
				if (x > left && Same(px[y * width + x], background)) hits++;
			}
			return hits >= total * 0.7;
		}
		int top = seedY, miss = 0;
		for (int y = seedY; y >= 0; y--)
		{
			if (Row(y)) { top = y; miss = 0; }
			else if (++miss >= 5) break;
		}
		int bottom = seedY;
		miss = 0;
		for (int y = seedY; y < height; y++)
		{
			if (Row(y)) { bottom = y + 1; miss = 0; }
			else if (++miss >= 5) break;
		}
		if (bottom - top < height * 0.2)
		{
			return null;
		}
		return new PixelRect(left, top, right + 1, bottom);
	}

	private static double BackgroundShare(int[] px, int width, int x, int y0, int y1, int background)
	{
		int hits = 0, total = 0;
		for (int y = y0; y < y1; y += 3, total++)
		{
			if (Same(px[y * width + x], background)) hits++;
		}
		return total == 0 ? 0.0 : (double)hits / total;
	}

	private static int Dominant(int[] px, int width, int x0, int y0, int x1, int y1)
	{
		var counts = new Dictionary<int, int>();
		int stepX = Math.Max(1, (x1 - x0) / 120), stepY = Math.Max(1, (y1 - y0) / 120);
		for (int y = y0; y < y1; y += stepY)
		{
			for (int x = x0; x < x1; x += stepX)
			{
				int key = px[y * width + x] & 0xF8F8F8;
				counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
			}
		}
		int best = counts.OrderByDescending(kv => kv.Value).First().Key;
		// Return a real pixel of that bucket so the tolerance compares against an actual colour.
		for (int y = y0; y < y1; y += stepY)
		{
			for (int x = x0; x < x1; x += stepX)
			{
				if ((px[y * width + x] & 0xF8F8F8) == best) return px[y * width + x];
			}
		}
		return best;
	}

	// Lines that sit close together vertically and overlap horizontally form one bubble. The side is the
	// margin the bubble hugs: incoming bubbles start near the left edge, outgoing ones end near the right.
	public static List<Bubble> Group(IReadOnlyList<Line> lines, int areaWidth)
	{
		var sorted = lines.Where(l => l.Bottom > l.Top && !string.IsNullOrWhiteSpace(l.Text)).OrderBy(l => l.Top).ThenBy(l => l.Left).ToList();
		var result = new List<Bubble>();
		if (sorted.Count == 0)
		{
			return result;
		}
		int lineHeight = sorted.Select(l => l.Bottom - l.Top).OrderBy(h => h).ElementAt(sorted.Count / 2);
		var current = new List<Line> { sorted[0] };
		void Flush()
		{
			int l = current.Min(x => x.Left), t = current.Min(x => x.Top), r = current.Max(x => x.Right), b = current.Max(x => x.Bottom);
			double leftGap = l, rightGap = areaWidth - r;
			string speaker = Math.Abs(leftGap - rightGap) < areaWidth * 0.08 ? "unknown" : (leftGap < rightGap ? "them" : "me");
			result.Add(new Bubble(l, t, r, b, speaker, string.Join("\n", current.Select(x => x.Text)), current.Count));
		}
		for (int i = 1; i < sorted.Count; i++)
		{
			Line prev = current[current.Count - 1], line = sorted[i];
			int gap = line.Top - prev.Bottom;
			bool overlap = Math.Min(prev.Right, line.Right) - Math.Max(prev.Left, line.Left) > -lineHeight;
			bool sameSide = Side(line, areaWidth) == Side(current[0], areaWidth) || Side(line, areaWidth) == 0;
			if (gap <= lineHeight * 0.75 && overlap && sameSide)
			{
				current.Add(line);
			}
			else
			{
				Flush();
				current = new List<Line> { line };
			}
		}
		Flush();
		return result;
	}

	// Measured on Zalo 26.10 (dark theme, 150 %): binary text at native size reads Vietnamese diacritics
	// correctly (92 % confidence, ~0.3 s for the whole column); grey or upscaled images lose them.
	public const string OcrLanguage = "vie+eng+chi_sim";

	// Reads the visible message column of a chat window. Returns null when nothing could be read;
	// unchanged is true (and bubbles null) when the column looks exactly like the last read.
	public static List<Bubble>? Read(ChatWindowInfo chat, string lastSignature, bool force, out bool unchanged, out string signature, out string stats)
	{
		unchanged = false;
		signature = lastSignature;
		stats = "";
		var timer = System.Diagnostics.Stopwatch.StartNew();
		using System.Drawing.Bitmap? window = Capture(chat, out string how);
		if (window == null)
		{
			stats = "capture=failed";
			return null;
		}
		int width = window.Width, height = window.Height;
		int[] px = Pixels(window);
		PixelRect? found = FindMessageArea(px, width, height, (int)(width * 0.6), (int)(height * 0.5));
		if (!found.HasValue)
		{
			stats = $"capture={how} area=none";
			return null;
		}
		PixelRect area = found.Value;
		signature = Signature(px, width, area);
		if (!force && signature == lastSignature)
		{
			unchanged = true;
			return null;
		}
		long captureMs = timer.ElapsedMilliseconds;
		using System.Drawing.Bitmap crop = window.Clone(new System.Drawing.Rectangle(area.Left, area.Top, area.Width, area.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		PrepareForOcr(crop, binary: true);
		List<Line>? lines = VisibleConversationCapture.OcrLines(crop, OcrLanguage, 4000);
		if (lines == null)
		{
			stats = $"capture={how} ocr=busy";
			return null;
		}
		List<Bubble> bubbles = Group(lines, area.Width);
		stats = $"capture={how} capture_ms={captureMs} ocr_ms={timer.ElapsedMilliseconds - captureMs} lines={lines.Count}";
		return bubbles;
	}

	private static int[] Pixels(System.Drawing.Bitmap bitmap)
	{
		var data = bitmap.LockBits(new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		try
		{
			int[] px = new int[bitmap.Width * bitmap.Height];
			for (int y = 0; y < bitmap.Height; y++)
			{
				System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, px, y * bitmap.Width, bitmap.Width);
			}
			return px;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	// Sampled hash of the column: a new message, a scroll or a chat switch changes it.
	public static string Signature(int[] px, int width, PixelRect area)
	{
		ulong hash = 14695981039346656037UL;
		for (int y = area.Top; y < area.Bottom; y += 5)
		{
			for (int x = area.Left; x < area.Right; x += 7)
			{
				hash = (hash ^ (uint)(px[y * width + x] & 0xF0F0F0)) * 1099511628211UL;
			}
		}
		return $"{area.Left},{area.Top},{area.Width},{area.Height}:{hash:X16}";
	}

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc callback, IntPtr param);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern bool IsWindowVisible(IntPtr hwnd);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern bool IsIconic(IntPtr hwnd);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

	[System.Runtime.InteropServices.DllImport("user32.dll")]
	private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

	private delegate bool EnumProc(IntPtr hwnd, IntPtr param);

	private struct NativeRect
	{
		public int Left, Top, Right, Bottom;
	}

	// Screen pixels when the chat window is in front and nothing covers it (MSTrans's popup and chip do not count: they
	// are left out of screen captures); otherwise the window's own content through DWM (PW_RENDERFULLCONTENT). Neither
	// asks the chat app for its UI tree.
	private static System.Drawing.Bitmap? Capture(ChatWindowInfo chat, out string how)
	{
		PixelRect bounds = chat.Bounds;
		how = "none";
		if (bounds.Width < 200 || bounds.Height < 200 || (long)bounds.Width * bounds.Height > 40000000)
		{
			return null;
		}
		var bitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		try
		{
			PixelRect inner = new PixelRect(bounds.Left + 16, bounds.Top + 16, bounds.Right - 16, bounds.Bottom - 16);
			bool onScreen = ChatWindows.GetForegroundWindow() == chat.Handle && ChatWindows.IsRegionUnobscured(chat, inner) && !OwnWindowOver(bounds);
			using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
			{
				if (onScreen)
				{
					graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bitmap.Size, System.Drawing.CopyPixelOperation.SourceCopy);
					how = "screen";
				}
				else
				{
					IntPtr dc = graphics.GetHdc();
					try
					{
						if (!PrintWindow(chat.Handle, dc, 2u))
						{
							bitmap.Dispose();
							return null;
						}
					}
					finally
					{
						graphics.ReleaseHdc(dc);
					}
					how = "window";
				}
			}
			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			return null;
		}
	}

	private static bool OwnWindowOver(PixelRect bounds)
	{
		uint self = (uint)Environment.ProcessId;
		bool over = false;
		EnumWindows(delegate(IntPtr hwnd, IntPtr _)
		{
			if (IsWindowVisible(hwnd) && !IsIconic(hwnd) && !CaptureExclusion.IsExcluded(hwnd) && GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == self && GetWindowRect(hwnd, out NativeRect r) && r.Right > bounds.Left && r.Left < bounds.Right && r.Bottom > bounds.Top && r.Top < bounds.Bottom && r.Right - r.Left > 1)
			{
				over = true;
				return false;
			}
			return true;
		}, IntPtr.Zero);
		return over;
	}

	// Tesseract reads dark text on a plain light page best. Chat bubbles put text on coloured or dark
	// backgrounds, so either turn everything into grey (inverted on dark themes) or keep only text pixels.
	public static void PrepareForOcr(System.Drawing.Bitmap bitmap, bool binary)
	{
		var rect = new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height);
		var data = bitmap.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		try
		{
			int count = bitmap.Width * bitmap.Height;
			int[] px = new int[count];
			System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, count);
			long sum = 0;
			for (int i = 0; i < count; i += 7)
			{
				sum += Luma(px[i]);
			}
			bool dark = sum / Math.Max(1, (count + 6) / 7) < 128;
			for (int i = 0; i < count; i++)
			{
				int l = Luma(px[i]);
				int v = binary ? ((dark ? l >= 150 : l <= 140) ? 0 : 255) : (dark ? 255 - l : l);
				px[i] = unchecked((int)0xFF000000) | (v << 16) | (v << 8) | v;
			}
			System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, count);
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	private static int Luma(int argb)
	{
		return (299 * ((argb >> 16) & 0xFF) + 587 * ((argb >> 8) & 0xFF) + 114 * (argb & 0xFF)) / 1000;
	}

	// Synthetic layout: list panel | separator | message column (header and compose bands above/below),
	// one incoming bubble at the left and one outgoing at the right.
	internal static bool SelfTest()
	{
		const int w = 800, h = 600;
		int[] px = new int[w * h];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int color = x < 200 ? 0x202428 : x == 200 ? 0x3A3F44 : (y < 60 || y >= 520) ? 0x1B1E21 : 0x0E1114;
				if (y >= 150 && y < 190 && x >= 230 && x < 500) color = 0x2B3036;
				if (y >= 250 && y < 290 && x >= 520 && x < 770) color = 0x0B4F9C;
				px[y * w + x] = unchecked((int)0xFF000000) | color;
			}
		}
		PixelRect? area = FindMessageArea(px, w, h, 480, 320);
		bool areaOk = area.HasValue && area.Value.Left == 201 && area.Value.Right == 800 && Math.Abs(area.Value.Top - 60) <= 1 && Math.Abs(area.Value.Bottom - 520) <= 1;
		List<Bubble> bubbles = Group(new[]
		{
			new Line(30, 90, 300, 120, "Xin chào anh"),
			new Line(30, 124, 260, 154, "mai giao hàng nhé"),
			new Line(330, 190, 570, 220, "ok em")
		}, 599);
		return areaOk && bubbles.Count == 2 && bubbles[0].Speaker == ChatSpeakers.Them && bubbles[0].Lines == 2 && bubbles[1].Speaker == ChatSpeakers.Me;
	}

	private static int Side(Line line, int areaWidth)
	{
		double leftGap = line.Left, rightGap = areaWidth - line.Right;
		return Math.Abs(leftGap - rightGap) < areaWidth * 0.08 ? 0 : (leftGap < rightGap ? -1 : 1);
	}
}
