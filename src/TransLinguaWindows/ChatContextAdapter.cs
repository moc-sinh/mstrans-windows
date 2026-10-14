using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace TransLinguaWindows;

internal abstract class ChatContextAdapter
{
	private static readonly TransLinguaWindows.ChatContextAdapter Zalo = new TransLinguaWindows.ZaloContextAdapter();

	private static readonly TransLinguaWindows.ChatContextAdapter WhatsApp = new TransLinguaWindows.WhatsAppContextAdapter();

	private static readonly TransLinguaWindows.ChatContextAdapter Generic = new TransLinguaWindows.GenericContextAdapter();

	private static readonly Regex TimeOnly = new Regex("^\\s*(\\d{1,2}:\\d{2})(\\s*[AP]M)?\\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	protected abstract double OutgoingCenterThreshold { get; }

	protected abstract double IncomingCenterThreshold { get; }

	public static TransLinguaWindows.ChatContextAdapter For(string appId)
	{
		if (!(appId == "zalo"))
		{
			if (appId == "whatsapp")
			{
				return WhatsApp;
			}
			return Generic;
		}
		return Zalo;
	}

	public ChatContextSnapshot TryCaptureMessages(ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds, (int X, int Y) cursor, int messageLimit)
	{
		AutomationElement automationElement = FindStart(chat, selectedBounds, cursor);
		if ((object)automationElement == null)
		{
			return ChatContextSnapshot.Empty;
		}
		AutomationElement automationElement2 = FindSelectedContainer(automationElement, chat, selectedText, selectedBounds);
		if ((object)automationElement2 == null)
		{
			return ChatContextSnapshot.Empty;
		}
		(AutomationElement, AutomationElement)? tuple = FindConversationParent(automationElement2, chat, selectedText, selectedBounds);
		if (!tuple.HasValue)
		{
			return ChatContextSnapshot.Empty;
		}
		AutomationElement item = tuple.Value.Item1;
		AutomationElement item2 = tuple.Value.Item2;
		PixelRect? pixelRect = Bounds(item);
		if (!pixelRect.HasValue || pixelRect.Value.Width <= 0)
		{
			pixelRect = chat.Bounds;
		}
		PixelRect? pixelRect2 = Bounds(item2) ?? selectedBounds;
		if (!pixelRect2.HasValue)
		{
			return ChatContextSnapshot.Empty;
		}
		IReadOnlyList<AutomationElement> readOnlyList = SafeChildren(item);
		List<(PixelRect, ChatContextMessage)> list = new List<(PixelRect, ChatContextMessage)>();
		foreach (AutomationElement item3 in readOnlyList)
		{
			PixelRect? pixelRect3 = Bounds(item3);
			if (pixelRect3.HasValue && pixelRect3.Value.Width >= 2 && pixelRect3.Value.Height >= 2 && pixelRect3.Value.Bottom <= pixelRect2.Value.Top + 3 && WithinConversationBand(pixelRect3.Value, pixelRect.Value))
			{
				string text = ExtractElementText(item3, 1300);
				if (IsUsefulContextLine(text, selectedText))
				{
					string speaker = GuessSpeaker(pixelRect3.Value, pixelRect.Value);
					list.Add((pixelRect3.Value, new ChatContextMessage(speaker, CleanBubbleText(text))));
				}
			}
		}
		ChatContextMessage[] array = DropConsecutiveDuplicates(list.OrderBy(x => x.Item1.Top).ThenBy(x => x.Item1.Left).Select(x => x.Item2).Where(x => x.Text.Length > 0).ToList()).TakeLast(Math.Clamp(messageLimit, 1, 60)).ToArray();
		if (array.Length == 0)
		{
			return ChatContextSnapshot.Empty;
		}
		int num = array.Count((ChatContextMessage x) => x.Speaker != "unknown");
		return new ChatContextSnapshot(array, "uia_messages", (num > 0) ? "high" : "medium", num >= Math.Max(1, array.Length / 2));
	}

	internal static List<ChatContextMessage> DropConsecutiveDuplicates(List<ChatContextMessage> messages)
	{
		List<ChatContextMessage> list = new List<ChatContextMessage>(messages.Count);
		foreach (ChatContextMessage message in messages)
		{
			if (list.Count == 0 || !string.Equals(list[list.Count - 1].Speaker, message.Speaker, StringComparison.Ordinal) || !string.Equals(list[list.Count - 1].Text, message.Text, StringComparison.OrdinalIgnoreCase))
			{
				list.Add(message);
			}
		}
		return list;
	}

	public ChatContextSnapshot TryCaptureVisibleText(ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds, (int X, int Y) cursor, int messageLimit)
	{
		AutomationElement automationElement = FindStart(chat, selectedBounds, cursor);
		if ((object)automationElement == null)
		{
			return ChatContextSnapshot.Empty;
		}
		List<AutomationElement> list = Ancestors(automationElement, chat, 9).ToList();
		try
		{
			AutomationElement automationElement2 = AutomationElement.FromHandle(chat.Handle);
			if ((object)automationElement2 != null)
			{
				list.Add(automationElement2);
			}
		}
		catch
		{
		}
		foreach (AutomationElement item in list)
		{
			if (!TryTextPattern(item, out TextPattern pattern))
			{
				continue;
			}
			string text = VisibleText(pattern);
			if (text.Length == 0)
			{
				continue;
			}
			IReadOnlyList<string> readOnlyList = ContextLinesBeforeSelection(text, selectedText, messageLimit);
			if (readOnlyList.Count != 0)
			{
				return new ChatContextSnapshot(readOnlyList.Select((string x) => new ChatContextMessage("unknown", x)).ToArray(), "visible_text", "medium", SpeakerReliable: false);
			}
		}
		return ChatContextSnapshot.Empty;
	}

	public ChatContextSnapshot TryCaptureNearbyTranscript(ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds, (int X, int Y) cursor, int messageLimit)
	{
		AutomationElement root;
		try
		{
			root = AutomationElement.FromHandle(chat.Handle);
		}
		catch
		{
			return ChatContextSnapshot.Empty;
		}
		PixelRect? pixelRect = selectedBounds ?? FindFocusedSelectionBounds(chat, selectedText);
		int num = pixelRect?.Top ?? cursor.Y;
		int num2;
		if (!pixelRect.HasValue)
		{
			(num2, _) = cursor;
		}
		else
		{
			PixelRect valueOrDefault = pixelRect.GetValueOrDefault();
			num2 = (valueOrDefault.Left + valueOrDefault.Right) / 2;
		}
		int num3 = num2;
		double num4 = double.MinValue;
		IReadOnlyList<string> readOnlyList = null;
		foreach (AutomationElement item in DescendantsLimited(root, chat, 240))
		{
			if (!TryTextPattern(item, out TextPattern pattern))
			{
				continue;
			}
			PixelRect? pixelRect2 = Bounds(item);
			if (!pixelRect2.HasValue || (double)pixelRect2.Value.Width < Math.Max(180.0, (double)chat.Bounds.Width * 0.22) || pixelRect2.Value.Height < 80 || pixelRect2.Value.Top >= num || pixelRect2.Value.Bottom > num + 40 || (double)pixelRect2.Value.Right < (double)chat.Bounds.Left + (double)chat.Bounds.Width * 0.45 || (double)num3 < (double)pixelRect2.Value.Left - (double)chat.Bounds.Width * 0.2 || (double)num3 > (double)pixelRect2.Value.Right + (double)chat.Bounds.Width * 0.2)
			{
				continue;
			}
			string text = VisibleText(pattern);
			if (text.Length == 0 || ContainsSelection(text, selectedText))
			{
				continue;
			}
			string[] array = (from x in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
					.Select(CleanBubbleText)
				where IsUsefulContextLine(x, "")
				select x).Distinct<string>(StringComparer.OrdinalIgnoreCase).TakeLast(Math.Clamp(messageLimit, 1, 60)).ToArray();
			if (array.Length != 0)
			{
				int num5 = Math.Abs(num - pixelRect2.Value.Bottom);
				double num6 = Math.Min(1.0, (double)(pixelRect2.Value.Width * pixelRect2.Value.Height) / (double)Math.Max(1, chat.Bounds.Width * chat.Bounds.Height));
				double num7 = (double)(array.Length * 20) + num6 * 30.0 - (double)num5 / Math.Max(1.0, chat.Scale * 20.0);
				if (!(num7 <= num4))
				{
					num4 = num7;
					readOnlyList = array;
				}
			}
		}
		if (readOnlyList != null)
		{
			return new ChatContextSnapshot(readOnlyList.Select((string x) => new ChatContextMessage("unknown", x)).ToArray(), "visible_text", "medium", SpeakerReliable: false);
		}
		return ChatContextSnapshot.Empty;
	}

	private static string VisibleText(TextPattern pattern)
	{
		try
		{
			TextPatternRange[] visibleRanges = pattern.GetVisibleRanges();
			if (visibleRanges == null || visibleRanges.Length == 0)
			{
				return "";
			}
			StringBuilder stringBuilder = new StringBuilder();
			foreach (TextPatternRange item in visibleRanges.Take(5))
			{
				string text = item.GetText(12000);
				if (!string.IsNullOrWhiteSpace(text))
				{
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append('\n');
					}
					stringBuilder.Append(text);
					if (stringBuilder.Length >= 12000)
					{
						break;
					}
				}
			}
			return stringBuilder.ToString();
		}
		catch
		{
			return "";
		}
	}

