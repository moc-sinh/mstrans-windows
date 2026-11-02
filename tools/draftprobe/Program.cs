using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using TransLinguaWindows;

// Drives DraftKeys (the code MSTrans uses on Zalo and WhatsApp) against mock.html in an Edge app window with its own
// throw-away profile: a Chromium contenteditable whose @mentions are tags the caret cannot enter, like Zalo's box.
// Each case reads the box (CopyDraftAsync), replaces it with a made-up translation (ReplaceAsync) and checks the box
// through the page title: the text, the tags still present, and that only a caret is left.
// Usage: DraftProbe <mock.html> <profile dir>. Takes the foreground for a few seconds per case.
internal static class Program
{
	private sealed record Case(string Id, string Translation, QuickInsertResult Result, string Expect, string[] Tags);

	private sealed record BoxState(string t, string[] m, bool f, bool c);

	private const string Edge = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";

	private static readonly string[] Olga = { "@Olga Kashparova" };

	private static readonly Case[] Cases =
	{
		new("lead", "@Olga Kashparova I want to translate", QuickInsertResult.Replaced, "@Olga Kashparova I want to translate", Olga),
		new("middle", "Hi @Olga Kashparova, I'm sending the invoice", QuickInsertResult.Replaced, "Hi @Olga Kashparova, I'm sending the invoice", Olga),
		new("none", "Hello", QuickInsertResult.Replaced, "Hello", Array.Empty<string>()),
		new("trailing", "@Olga Kashparova I want to translate", QuickInsertResult.Replaced, "@Olga Kashparova I want to translate", Olga),
		new("lines", "@Olga Kashparova line one\nline two", QuickInsertResult.Replaced, "@Olga Kashparova line one\nline two", Olga),
		new("emoji", "@Olga Kashparova okay 👍🏽", QuickInsertResult.Replaced, "@Olga Kashparova okay 👍🏽", Olga),
		new("two", "@Olga Kashparova @Elena Ascherkina hello", QuickInsertResult.Replaced, "@Olga Kashparova @Elena Ascherkina hello", new[] { "@Olga Kashparova", "@Elena Ascherkina" }),
		new("spread", "@Olga hi, @Elena thanks", QuickInsertResult.MentionChanged, "@Olga chào chị, @Elena cảm ơn", new[] { "@Olga", "@Elena" }),
		new("changed", "@Ольга I want to translate", QuickInsertResult.MentionChanged, "@Olga Kashparova Tôi muốn dịch", Olga),
		new("typed", "@Olga Kashparova I want to translate", QuickInsertResult.TextChanged, "@Olga Kashparova Tôi muốn dịch.", Olga),
		new("blur", "", QuickInsertResult.Unsupported, "Bản nháp", Array.Empty<string>()),
		new("plain", "@Olga Kashparova I want to translate", QuickInsertResult.Replaced, "@Olga Kashparova I want to translate", Olga)
	};

