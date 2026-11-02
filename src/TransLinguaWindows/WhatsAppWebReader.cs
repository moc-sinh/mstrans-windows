using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Interop.UIAutomationClient;

namespace TransLinguaWindows;

// WhatsApp Desktop 2.26 is WinUI 3 + WebView2. System.Windows.Automation stops at the WebView2 pane, but the
// COM client (UIA3) reaches Chromium's tree under the Chrome_WidgetWin_0 child window: messages are role=row
// elements under aid=main, and the Document's TextPattern returns one row's text in about 1 ms (probe:
// tools/uiaprobe "wa3"). Read-only: no focus change, no input, nothing written anywhere.
internal sealed class WhatsAppWebReader
{
	public sealed record Row(string Speaker, string Text);

	public sealed record Selection(string Text, PixelRect Bounds);

	private const int BoundsProperty = 30001, ControlTypeProperty = 30003, NameProperty = 30005, AutomationIdProperty = 30011, AriaRoleProperty = 30101;

	private const int TextPatternId = 10014, ButtonType = 50000, EditType = 50004, GroupType = 50026, DataItemType = 50029, DocumentType = 50030;

	private const int MaxRowChars = 1300;

	// One past the quick-translate limit, so an over-long selection still gets the "too long" notice.
	private const int MaxSelectionChars = 4001;

	private readonly object _selectionGate = new object();

	// The screen-reader prefix WhatsApp puts on the first message of a run; the user's own is "Bạn:" / "You:".
	private static readonly HashSet<string> SelfLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Bạn:", "You:" };