	private static IEnumerable<AutomationElement> DescendantsLimited(AutomationElement root, ChatWindowInfo chat, int max)
	{
		Queue<AutomationElement> queue = new Queue<AutomationElement>();
		queue.Enqueue(root);
		TreeWalker walker = TreeWalker.ControlViewWalker;
		int emitted = 0;
		while (queue.Count > 0 && emitted < max)
		{
			AutomationElement element = queue.Dequeue();
			AutomationElement child;
			try
			{
				child = walker.GetFirstChild(element);
			}
			catch
			{
				continue;
			}
			while ((object)child != null && emitted < max)
			{
				if (Belongs(child, chat))
				{
					emitted++;
					yield return child;
					queue.Enqueue(child);
				}
				try
				{
					child = walker.GetNextSibling(child);
				}
				catch
				{
					break;
				}
			}
		}
	}

	internal static IReadOnlyList<string> ContextLinesBeforeSelection(string visibleText, string selectedText, int messageLimit)
	{
		if (string.IsNullOrWhiteSpace(visibleText) || string.IsNullOrWhiteSpace(selectedText))
		{
			return Array.Empty<string>();
		}
		string[] array = visibleText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (array.Length == 0)
		{
			return Array.Empty<string>();
		}
		string text = Collapse(selectedText);
		int num = -1;
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = Collapse(array[i]);
			if (text2.Length != 0)
			{
				if (text2.Contains(text, StringComparison.OrdinalIgnoreCase) || (text2.Length >= 10 && text.Contains(text2, StringComparison.OrdinalIgnoreCase)))
				{
					num = i;
					break;
				}
				if (i + 1 < array.Length && Collapse(array[i] + " " + array[i + 1]).Contains(text, StringComparison.OrdinalIgnoreCase))
				{
					num = i;
					break;
				}
			}
		}
		if (num <= 0)
		{
			return Array.Empty<string>();
		}
		return (from x in array.Take(num).Select(CleanBubbleText)
			where IsUsefulContextLine(x, selectedText)
			select x).Distinct<string>(StringComparer.OrdinalIgnoreCase).TakeLast(Math.Clamp(messageLimit, 1, 60)).ToArray();
	}

	private static AutomationElement? FindStart(ChatWindowInfo chat, PixelRect? selectedBounds, (int X, int Y) cursor)
	{
		if (!selectedBounds.HasValue)
		{
			try
			{
				AutomationElement focusedElement = AutomationElement.FocusedElement;
				if (Belongs(focusedElement, chat))
				{
					return focusedElement;
				}
			}
			catch
			{
			}
		}
		object obj2;
		if (!selectedBounds.HasValue)
		{
			obj2 = new(int, int)[1] { cursor };
		}
		else
		{
			PixelRect valueOrDefault = selectedBounds.GetValueOrDefault();
			obj2 = new(int, int)[2]
			{
				((valueOrDefault.Left + valueOrDefault.Right) / 2, (valueOrDefault.Top + valueOrDefault.Bottom) / 2),
				cursor
			};
		}
		(int, int)[] array = ((int, int)[])obj2;
		for (int i = 0; i < array.Length; i++)
		{
			(int, int) tuple = array[i];
			try
			{
				AutomationElement automationElement = AutomationElement.FromPoint(new Point(tuple.Item1, tuple.Item2));
				if (Belongs(automationElement, chat))
				{
					return automationElement;
				}
			}
			catch
			{
			}
		}
		try
		{
			AutomationElement focusedElement2 = AutomationElement.FocusedElement;
			if (Belongs(focusedElement2, chat))
			{
				return focusedElement2;
			}
		}
		catch
		{
		}
		try
		{
			return AutomationElement.FromHandle(chat.Handle);
		}
		catch
		{
			return null;
		}
	}

	private static PixelRect? FindFocusedSelectionBounds(ChatWindowInfo chat, string selectedText)
	{
		try
		{
			AutomationElement focusedElement = AutomationElement.FocusedElement;
			if (!Belongs(focusedElement, chat))
			{
				return null;
			}
			foreach (AutomationElement item in Ancestors(focusedElement, chat, 6))
			{
				if (!TryTextPattern(item, out TextPattern pattern))
				{
					continue;
				}
				TextPatternRange[] selection;
				try
				{
					selection = pattern.GetSelection();
				}
				catch
				{
					continue;
				}
				if (selection == null || selection.Length == 0)
				{
					continue;
				}
				TextPatternRange[] array = selection;
				foreach (TextPatternRange textPatternRange in array)
				{
					string text;
					try
					{
						text = textPatternRange.GetText(4002);
					}
					catch
					{
						continue;
					}
					if (!ContainsSelection(text, selectedText))
					{
						continue;
					}
					try
					{
						Rect rect = textPatternRange.GetBoundingRectangles().FirstOrDefault((Rect x) => x.Width > 0.0 && x.Height > 0.0);
						if (!rect.IsEmpty && rect.Width > 0.0 && rect.Height > 0.0)
						{
							return new PixelRect((int)Math.Floor(rect.Left), (int)Math.Floor(rect.Top), (int)Math.Ceiling(rect.Right), (int)Math.Ceiling(rect.Bottom));
						}
					}
					catch
					{
					}
				}
			}
			return Bounds(focusedElement);
		}
		catch
		{
			return null;
		}
	}

	private static AutomationElement? FindSelectedContainer(AutomationElement start, ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds)
	{
		AutomationElement automationElement = null;
		foreach (AutomationElement item in Ancestors(start, chat, 8))
		{
			PixelRect? pixelRect = Bounds(item);
			if (!pixelRect.HasValue)
			{
				continue;
			}
			if (!ContainsSelection(ExtractElementText(item, 3000), selectedText))
			{
				if (!selectedBounds.HasValue)
				{
					continue;
				}
				PixelRect valueOrDefault = selectedBounds.GetValueOrDefault();
				if (!Contains(pixelRect.Value, valueOrDefault))
				{
					continue;
				}
			}
			if ((double)pixelRect.Value.Width > (double)chat.Bounds.Width * 0.75 || (double)pixelRect.Value.Height > (double)chat.Bounds.Height * 0.55)
			{
				if ((object)automationElement != null)
				{
					break;
				}
			}
			else
			{
				automationElement = item;
			}
		}
		return automationElement ?? start;
	}

	private static (AutomationElement Parent, AutomationElement SelectedChild)? FindConversationParent(AutomationElement selected, ChatWindowInfo chat, string selectedText, PixelRect? selectedBounds)
	{
		AutomationElement element = selected;
		TreeWalker controlViewWalker = TreeWalker.ControlViewWalker;
		for (int i = 0; i < 7; i++)
		{
			AutomationElement parent;
			try
			{
				parent = controlViewWalker.GetParent(element);
			}
			catch
			{
				break;
			}
			if ((object)parent == null || !Belongs(parent, chat))
			{
				break;
			}
			IReadOnlyList<AutomationElement> readOnlyList = SafeChildren(parent);
			int count = readOnlyList.Count;
			if (count >= 2 && count <= 250)
			{
				AutomationElement automationElement = null;
				(int, int)? tuple = null;
				if (selectedBounds.HasValue)
				{
					PixelRect valueOrDefault = selectedBounds.GetValueOrDefault();
					tuple = ((valueOrDefault.Left + valueOrDefault.Right) / 2, (valueOrDefault.Top + valueOrDefault.Bottom) / 2);
				}
				foreach (AutomationElement item in readOnlyList)
				{
					PixelRect? pixelRect = Bounds(item);
					if (!pixelRect.HasValue)
					{
						continue;
					}
					if (tuple.HasValue)
					{
						(int, int) valueOrDefault2 = tuple.GetValueOrDefault();
						if (pixelRect.Value.Left <= valueOrDefault2.Item1 && pixelRect.Value.Right >= valueOrDefault2.Item1 && pixelRect.Value.Top <= valueOrDefault2.Item2 && pixelRect.Value.Bottom >= valueOrDefault2.Item2)
						{
							automationElement = item;
							break;
						}
					}
					if (ContainsSelection(ExtractElementText(item, 2200), selectedText))
					{
						automationElement = item;
						break;
					}
				}
				if ((object)automationElement != null)
				{
					PixelRect? pixelRect2 = Bounds(automationElement);
					int num = 0;
					int num2 = 0;
					foreach (AutomationElement item2 in readOnlyList)
					{
						PixelRect? pixelRect3 = Bounds(item2);
						if (!pixelRect3.HasValue || pixelRect3.Value.Height < 8)
						{
							continue;
						}
						string text = ExtractElementText(item2, 800);
						bool num3 = IsUsefulContextLine(text, selectedText);
						if (num3 || ContainsSelection(text, selectedText))
						{
							num++;
						}
						if (num3 && pixelRect2.HasValue)
						{
							PixelRect valueOrDefault3 = pixelRect2.GetValueOrDefault();
							if (pixelRect3.Value.Bottom <= valueOrDefault3.Top + 3)
							{
								num2++;
							}
						}
					}
					if (num >= 2 && num2 >= 1)
					{
						return (parent, automationElement);
					}
				}
			}
			element = parent;
		}
		return null;
	}

	internal string SpeakerFor(PixelRect rect, PixelRect area)
	{
		return GuessSpeaker(rect, area);
	}

	internal string[] ClassifyRows(IReadOnlyList<PixelRect?> rows, PixelRect area)
	{
		return SpeakerLayout.Classify(rows, area, OutgoingCenterThreshold, IncomingCenterThreshold);
	}

	private string GuessSpeaker(PixelRect rect, PixelRect area)
	{
		if (area.Width <= 0)
		{
			return "unknown";
		}
		double num = ((double)(rect.Left + rect.Right) / 2.0 - (double)area.Left) / (double)area.Width;
		if (num >= OutgoingCenterThreshold)
		{
			return "me";
		}
		if (num <= IncomingCenterThreshold)
		{
			return "them";
		}
		return "unknown";
	}

	private static bool WithinConversationBand(PixelRect rect, PixelRect area)
	{
		if (area.Width <= 0 || area.Height <= 0)
		{
			return false;
		}
		double num = (double)(rect.Left + rect.Right) / 2.0;
		double num2 = (double)(rect.Top + rect.Bottom) / 2.0;
		if (num >= (double)area.Left + (double)area.Width * 0.05 && num <= (double)area.Right - (double)area.Width * 0.03 && num2 >= (double)area.Top + (double)area.Height * 0.03)
		{
			return num2 <= (double)area.Bottom - (double)area.Height * 0.03;
		}
		return false;
	}

	internal static bool IsUsefulContextLine(string? text, string selectedText)
	{
		string text2 = CleanBubbleText(text);
		if (text2.Length < 2 || text2.Length > 1400 || ContainsSelection(text2, selectedText))
		{
			return false;
		}
		if (TimeOnly.IsMatch(text2))
		{
			return false;
		}
		bool flag;
		switch (text2)
		{
		case "…":
		case "...":
		case "✓":
		case "✓✓":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return false;
		}
		return text2.Any(char.IsLetterOrDigit);
	}

	internal static string CleanBubbleText(string? text)
	{
		string text2 = ChatContextPolicy.CleanMessage(text);
		if (text2.Length == 0)
		{
			return text2;
		}
		string[] value = (from x in text2.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			where !TimeOnly.IsMatch(x) && !(x == "✓") && !(x == "✓✓")
			select x).ToArray();
		return string.Join("\n", value).Trim();
	}

	private static string ExtractElementText(AutomationElement element, int maxLength)
	{
		try
		{
			if (element.Current.IsPassword || element.Current.IsOffscreen)
			{
				return "";
			}
			if (TryTextPattern(element, out TextPattern pattern))
			{
				string text = pattern.DocumentRange.GetText(maxLength);
				if (!string.IsNullOrWhiteSpace(text))
				{
					return text.Trim();
				}
			}
			string name = element.Current.Name;
			if (!string.IsNullOrWhiteSpace(name))
			{
				return (name.Trim().Length > maxLength) ? name.Trim().Substring(0, maxLength) : name.Trim();
			}
			if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObject))
			{
				string value = ((ValuePattern)patternObject).Current.Value;
				if (!string.IsNullOrWhiteSpace(value))
				{
					return (value.Trim().Length > maxLength) ? value.Trim().Substring(0, maxLength) : value.Trim();
				}
			}
		}
		catch
		{
		}
		return "";
	}

	private static bool TryTextPattern(AutomationElement element, out TextPattern pattern)
	{
		pattern = null;
		try
		{
			if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject) || !(patternObject is TextPattern textPattern))
			{
				return false;
			}
			pattern = textPattern;
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static IReadOnlyList<AutomationElement> SafeChildren(AutomationElement element)
	{
		try
		{
			AutomationElementCollection automationElementCollection = element.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
			List<AutomationElement> list = new List<AutomationElement>(automationElementCollection.Count);
			foreach (AutomationElement item in automationElementCollection)
			{
				list.Add(item);
			}
			return list;
		}
		catch
		{
			return Array.Empty<AutomationElement>();
		}
	}

	private static IEnumerable<AutomationElement> Ancestors(AutomationElement start, ChatWindowInfo chat, int max)
	{
		AutomationElement element = start;
		TreeWalker walker = TreeWalker.ControlViewWalker;
		int level = 0;
		while ((object)element != null && level < max && Belongs(element, chat))
		{
			yield return element;
			try
			{
				element = walker.GetParent(element);
			}
			catch
			{
				break;
			}
			level++;
		}
	}

	private static bool Belongs(AutomationElement? element, ChatWindowInfo chat)
	{
		if ((object)element == null)
		{
			return false;
		}
		try
		{
			uint processId = (uint)element.Current.ProcessId;
			return processId == chat.ChatProcessId || processId == chat.WindowProcessId;
		}
		catch
		{
			return false;
		}
	}

	private static PixelRect? Bounds(AutomationElement element)
	{
		try
		{
			Rect boundingRectangle = element.Current.BoundingRectangle;
			if (boundingRectangle.IsEmpty || boundingRectangle.Width <= 0.0 || boundingRectangle.Height <= 0.0)
			{
				return null;
			}
			return new PixelRect((int)Math.Floor(boundingRectangle.Left), (int)Math.Floor(boundingRectangle.Top), (int)Math.Ceiling(boundingRectangle.Right), (int)Math.Ceiling(boundingRectangle.Bottom));
		}
		catch
		{
			return null;
		}
	}

	private static bool Contains(PixelRect outer, PixelRect inner)
	{
		int num = (inner.Left + inner.Right) / 2;
		int num2 = (inner.Top + inner.Bottom) / 2;
		if (outer.Left <= num && outer.Right >= num && outer.Top <= num2)
		{
			return outer.Bottom >= num2;
		}
		return false;
	}

	internal static bool ContainsSelection(string? text, string selectedText)
	{
		string text2 = Collapse(text ?? "");
		string text3 = Collapse(selectedText);
		if (text2.Length == 0 || text3.Length == 0)
		{
			return false;
		}
		if (text2.Contains(text3, StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}
		if (text3.Length >= 12 && text2.Length >= 12)
		{
			if (!text3.Contains(text2, StringComparison.OrdinalIgnoreCase))
			{
				return text2.Contains(text3.Substring(0, Math.Min(80, text3.Length)), StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}

	private static string Collapse(string text)
	{
		return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
	}
}
