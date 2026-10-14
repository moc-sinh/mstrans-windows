using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace TransLinguaWindows;

public static class ChatSurfaceReader
{
	private const int MaxText = 8002;

	public static ChatTextCapture? ReadSmart(ChatWindowInfo chat, (int X, int Y) cursor)
	{
		if (!ChatWindows.IsCurrent(chat) || ChatWindows.GetForegroundWindow() != chat.Handle)
		{
			return null;
		}
		try
		{
			AutomationElement automationElement = FindComposeElement(chat);
			if ((object)automationElement != null)
			{
				ChatTextCapture chatTextCapture = ReadFromElement(chat, automationElement, ChatTextRole.Outgoing, composeOnly: true, cursor);
				if ((object)chatTextCapture != null)
				{
					return chatTextCapture;
				}
				ChatTextCapture chatTextCapture2 = ReadWholeEditableValue(chat, automationElement);
				if ((object)chatTextCapture2 != null)
				{
					return chatTextCapture2;
				}
			}
			return ReadSelection(chat, cursor);
		}
		catch
		{
			return null;
		}
	}

	public static ChatTextCapture? ReadSelection(ChatWindowInfo chat, (int X, int Y) cursor)
	{
		if (!ChatWindows.IsCurrent(chat) || ChatWindows.GetForegroundWindow() != chat.Handle)
		{
			return null;
		}
		try
		{
			AutomationElement automationElement = AutomationElement.FromPoint(new Point(cursor.X, cursor.Y));
			AutomationElement[] array = new AutomationElement[3]
			{
				automationElement,
				AutomationElement.FocusedElement,
				AutomationElement.FromHandle(chat.Handle)
			};
			for (int i = 0; i < array.Length; i++)
			{
				AutomationElement automationElement2 = array[i];
				int num = 0;
				while ((object)automationElement2 != null && num < 7)
				{
					AutomationElement.AutomationElementInformation current = automationElement2.Current;
					if (!BelongsToChat(current.ProcessId, chat) || current.IsPassword)
					{
						break;
					}
					AutomationElement automationElement3 = FindComposeAncestor(automationElement2, chat);
					ChatTextRole role = (((object)automationElement3 != null) ? ChatTextRole.Outgoing : ChatTextRole.Incoming);
					ChatTextCapture chatTextCapture = ReadFromElement(chat, automationElement2, role, composeOnly: false, cursor, automationElement3);
					if ((object)chatTextCapture != null)
					{
						return chatTextCapture;
					}
					automationElement2 = TreeWalker.ControlViewWalker.GetParent(automationElement2);
					num++;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	public static bool IsCurrentCompose(ChatTextCapture capture)
	{
		if (!capture.CanReplace || ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
		{
			return false;
		}
		try
		{
			AutomationElement automationElement = FindComposeElement(capture.Chat);
			return (object)automationElement != null && Fingerprint(automationElement) == capture.ElementFingerprint;
		}
		catch
		{
			return false;
		}
	}

	private static AutomationElement? FindComposeAncestor(AutomationElement element, ChatWindowInfo chat)
	{
		AutomationElement automationElement = element;
		int num = 0;
		while ((object)automationElement != null && num < 7)
		{
			try
			{
				AutomationElement.AutomationElementInformation current = automationElement.Current;
				if (!BelongsToChat(current.ProcessId, chat) || current.IsPassword)
				{
					return null;
				}
				if (IsComposeCandidate(automationElement, chat))
				{
					return automationElement;
				}
				automationElement = TreeWalker.ControlViewWalker.GetParent(automationElement);
			}
			catch
			{
				return null;
			}
			num++;
		}
		return null;
	}

	internal static AutomationElement? FindComposeElement(ChatWindowInfo chat)
	{
		AutomationElement automationElement;
		try
		{
			automationElement = AutomationElement.FocusedElement;
		}
		catch
		{
			return null;
		}
		int num = 0;
		while ((object)automationElement != null && num < 7)
		{
			AutomationElement.AutomationElementInformation current;
			try
			{
				current = automationElement.Current;
			}
			catch
			{
				return null;
			}
			if (!BelongsToChat(current.ProcessId, chat) || current.IsPassword)
			{
				return null;
			}
			if (IsComposeCandidate(automationElement, chat))
			{
				return automationElement;
			}
			try
			{
				automationElement = TreeWalker.ControlViewWalker.GetParent(automationElement);
			}
			catch
			{
				return null;
			}
			num++;
		}
		return null;
	}

	internal static string Fingerprint(AutomationElement element)
	{
		try
		{
			int[] runtimeId = element.GetRuntimeId();
			if (runtimeId != null && runtimeId.Length != 0)
			{
				return "rid:" + string.Join(".", runtimeId);
			}
		}
		catch
		{
		}
		try
		{
			AutomationElement.AutomationElementInformation current = element.Current;
			Rect boundingRectangle = current.BoundingRectangle;
			return $"fallback:{current.ProcessId}:{current.AutomationId}:{current.ClassName}:{current.ControlType?.ProgrammaticName}:{(int)boundingRectangle.Left}:{(int)boundingRectangle.Top}:{(int)boundingRectangle.Width}:{(int)boundingRectangle.Height}";
		}
		catch
		{
			return "unknown";
		}
	}

	private static ChatTextCapture? ReadFromElement(ChatWindowInfo chat, AutomationElement element, ChatTextRole role, bool composeOnly, (int X, int Y) cursor, AutomationElement? composeOwner = null)
	{
		if (composeOnly && !IsComposeCandidate(element, chat))
		{
			return null;
		}
		try
		{
			if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject))
			{
				return null;
			}
			TextPatternRange[] selection = ((TextPattern)patternObject).GetSelection();
			if (selection == null || selection.Length != 1)
			{
				return null;
			}
			string text = selection[0].GetText(8002);
			if (string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			string text2 = text.Trim();
			Rect rect = selection[0].GetBoundingRectangles().FirstOrDefault((Rect r) => r.Width > 0.0 && r.Height > 0.0);
			PixelRect bounds = ((rect.IsEmpty || rect.Width <= 0.0) ? ElementBounds(element, cursor) : new PixelRect((int)Math.Floor(rect.Left), (int)Math.Floor(rect.Top), (int)Math.Ceiling(rect.Right), (int)Math.Ceiling(rect.Bottom)));
			AutomationElement automationElement = ((role == ChatTextRole.Outgoing) ? (composeOwner ?? FindComposeAncestor(element, chat)) : null);
			ChatTextCapture chatTextCapture = new ChatTextCapture(chat, text2, text, bounds, role, ChatTextOrigin.Selection, Fingerprint(automationElement ?? element));
			if (role == ChatTextRole.Outgoing)
			{
				chatTextCapture = chatTextCapture with
				{
					ReplacementVerified = ((object)automationElement != null && SelectionMatches(automationElement, text))
				};
			}
			return chatTextCapture;
		}
		catch
		{
			return null;
		}
	}

	private static bool SelectionMatches(AutomationElement element, string expected)
	{
		try
		{
			if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject))
			{
				return false;
			}
			TextPatternRange[] selection = ((TextPattern)patternObject).GetSelection();
			return selection != null && selection.Length == 1 && selection[0].GetText(8002) == expected;
		}
		catch
		{
			return false;
		}
	}

	private static ChatTextCapture? ReadWholeEditableValue(ChatWindowInfo chat, AutomationElement element)
	{
		try
		{
			string text = null;
			if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObject))
			{
				text = ((ValuePattern)patternObject).Current.Value;
			}
			if (string.IsNullOrWhiteSpace(text) && element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject2))
			{
				text = ((TextPattern)patternObject2).DocumentRange.GetText(8002);
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				return null;
			}
			string text2 = text.Trim();
			if (text2.Length == 0)
			{
				return null;
			}
			object patternObject3;
			bool replacementVerified = element.TryGetCurrentPattern(ValuePattern.Pattern, out patternObject3) && !((ValuePattern)patternObject3).Current.IsReadOnly;
			return new ChatTextCapture(chat, text2, text, ElementBounds(element, ChatWindows.Cursor()), ChatTextRole.Outgoing, ChatTextOrigin.Draft, Fingerprint(element))
			{
				ReplacementVerified = replacementVerified
			};
		}
		catch
		{
			return null;
		}
	}

	private static PixelRect ElementBounds(AutomationElement element, (int X, int Y) fallback)
	{
		try
		{
			Rect boundingRectangle = element.Current.BoundingRectangle;
			if (!boundingRectangle.IsEmpty && boundingRectangle.Width > 0.0 && boundingRectangle.Height > 0.0)
			{
				return new PixelRect((int)Math.Floor(boundingRectangle.Left), (int)Math.Floor(boundingRectangle.Top), (int)Math.Ceiling(boundingRectangle.Right), (int)Math.Ceiling(boundingRectangle.Bottom));
			}
		}
		catch
		{
		}
		return new PixelRect(fallback.X, fallback.Y, fallback.X + 1, fallback.Y + 1);
	}

	private static bool BelongsToChat(int processId, ChatWindowInfo chat)
	{
		if (processId != chat.ChatProcessId)
		{
			return processId == chat.WindowProcessId;
		}
		return true;
	}

	private static bool IsComposeCandidate(AutomationElement element, ChatWindowInfo chat)
	{
		try
		{
			AutomationElement.AutomationElementInformation current = element.Current;
			if (!BelongsToChat(current.ProcessId, chat) || current.IsPassword || !current.IsEnabled || !current.IsKeyboardFocusable)
			{
				return false;
			}
			Rect boundingRectangle = current.BoundingRectangle;
			if (boundingRectangle.IsEmpty || boundingRectangle.Width < 100.0 * chat.Scale || boundingRectangle.Height < 18.0 * chat.Scale)
			{
				return false;
			}
			if (boundingRectangle.Top + boundingRectangle.Height / 2.0 < (double)chat.Bounds.Top + (double)chat.Bounds.Height * 0.56)
			{
				return false;
			}
			if (boundingRectangle.Height > (double)chat.Bounds.Height * 0.42 || boundingRectangle.Width > (double)chat.Bounds.Width * 0.96)
			{
				return false;
			}
			if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObject) && !((ValuePattern)patternObject).Current.IsReadOnly)
			{
				return true;
			}
			object patternObject2;
			return current.ControlType == ControlType.Edit || (current.ControlType == ControlType.Document && element.TryGetCurrentPattern(TextPattern.Pattern, out patternObject2));
		}
		catch
		{
			return false;
		}
	}
}