	private delegate bool EnumProc(nint window, nint param);

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc callback, nint param);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(nint window, StringBuilder text, int max);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(nint window);

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool SetForegroundWindow(nint window);

	[DllImport("user32.dll")]
	private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Length == 2 && args[0] == "screen")
		{
			return Screen(args[1]);
		}
		if (args.Length == 1 && args[0] == "exclude")
		{
			return Exclude();
		}
		if (args.Length == 2 && args[0] == "api")
		{
			return Task.Run(() => Api(args[1])).GetAwaiter().GetResult();
		}
		if (args.Length == 2 && args[0] == "settings")
		{
			// An older settings.json (with the settings of removed features) loads into the 1.11 AppSettings. Read only;
			// the key is never printed, only whether it decrypts.
			AppSettings loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(args[1]))!;
			loaded.Normalize();
			Console.WriteLine($"read={loaded.ReadShortcut.Display} write={loaded.WriteShortcut.Display} targets={loaded.ReadTarget}/{loaded.WriteTarget} tone={loaded.Tone} context={loaded.ContextEnabled}/{loaded.ContextMessageLimit} background={loaded.BackgroundContextEnabled} chip={loaded.SelectionButtonEnabled} autocopy={loaded.AutoCopyQuickResult} draft={loaded.DraftTranslateEnabled} trade_terms={loaded.TradeTermsEnabled} key_decrypts={loaded.IsConfigured}");
			return 0;
		}
		if (args.Length < 2)
		{
			Console.WriteLine("DraftProbe <mock.html> <profile dir> | DraftProbe screen <screenshot>");
			return 2;
		}
		Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
		int failures = -1;
		dispatcher.InvokeAsync(async delegate
		{
			try
			{
				failures = await RunAsync(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), args.Skip(2).ToHashSet());
			}
			catch (Exception error)
			{
				Console.WriteLine(error);
			}
			finally
			{
				dispatcher.InvokeShutdown();
			}
		});
		Dispatcher.Run();
		return (failures == 0) ? 0 : 1;
	}

	private static async Task<int> RunAsync(string page, string profile, System.Collections.Generic.HashSet<string> only)
	{
		int failures = 0;
		foreach (Case c in Cases.Where((Case x) => only.Count == 0 || only.Contains(x.Id)))
		{
			nint window = await OpenAsync(page, profile, c.Id);
			if (window == 0 || !await FrontAsync(window))
			{
				Console.WriteLine($"{c.Id,-9} SKIP window={window != 0} (could not bring the test window to the front)");
				failures++;
				Close(window);
				continue;
			}
			string thief = "";
			Func<bool> ok = delegate
			{
				nint now = GetForegroundWindow();
				if (now != window && thief.Length == 0)
				{
					thief = $"0x{now:X} \"{Title(now)}\"";
				}
				return now == window;
			};
			Stopwatch timer = Stopwatch.StartNew();
			string? draft = await DraftKeys.CopyDraftAsync(ok, CancellationToken.None, "probe");
			long copyMs = timer.ElapsedMilliseconds;
			await Task.Delay(150);
			BoxState? afterCopy = Read(window);
			QuickInsertResult result = QuickInsertResult.Unsupported;
			long replaceMs = 0;
			if (draft != null)
			{
				if (c.Id == "typed")
				{
					// The user types a full stop after the draft was read: the replacement must leave the box alone.
					keybd_event(0xBE, 0, 0, 0);
					keybd_event(0xBE, 0, 2, 0);
					await Task.Delay(200);
				}
				timer.Restart();
				result = await DraftKeys.ReplaceAsync(draft, c.Translation, ok, CancellationToken.None, "probe");
				replaceMs = timer.ElapsedMilliseconds;
			}
			await Task.Delay(250);
			BoxState? end = Read(window);
			string text = MentionText.Plain(end?.t ?? "").Trim();
			// blur: Ctrl+A selected the page, which an arrow key cannot collapse outside a box; only the refusal counts.
			bool pass = result == c.Result && text == c.Expect && (end?.m ?? Array.Empty<string>()).SequenceEqual(c.Tags) && (c.Id == "blur" ? draft == null : draft != null && (afterCopy?.c ?? false) && (end?.c ?? false));
			if (!pass)
			{
				failures++;
			}
			Console.WriteLine($"{c.Id,-9} {(pass ? "PASS" : "FAIL")} result={result} copy={(draft == null ? "null" : "text")}/{copyMs}ms replace={replaceMs}ms caretOnly={end?.c} tags=[{string.Join(", ", end?.m ?? Array.Empty<string>())}] box=\"{text.Replace("\n", "\\n")}\"{(thief.Length > 0 ? " lost_focus_to=" + thief : "")}");
			Close(window);
			await Task.Delay(1200);
		}
		Console.WriteLine((failures == 0) ? "ALL PASS" : $"{failures} FAILED");
		return failures;
	}

	private static async Task<nint> OpenAsync(string page, string profile, string id)
	{
		string url = "file:///" + page.Replace('\\', '/') + "#" + id;
		Process.Start(new ProcessStartInfo(Edge, $"--user-data-dir=\"{profile}\" --no-first-run --no-default-browser-check --disable-features=msEdgeSidebar --window-size=900,560 --window-position=120,120 --app=\"{url}\"") { UseShellExecute = false });
		for (int i = 0; i < 100; i++)
		{
			await Task.Delay(100);
			nint found = Find("DP|" + id + "|");
			if (found != 0)
			{
				return found;
			}
		}
		return 0;
	}

	private static async Task<bool> FrontAsync(nint window)
	{
		for (int attempt = 0; attempt < 5; attempt++)
		{
			if (GetForegroundWindow() == window)
			{
				await Task.Delay(300);
				return true;
			}
			// An Alt tap lets a background process move the foreground (as tools/live-chip.ps1 does).
			keybd_event(0x12, 0, 0, 0);
			keybd_event(0x12, 0, 2, 0);
			SetForegroundWindow(window);
			await Task.Delay(300);
		}
		return GetForegroundWindow() == window;
	}

	private static nint Find(string prefix)
	{
		nint found = 0;
		EnumWindows(delegate(nint window, nint _)
		{
			if (IsWindowVisible(window) && Title(window).StartsWith(prefix, StringComparison.Ordinal))
			{
				found = window;
				return false;
			}
			return true;
		}, 0);
		return found;
	}

	private static BoxState? Read(nint window)
	{
		string title = Title(window);
		int at = title.IndexOf('{');
		if (at < 0)
		{
			return null;
		}
		try
		{
			return JsonSerializer.Deserialize<BoxState>(title.Substring(at));
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static string Title(nint window)
	{
		StringBuilder text = new StringBuilder(4096);
		GetWindowText(window, text, text.Capacity);
		return text.ToString();
	}

	private sealed record Sample(string Name, string Text, string Target, string Direction, string Prefix, string[] Expect);

	// Real translations through AssistantClient with the 1.11 prompt, using the key from the given settings.json (read
	// only, decrypted for this Windows user, never printed). Made-up trade messages, each aimed at one new rule.
	private static async Task<int> Api(string settingsPath)
	{
		DiagnosticLog.Initialize();
		AppSettings stored = JsonSerializer.Deserialize<AppSettings>(File.ReadAllBytes(settingsPath))!;
		AppSettings settings = new AppSettings
		{
			ProtectedOpenAiKey = stored.ProtectedOpenAiKey
		};
		if (!settings.IsConfigured)
		{
			Console.WriteLine("no usable API key in " + settingsPath);
			return 2;
		}
		Sample[] samples =
		{
			new("mention_lead", "@Olga Kashparova chị kiểm tra giúp em hoá đơn 26043 nhé, bên em chuyển khoản T/T hôm nay rồi ạ", "en", "outgoing", "@Olga Kashparova", new[] { "26043", "T/T" }),
			new("mention_mid", "Chào @Elena Ascherkina, bên em đã nhận đủ chứng từ, cảm ơn chị nhiều", "en", "outgoing", "", new[] { "@Elena Ascherkina" }),
			new("shorthand", "ok a, e gửi bill ngay, ko có j thì mai e chốt đơn nhé", "en", "outgoing", "", new[] { "tomorrow" }),
			new("vnd_to_wan", "Giá chân gà loại B là 2,5 triệu một tấn, đặt cọc 30% còn lại thanh toán khi hàng về cảng", "zh-Hans", "outgoing", "", new[] { "250万", "鸡爪", "定金" }),
			new("border", "Xe đi chính ngạch qua Pò Chài đang ùn ứ, chắc chậm 2 ngày", "zh-Hans", "outgoing", "", new[] { "正关", "浦寨" }),
			new("wan_jin_name", "王总说这柜冻品明天到友谊关，单价5万一吨，大概40斤一件", "vi", "incoming", "", new[] { "Vương", "Hữu Nghị", "50 nghìn", "cân" }),
			new("yi", "今年我们一共进了1.2亿的货", "vi", "incoming", "", new[] { "120 triệu" }),
			new("trade_en", "Please send the phytosanitary certificate and the original B/L by DHL, the reefer arrives in Hai Phong on 10/11.", "vi", "incoming", "", new[] { "kiểm dịch thực vật", "vận đơn gốc", "container lạnh" })
		};
		int failures = 0;
		foreach (Sample sample in samples)
		{
			Stopwatch timer = Stopwatch.StartNew();
			AssistantResult result = await AssistantClient.SendAsync(settings, new AssistantRequest("translate", sample.Text, "auto", sample.Target, "auto", "natural", ChatContextSnapshot.Empty, sample.Direction), CancellationToken.None);
			string[] missing = sample.Expect.Where((string x) => !result.Result.Contains(x, StringComparison.OrdinalIgnoreCase)).ToArray();
			bool prefix = sample.Prefix.Length == 0 || result.Result.StartsWith(sample.Prefix, StringComparison.Ordinal);
			bool ok = missing.Length == 0 && prefix;
			if (!ok)
			{
				failures++;
			}
			Console.WriteLine($"{sample.Name,-13} {(ok ? "OK" : "CHECK")} {timer.ElapsedMilliseconds} ms detected={result.DetectedLanguage}{(prefix ? "" : " (does not start with " + sample.Prefix + ")")}{(missing.Length > 0 ? " missing: " + string.Join(", ", missing) : "")}");
			Console.WriteLine("    in : " + sample.Text);
			Console.WriteLine("    out: " + result.Result.Replace("\n", " / "));
			string? warning = MeaningCheck.Warning(sample.Text, result.Result);
			if (warning != null)
			{
				Console.WriteLine("    " + warning);
			}
		}
		DiagnosticLog.Flush();
		return failures;
	}

	// A see-through, topmost, non-activating window like the translation popup, filled with magenta: a screen copy of
	// its area should show magenta without CaptureExclusion and none with it.
	private static int Exclude()
	{
		System.Windows.Window popup = new System.Windows.Window
		{
			AllowsTransparency = true,
			WindowStyle = System.Windows.WindowStyle.None,
			Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 0, 255)),
			Topmost = true,
			ShowActivated = false,
			ShowInTaskbar = false,
			Left = 300,
			Top = 300,
			Width = 240,
			Height = 160
		};
		popup.Show();
		int Magenta()
		{
			Dispatcher.CurrentDispatcher.Invoke(delegate { }, DispatcherPriority.Background);
			Thread.Sleep(400);
			System.Windows.Point origin = popup.PointToScreen(new System.Windows.Point(0, 0));
			using System.Drawing.Bitmap shot = new System.Drawing.Bitmap(200, 120);
			using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(shot))
			{
				graphics.CopyFromScreen((int)origin.X + 20, (int)origin.Y + 20, 0, 0, shot.Size);
			}
			int count = 0;
			for (int y = 0; y < shot.Height; y += 4)
			{
				for (int x = 0; x < shot.Width; x += 4)
				{
					System.Drawing.Color c = shot.GetPixel(x, y);
					if (c.R > 230 && c.G < 30 && c.B > 230)
					{
						count++;
					}
				}
			}
			return count;
		}
		int before = Magenta();
		bool applied = CaptureExclusion.Apply(popup);
		int after = Magenta();
		popup.Close();
		Console.WriteLine($"magenta samples without exclusion={before}/1500, applied={applied}, with exclusion={after}/1500");
		return (before > 1000 && applied && after == 0) ? 0 : 1;
	}

	// The Zalo screen reader's steps on a screenshot instead of the live window: find the message column from the
	// same seed point, binarize, OCR, group into bubbles. Nothing touches a chat app.
	private static int Screen(string path)
	{
		System.Windows.Media.Imaging.BitmapSource frame = System.Windows.Media.Imaging.BitmapDecoder.Create(new Uri(Path.GetFullPath(path)), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
		System.Windows.Media.Imaging.FormatConvertedBitmap bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0.0);
		int width = bgra.PixelWidth, height = bgra.PixelHeight;
		int[] px = new int[width * height];
		bgra.CopyPixels(px, width * 4, 0);
		(int X, int Y) seed = ((int)(width * 0.6), (int)(height * 0.5));
		PixelRect? found = ChatScreen.FindMessageArea(px, width, height, seed.X, seed.Y);
		Console.WriteLine($"image {width}x{height} seed={seed.X},{seed.Y} area={(found.HasValue ? $"{found.Value.Left},{found.Value.Top} {found.Value.Width}x{found.Value.Height}" : "none")}");
		if (!found.HasValue)
		{
			return 1;
		}
		PixelRect area = found.Value;
		using System.Drawing.Bitmap crop = new System.Drawing.Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		System.Drawing.Imaging.BitmapData data = crop.LockBits(new System.Drawing.Rectangle(0, 0, area.Width, area.Height), System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
		for (int y = 0; y < area.Height; y++)
		{
			Marshal.Copy(px, (area.Top + y) * width + area.Left, data.Scan0 + y * data.Stride, area.Width);
		}
		crop.UnlockBits(data);
		ChatScreen.PrepareForOcr(crop, binary: true);
		Stopwatch timer = Stopwatch.StartNew();
		List<ChatScreen.Line>? lines = VisibleConversationCapture.OcrLines(crop, ChatScreen.OcrLanguage, 20000);
		Console.WriteLine($"ocr lines={lines?.Count.ToString() ?? "null"} ms={timer.ElapsedMilliseconds}");
		foreach (ChatScreen.Bubble bubble in ChatScreen.Group(lines ?? new List<ChatScreen.Line>(), area.Width))
		{
			Console.WriteLine($"  {bubble.Speaker,-7} x={bubble.Left}-{bubble.Right} lines={bubble.Lines} \"{bubble.Text.Replace("\n", " / ")}\"");
		}
		return 0;
	}

	private static void Close(nint window)
	{
		if (window != 0)
		{
			PostMessage(window, 0x0010, 0, 0);
		}
	}
}