	private static readonly Regex TimeLine = new Regex("^\\d{1,2}:\\d{2}(\\s?(AM|PM|SA|CH))?$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private IUIAutomation? _uia;

	private nint _window;

	private IUIAutomationElement? _main;

	private IUIAutomationTextPattern? _text;

	private IUIAutomationElementArray? _rows;

	[DllImport("user32.dll")]
	private static extern bool EnumChildWindows(nint parent, EnumProc callback, nint param);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(nint window, StringBuilder name, int max);

	private delegate bool EnumProc(nint window, nint param);

	public void Reset()
	{
		_window = 0;
		_main = null;
		_text = null;
		_rows = null;
	}

	// Change check (~5-10 ms): pane position, row count, last two rows' runtime ids and positions.
	// Null when no chat pane is reachable (WhatsApp on its start, settings or calls screen).
	public string? Poll(ChatWindowInfo chat)
	{
		for (int attempt = 0; attempt < 2; attempt++)
		{
			try
			{
				IUIAutomationElement? main = EnsureMain(chat);
				if (main == null)
				{
					return null;
				}
				IUIAutomationElementArray rows = main.FindAll(TreeScope.TreeScope_Descendants, _uia!.CreatePropertyCondition(ControlTypeProperty, DataItemType));
				if (rows.Length == 0)
				{
					// A pane replaced on chat switch can stay alive but empty; find it again once.
					Reset();
					continue;
				}
				_rows = rows;
				tagRECT pane = main.CurrentBoundingRectangle;
				StringBuilder signature = new StringBuilder(96).Append(pane.top).Append(',').Append(pane.bottom - pane.top).Append('|').Append(rows.Length);
				for (int i = rows.Length - 1; i >= Math.Max(0, rows.Length - 2); i--)
				{
					IUIAutomationElement row = rows.GetElement(i);
					tagRECT rect = row.CurrentBoundingRectangle;
					signature.Append(';').Append(string.Join(".", (int[])row.GetRuntimeId())).Append('@').Append(rect.top).Append(',').Append(rect.bottom - rect.top);
				}
				return signature.ToString();
			}
			catch (COMException)
			{
				Reset();
			}
		}
		return null;
	}

	// Reads the rows found by the last Poll, oldest first. Each row costs two cross-process calls (~1-2 ms).
	public IReadOnlyList<Row> Read(ChatContextAdapter adapter, out string title)
	{
		title = "";
		IUIAutomationElementArray? rows = _rows;
		IUIAutomationElement? main = _main;
		IUIAutomationTextPattern? text = _text;
		if (rows == null || main == null || text == null)
		{
			return Array.Empty<Row>();
		}
		PixelRect area;
		try
		{
			area = Pixel(main.CurrentBoundingRectangle);
			title = ReadTitle(main);
		}
		catch (COMException)
		{
			Reset();
			return Array.Empty<Row>();
		}
		IUIAutomationCacheRequest request = _uia!.CreateCacheRequest();
		request.TreeScope = TreeScope.TreeScope_Subtree;
		request.AddProperty(BoundsProperty);
		request.AddProperty(ControlTypeProperty);
		request.AddProperty(NameProperty);
		List<Row> list = new List<Row>(rows.Length);
		for (int i = 0; i < rows.Length; i++)
		{
			string raw;
			string label = "";
			PixelRect? bubble = null;
			try
			{
				IUIAutomationElement row = rows.GetElement(i);
				raw = text.RangeFromChild(row).GetText(MaxRowChars) ?? "";
				Inspect(row.BuildUpdatedCache(request), out label, out bubble);
			}
			catch (COMException)
			{
				continue;
			}
			string body = Body(raw, label);
			if (body.Length == 0)
			{
				continue;
			}
			// Bubble side first; the label covers rows WhatsApp renders without layout (scrolled away).
			string speaker = bubble.HasValue ? adapter.SpeakerFor(bubble.Value, area) : "unknown";
			if (speaker == "unknown" && label.Length > 0)
			{
				speaker = SelfLabels.Contains(label) ? "me" : "them";
			}
			list.Add(new Row(speaker, body));
		}
		return list;
	}

	// The user's selection, read through the Document's TextPattern so the clipboard keeps its content (~3 ms
	// once the pane is cached). Text "" when nothing is selected (a caret at most); null when the selection cannot
	// be used as is. The caller then copies with Ctrl+C.
	public Selection? ReadSelection(ChatWindowInfo chat)
	{
		// A read that outlived the caller's timeout must not share the cached elements with the next one.
		lock (_selectionGate)
		{
			for (int attempt = 0; attempt < 2; attempt++)
			{
				try
				{
					IUIAutomationElement? main = EnsureMain(chat);
					if (main == null)
					{
						return null;
					}
					tagRECT pane = main.CurrentBoundingRectangle;
					if (pane.right <= pane.left)
					{
						// A pane replaced on chat switch: find it again once.
						Reset();
						continue;
					}
					IUIAutomationTextRangeArray ranges = _text!.GetSelection();
					if (ranges.Length == 0)
					{
						return new Selection("", default);
					}
					IUIAutomationTextRange range = ranges.GetElement(0);
					string raw = range.GetText(MaxSelectionChars) ?? "";
					if (raw.Length == 0)
					{
						return new Selection("", default);
					}
					return Selected(raw, range.GetBoundingRectangles() as double[] ?? Array.Empty<double>(), Pixel(pane));
				}
				catch (COMException)
				{
					Reset();
				}
			}
			return null;
		}
	}

	// Whether the keyboard focus is in an edit box inside the chat pane: the message box, not the chat list's search
	// (probe 02/11/2026: both are role=textbox Edits, only the message box lies inside aid=main). Null when unknown.
	public bool? ComposerFocused(ChatWindowInfo chat)
	{
		lock (_selectionGate)
		{
			try
			{
				IUIAutomationElement? main = EnsureMain(chat);
				if (main == null)
				{
					return null;
				}
				IUIAutomationElement? focused = _uia!.GetFocusedElement();
				if (focused == null || focused.CurrentControlType != EditType)
				{
					return false;
				}
				tagRECT box = focused.CurrentBoundingRectangle;
				tagRECT pane = main.CurrentBoundingRectangle;
				return box.bottom > box.top && box.left >= pane.left && box.right <= pane.right && box.top >= pane.top && box.bottom <= pane.bottom;
			}
			catch (COMException)
			{
				Reset();
				return null;
			}
		}
	}

	// rects: (left, top, width, height) per visible line. Kept only when every line lies inside the chat pane
	// (not the chat list). Status icons at either end are dropped; an icon or emoji image inside the text
	// (U+FFFC, which Ctrl+C would copy as its character) or an off-screen selection gives null.
	internal static Selection? Selected(string raw, double[] rects, PixelRect pane)
	{
		string text = raw.Replace("\r", "").Trim('\uFFFC', ' ', '\n', '\t', '\u00A0');
		if (text.Length == 0 || text.Contains('\uFFFC') || rects.Length < 4)
		{
			return null;
		}
		int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
		for (int i = 0; i + 3 < rects.Length; i += 4)
		{
			left = Math.Min(left, (int)rects[i]);
			top = Math.Min(top, (int)rects[i + 1]);
			right = Math.Max(right, (int)Math.Ceiling(rects[i] + rects[i + 2]));
			bottom = Math.Max(bottom, (int)Math.Ceiling(rects[i + 1] + rects[i + 3]));
		}
		if (left < pane.Left || top < pane.Top || right > pane.Right || bottom > pane.Bottom)
		{
			return null;
		}
		return new Selection(text, new PixelRect(left, top, right, bottom));
	}

	// Row text is "[label]\nmessage lines\nHH:mm\n" followed by status icons (U+FFFC) and markers such as
	// "edited". Rows without a time (date chips, system notices) are not messages.
	internal static string Body(string raw, string label)
	{
		List<string> lines = raw.Replace("￼", "").Replace("\r", "").Split('\n').Select((string x) => x.Trim()).ToList();
		int time = lines.FindLastIndex((string x) => TimeLine.IsMatch(x));
		if (time < 0)
		{
			return "";
		}
		List<string> body = lines.Take(time).Where((string x) => x.Length > 0).ToList();
		if (label.Length > 0 && body.Count > 0 && body[0] == label)
		{
			body.RemoveAt(0);
		}
		return string.Join("\n", body);
	}

	// Label: a childless Group named "...:" as the first child of the row's content. Bubble: union of the
	// row's descendants narrower than the row (the row itself spans the whole pane).
	private static void Inspect(IUIAutomationElement row, out string label, out PixelRect? bubble)
	{
		label = "";
		bubble = null;
		tagRECT rowRect = row.CachedBoundingRectangle;
		int rowWidth = rowRect.right - rowRect.left;
		IUIAutomationElementArray? content = row.GetCachedChildren();
		if (content != null && content.Length > 0)
		{
			IUIAutomationElementArray? first = content.GetElement(0).GetCachedChildren();
			if (first != null && first.Length > 0)
			{
				IUIAutomationElement candidate = first.GetElement(0);
				IUIAutomationElementArray? kids = candidate.GetCachedChildren();
				string name = candidate.CachedName ?? "";
				if (candidate.CachedControlType == GroupType && (kids == null || kids.Length == 0) && name.EndsWith(':') && name.Length <= 80)
				{
					label = name.Trim();
				}
			}
		}
		int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
		Stack<(IUIAutomationElement Element, int Depth)> stack = new Stack<(IUIAutomationElement, int)>();
		stack.Push((row, 0));
		int nodes = 0;
		while (stack.Count > 0 && ++nodes <= 400)
		{
			(IUIAutomationElement element, int depth) = stack.Pop();
			tagRECT r = element.CachedBoundingRectangle;
			int width = r.right - r.left;
			if (depth > 0 && width > 0 && r.bottom > r.top && width < rowWidth * 0.9)
			{
				left = Math.Min(left, r.left);
				top = Math.Min(top, r.top);
				right = Math.Max(right, r.right);
				bottom = Math.Max(bottom, r.bottom);
			}
			IUIAutomationElementArray? children = element.GetCachedChildren();
			for (int i = 0; children != null && i < children.Length; i++)
			{
				stack.Push((children.GetElement(i), depth + 1));
			}
		}
		if (right > left)
		{
			bubble = new PixelRect(left, top, right, bottom);
		}
	}

	// Chat header (role=banner): its widest button carries the contact or group name.
	private string ReadTitle(IUIAutomationElement main)
	{
		IUIAutomationTreeWalker walker = _uia!.RawViewWalker;
		for (IUIAutomationElement? child = walker.GetFirstChildElement(main); child != null; child = walker.GetNextSiblingElement(child))
		{
			if (!"banner".Equals(child.GetCurrentPropertyValue(AriaRoleProperty) as string, StringComparison.Ordinal))
			{
				continue;
			}
			string title = "";
			int widest = 0;
			for (IUIAutomationElement? item = walker.GetFirstChildElement(child); item != null; item = walker.GetNextSiblingElement(item))
			{
				tagRECT r = item.CurrentBoundingRectangle;
				if (item.CurrentControlType == ButtonType && r.right - r.left > widest)
				{
					widest = r.right - r.left;
					title = (item.CurrentName ?? "").Trim();
				}
			}
			return title;
		}
		return "";
	}

	private IUIAutomationElement? EnsureMain(ChatWindowInfo chat)
	{
		if (_main != null && _window == chat.Handle)
		{
			return _main;
		}
		Reset();
		_uia ??= new CUIAutomation8();
		nint host = 0;
		EnumChildWindows(chat.Handle, delegate(nint window, nint _)
		{
			StringBuilder name = new StringBuilder(64);
			GetClassName(window, name, name.Capacity);
			if (name.ToString() == "Chrome_WidgetWin_0")
			{
				host = window;
				return false;
			}
			return true;
		}, 0);
		if (host == 0)
		{
			return null;
		}
		IUIAutomationElement? document = _uia.ElementFromHandle(host).FindFirst(TreeScope.TreeScope_Descendants, _uia.CreatePropertyCondition(ControlTypeProperty, DocumentType));
		if (document == null || document.GetCurrentPattern(TextPatternId) is not IUIAutomationTextPattern text)
		{
			return null;
		}
		// aid=main sits ~10 levels below the document, ~40 nodes in breadth-first order.
		IUIAutomationTreeWalker walker = _uia.RawViewWalker;
		Queue<IUIAutomationElement> queue = new Queue<IUIAutomationElement>();
		queue.Enqueue(document);
		for (int seen = 0; queue.Count > 0 && seen < 400; seen++)
		{
			IUIAutomationElement element = queue.Dequeue();
			if ("main".Equals(element.GetCurrentPropertyValue(AutomationIdProperty) as string, StringComparison.Ordinal))
			{
				_window = chat.Handle;
				_main = element;
				_text = text;
				return element;
			}
			for (IUIAutomationElement? child = walker.GetFirstChildElement(element); child != null; child = walker.GetNextSiblingElement(child))
			{
				queue.Enqueue(child);
			}
		}
		return null;
	}

	private static PixelRect Pixel(tagRECT rect)
	{
		return new PixelRect(rect.left, rect.top, rect.right, rect.bottom);
	}
}
