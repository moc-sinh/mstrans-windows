using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace TransLinguaWindows;

public sealed class QuickInsertService : IQuickInsertService
{
	private struct KeyboardEvent
	{
		public uint Type;

		public KeyboardEventData Data;
	}

	[StructLayout(LayoutKind.Explicit, Size = 32)]
	private struct KeyboardEventData
	{
		[FieldOffset(0)]
		public KeyboardInput Keyboard;
	}

	private struct KeyboardInput
	{
		public ushort VirtualKey;

		public ushort Scan;

		public uint Flags;

		public uint Time;

		public nint ExtraInfo;
	}

	private enum PrepareResult
	{
		ValueSet,
		PasteSelection,
		FocusChanged,
		TextChanged,
		Unsupported
	}

	private const uint InputKeyboard = 1u;

	private const uint KeyEventUp = 2u;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint count, [In] KeyboardEvent[] inputs, int size);

	[DllImport("user32.dll")]
	private static extern uint GetClipboardSequenceNumber();

	public async Task<QuickInsertResult> TryReplaceAsync(ChatTextCapture capture, string replacement, CancellationToken token)
	{
		if (!capture.CanReplace || string.IsNullOrWhiteSpace(replacement))
		{
			return QuickInsertResult.Unsupported;
		}
		token.ThrowIfCancellationRequested();
		if (capture.Origin == ChatTextOrigin.DraftCopy)
		{
			return await DraftKeys.ReplaceAsync(capture.SurfaceText, replacement, () => ChatWindows.GetForegroundWindow() == capture.Chat.Handle && ChatWindows.IsCurrent(capture.Chat), token, capture.Chat.AppId);
		}
		uint originalClipboardSequence = GetClipboardSequenceNumber();
		PrepareResult prepareResult = await Task.Run(() => Prepare(capture, replacement, token), token);
		token.ThrowIfCancellationRequested();
		switch (prepareResult)
		{
		case PrepareResult.ValueSet:
			return QuickInsertResult.Replaced;
		case PrepareResult.FocusChanged:
			return QuickInsertResult.FocusChanged;
		case PrepareResult.TextChanged:
			return QuickInsertResult.TextChanged;
		case PrepareResult.Unsupported:
			return QuickInsertResult.Unsupported;
		default:
		{
			if (ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
			{
				return QuickInsertResult.FocusChanged;
			}
			if (GetClipboardSequenceNumber() != originalClipboardSequence)
			{
				return QuickInsertResult.ClipboardChanged;
			}
			bool copied = false;
			uint ownedClipboardSequence = originalClipboardSequence;
			for (int attempt = 0; attempt < 4; attempt++)
			{
				if (copied)
				{
					break;
				}
				token.ThrowIfCancellationRequested();
				if (GetClipboardSequenceNumber() != originalClipboardSequence)
				{
					return QuickInsertResult.ClipboardChanged;
				}
				try
				{
					Clipboard.SetText(replacement);
					ownedClipboardSequence = GetClipboardSequenceNumber();
					copied = ClipboardHasExactText(replacement);
					if (!copied)
					{
						return QuickInsertResult.ClipboardChanged;
					}
				}
				catch
				{
					if (GetClipboardSequenceNumber() != originalClipboardSequence)
					{
						return QuickInsertResult.ClipboardChanged;
					}
					if (attempt < 3)
					{
						await Task.Delay(35, token);
					}
				}
			}
			if (!copied)
			{
				return QuickInsertResult.ClipboardBusy;
			}
			if (!ClipboardStillOwned(ownedClipboardSequence, replacement))
			{
				return QuickInsertResult.ClipboardChanged;
			}
			if (ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
			{
				return QuickInsertResult.FocusChanged;
			}
			PrepareResult prepareResult2 = await Task.Run(() => Prepare(capture, replacement, token), token);
			token.ThrowIfCancellationRequested();
			switch (prepareResult2)
			{
			case PrepareResult.FocusChanged:
				return QuickInsertResult.FocusChanged;
			case PrepareResult.TextChanged:
				return QuickInsertResult.TextChanged;
			default:
				return QuickInsertResult.Unsupported;
			case PrepareResult.PasteSelection:
			{
				if (ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
				{
					return QuickInsertResult.FocusChanged;
				}
				if (!ClipboardStillOwned(ownedClipboardSequence, replacement))
				{
					return QuickInsertResult.ClipboardChanged;
				}
				token.ThrowIfCancellationRequested();
				KeyboardEvent[] array = new KeyboardEvent[4]
				{
					KeyEvent(17, up: false),
					KeyEvent(86, up: false),
					KeyEvent(86, up: true),
					KeyEvent(17, up: true)
				};
				return (SendInput((uint)array.Length, array, Marshal.SizeOf<KeyboardEvent>()) != (uint)array.Length) ? QuickInsertResult.Failed : QuickInsertResult.Replaced;
			}
			}
		}
		}
	}

	private static PrepareResult Prepare(ChatTextCapture capture, string replacement, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
		{
			return PrepareResult.FocusChanged;
		}
		try
		{
			AutomationElement automationElement = ChatSurfaceReader.FindComposeElement(capture.Chat);
			if ((object)automationElement == null || ChatSurfaceReader.Fingerprint(automationElement) != capture.ElementFingerprint)
			{
				return PrepareResult.FocusChanged;
			}
			if (capture.Origin == ChatTextOrigin.Draft)
			{
				if (!TryReadWhole(automationElement, out string value) || value != capture.SurfaceText)
				{
					return PrepareResult.TextChanged;
				}
				if (ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
				{
					return PrepareResult.FocusChanged;
				}
				AutomationElement automationElement2 = ChatSurfaceReader.FindComposeElement(capture.Chat);
				if ((object)automationElement2 == null || ChatSurfaceReader.Fingerprint(automationElement2) != capture.ElementFingerprint)
				{
					return PrepareResult.FocusChanged;
				}
				if (!TryReadWhole(automationElement2, out string value2) || value2 != capture.SurfaceText)
				{
					return PrepareResult.TextChanged;
				}
				token.ThrowIfCancellationRequested();
				if (automationElement2.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObject))
				{
					ValuePattern valuePattern = (ValuePattern)patternObject;
					if (!valuePattern.Current.IsReadOnly)
					{
						token.ThrowIfCancellationRequested();
						if (ChatWindows.GetForegroundWindow() != capture.Chat.Handle || !ChatWindows.IsCurrent(capture.Chat))
						{
							return PrepareResult.FocusChanged;
						}
						valuePattern.SetValue(replacement);
						return PrepareResult.ValueSet;
					}
				}
				return PrepareResult.Unsupported;
			}
			if (capture.Origin == ChatTextOrigin.Selection)
			{
				if (!automationElement.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject2))
				{
					return PrepareResult.Unsupported;
				}
				TextPatternRange[] selection = ((TextPattern)patternObject2).GetSelection();
				if (selection == null || selection.Length != 1 || selection[0].GetText(8002) != capture.SurfaceText)
				{
					return PrepareResult.TextChanged;
				}
				return PrepareResult.PasteSelection;
			}
			return PrepareResult.Unsupported;
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch
		{
			return PrepareResult.Unsupported;
		}
	}

	private static bool ClipboardStillOwned(uint expectedSequence, string expectedText)
	{
		if (GetClipboardSequenceNumber() != expectedSequence)
		{
			return false;
		}
		return ClipboardHasExactText(expectedText);
	}

	private static bool ClipboardHasExactText(string expectedText)
	{
		try
		{
			return Clipboard.ContainsText() && Clipboard.GetText() == expectedText;
		}
		catch
		{
			return false;
		}
	}

	private static bool TryReadWhole(AutomationElement element, out string value)
	{
		value = "";
		try
		{
			if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObject))
			{
				value = ((ValuePattern)patternObject).Current.Value;
				return true;
			}
			if (element.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject2))
			{
				value = ((TextPattern)patternObject2).DocumentRange.GetText(8002);
				return true;
			}
		}
		catch
		{
		}
		return false;
	}

	private static KeyboardEvent KeyEvent(ushort key, bool up)
	{
		return new KeyboardEvent
		{
			Type = 1u,
			Data = new KeyboardEventData
			{
				Keyboard = new KeyboardInput
				{
					VirtualKey = key,
					Flags = (up ? 2u : 0u)
				}
			}
		};
	}
}
