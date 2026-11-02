using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace TransLinguaWindows;

// Reads and rewrites the chat box with the keyboard. Zalo's box gives UI Automation no text selection and every UIA
// call stalls Zalo, so the box is driven the way a user would: Ctrl+A, Ctrl+C to read it; for a replacement, each
// piece that changes is selected with Shift+arrows from one end of the box and copied back to check it before
// Ctrl+V. An @mention tag between the pieces is never selected, so the chat app keeps it as a tag. Never presses
// Enter. Runs on the UI thread, which owns the clipboard calls.
public static class DraftKeys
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

	private const ushort Shift = 16, Control = 17, Menu = 18, End = 35, Home = 36, Left = 37, Right = 39, Delete = 46, KeyA = 65, KeyC = 67, KeyV = 86, LeftWin = 91, RightWin = 92;

	// Pieces are selected one arrow press per character; a longer piece is left to the user's own Ctrl+V.
	private const int MaxStops = 2000;

	// A copy this tall is not a draft: the focus was outside the box and Ctrl+A selected the conversation.
	private const int MaxDraftLines = 20;

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint SendInput(uint count, [In] KeyboardEvent[] inputs, int size);

	[DllImport("user32.dll")]
	private static extern uint GetClipboardSequenceNumber();

	[DllImport("user32.dll")]
	private static extern short GetAsyncKeyState(int virtualKey);

	[DllImport("user32.dll")]
	private static extern uint MapVirtualKey(uint code, uint mapType);

	[StructLayout(LayoutKind.Sequential)]
	private struct LastInputInfo
	{
		public uint Size;

		public uint Time;
	}

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInputInfo info);

	// No key or mouse input for this long: a replacement that starts now does not land between the user's keys.
	public static bool UserIdle(int milliseconds)
	{
		LastInputInfo info = new LastInputInfo
		{
			Size = (uint)Marshal.SizeOf<LastInputInfo>()
		};
		return GetLastInputInfo(ref info) && (uint)Environment.TickCount - info.Time > milliseconds;
	}

	// The whole box, or null when nothing was copied or the copy is not a draft. Ctrl+A's selection is collapsed to a
	// caret at the end right after, so a key typed next cannot replace the draft. ok: the chat box is still in front.
	public static async Task<string?> CopyDraftAsync(Func<bool> ok, CancellationToken token, string app = "")
	{
		Stopwatch timer = Stopwatch.StartNew();
		string? text = null;
		string result;
		if (!await ModifiersReleasedAsync(token) || !ok())
		{
			result = "busy";
		}
		else
		{
			text = await CopyAsync(SelectAll().Concat(Chord(Control, KeyC)).ToArray(), ok, token);
			if (ok())
			{
				Send(Tap(Right));
			}
			result = (text == null) ? "none" : ((text.Trim().Length == 0) ? "empty" : ((MentionText.Plain(text).Split('\n').Length > MaxDraftLines) ? "not_draft" : "text"));
		}
		DiagnosticLog.Info("capture.draft", $"app={app} result={result} chars={text?.Length ?? 0} mentions={(text != null && MentionText.HasMention(text) ? "yes" : "no")} ms={timer.ElapsedMilliseconds}");
		return (result == "text") ? text : null;
	}

	// Turns the box from draft (as CopyDraftAsync returned it) into translation. Without @mentions the whole box is
	// replaced; with them only the text around the first group of mentions. Both pieces are checked before either
	// changes, and the box must still hold the draft, so a failed check leaves the box as it was.
	public static async Task<QuickInsertResult> ReplaceAsync(string draft, string translation, Func<bool> ok, CancellationToken token, string app = "")
	{
		Stopwatch timer = Stopwatch.StartNew();
		MentionText.Plan? plan = MentionText.PlanFor(draft, translation);
		QuickInsertResult result = await ReplaceCoreAsync(draft, translation, plan, ok, token);
		DiagnosticLog.Info("insert.draft", $"app={app} result={result} mentions={(plan != null ? "kept" : (MentionText.HasMention(draft) ? "changed" : "none"))} lost={plan?.Lost ?? 0} head={plan?.Head.Length ?? 0} tail={plan?.Tail.Length ?? draft.Length} ms={timer.ElapsedMilliseconds}");
		return result;
	}

	private static async Task<QuickInsertResult> ReplaceCoreAsync(string draft, string translation, MentionText.Plan? plan, Func<bool> ok, CancellationToken token)
	{
		// A later tag with words before it cannot be stepped over by counting characters (a tag is one caret stop),
		// so mentions spread through the message are refused like a changed one.
		if ((plan == null && MentionText.HasMention(draft)) || (plan != null && plan.Lost > 0))
		{
			return QuickInsertResult.MentionChanged;
		}
		if (plan != null && (MentionText.CaretStops(plan.Head) > MaxStops || MentionText.CaretStops(plan.Tail) > MaxStops))
		{
			return QuickInsertResult.Unsupported;
		}
		if (!ok())
		{
			return QuickInsertResult.FocusChanged;
		}
		if (!await ModifiersReleasedAsync(token))
		{
			return QuickInsertResult.Failed;
		}
		// The box still holds the draft. Ctrl+A also leaves it all selected for a replacement without mentions.
		string? now = await CopyAsync(SelectAll().Concat(Chord(Control, KeyC)).ToArray(), ok, token);
		if (now == null)
		{
			Collapse(ok);
			return ok() ? QuickInsertResult.Unsupported : QuickInsertResult.FocusChanged;
		}
		if (MentionText.Plain(now).Trim() != MentionText.Plain(draft).Trim())
		{
			Collapse(ok);
			return QuickInsertResult.TextChanged;
		}
		QuickInsertResult? failed;
		if (plan == null)
		{
			failed = await PasteAsync(translation, ok, token);
			if (failed.HasValue)
			{
				Collapse(ok);
				return failed.Value;
			}
		}
		else
		{
			// Head is counted from the start of the box and Tail from its end, so neither selection reaches the mentions.
			if (plan.Head.Length > 0 && !await SelectedIsAsync(FromStart(plan.Head), plan.Head, fromEnd: false, ok, token))
			{
				Collapse(ok);
				return ok() ? QuickInsertResult.Unsupported : QuickInsertResult.FocusChanged;
			}
			if (plan.Tail.Length > 0 && !await SelectedIsAsync(FromEnd(plan.Tail), plan.Tail, fromEnd: true, ok, token))
			{
				Collapse(ok);
				return ok() ? QuickInsertResult.Unsupported : QuickInsertResult.FocusChanged;
			}
			// The tail first: it is still selected from its check, and replacing it does not move the head.
			if (plan.Tail != plan.NewTail)
			{
				if (plan.Tail.Length == 0)
				{
					Send(Chord(Control, End));
				}
				failed = await PasteAsync(plan.NewTail, ok, token);
				if (failed.HasValue)
				{
					Collapse(ok);
					return failed.Value;
				}
			}
			if (plan.Head != plan.NewHead)
			{
				// Copying the head again also waits until the box has taken the tail from the clipboard.
				if (plan.Head.Length > 0)
				{
					if (!await SelectedIsAsync(FromStart(plan.Head), plan.Head, fromEnd: false, ok, token))
					{
						Collapse(ok);
						return QuickInsertResult.ReplacedUnverified;
					}
				}
				else
				{
					Send(Chord(Control, Home));
				}
				failed = await PasteAsync(plan.NewHead, ok, token);
				if (failed.HasValue)
				{
					Collapse(ok);
					return QuickInsertResult.ReplacedUnverified;
				}
			}
		}
		// The box now holds the translation. The copy waits for the last paste and leaves the whole translation on the
		// clipboard, as a replacement by paste always did.
		string? after = await CopyAsync(SelectAll().Concat(Chord(Control, KeyC)).ToArray(), ok, token);
		Collapse(ok);
		if (after == null || MentionText.Plain(after).Trim() != MentionText.Plain(translation).Trim())
		{
			return QuickInsertResult.ReplacedUnverified;
		}
		return QuickInsertResult.Replaced;
	}

	// Sends keys that end in Ctrl+C; the copied text once the clipboard changes, null when it does not within 1 s.
	private static async Task<string?> CopyAsync(KeyboardEvent[] keys, Func<bool> ok, CancellationToken token)
	{
		uint before = GetClipboardSequenceNumber();
		if (!ok() || !Send(keys))
		{
			return null;
		}
		for (int i = 0; i < 25; i++)
		{
			await Task.Delay(40, token);
			if (!ok())
			{
				return null;
			}
			if (GetClipboardSequenceNumber() == before)
			{
				continue;
			}
			try
			{
				return Clipboard.ContainsText() ? Clipboard.GetText() : "";
			}
			catch
			{
				// The chat app still has the clipboard open; read again on the next tick.
			}
		}
		return null;
	}

	// Copy back what the keys selected and compare it with the piece. The side that touches the mentions must match
	// exactly; the box's own end may copy with or without a trailing line break or space.
	private static async Task<bool> SelectedIsAsync(KeyboardEvent[] keys, string expected, bool fromEnd, Func<bool> ok, CancellationToken token)
	{
		string? copied = await CopyAsync(keys, ok, token);
		if (copied == null)
		{
			return false;
		}
		string got = MentionText.Plain(copied);
		string want = MentionText.Plain(expected);
		return fromEnd ? (got.TrimEnd() == want.TrimEnd()) : (got.TrimStart() == want.TrimStart());
	}

	// Null when pasted (an empty piece is deleted instead).
	private static async Task<QuickInsertResult?> PasteAsync(string text, Func<bool> ok, CancellationToken token)
	{
		if (!ok())
		{
			return QuickInsertResult.FocusChanged;
		}
		if (text.Length == 0)
		{
			return Send(Tap(Delete)) ? null : QuickInsertResult.Failed;
		}
		bool copied = false;
		for (int attempt = 0; attempt < 4 && !copied; attempt++)
		{
			try
			{
				Clipboard.SetText(text);
				copied = true;
			}
			catch
			{
				await Task.Delay(35, token);
			}
		}
		if (!copied)
		{
			return QuickInsertResult.ClipboardBusy;
		}
		uint owned = GetClipboardSequenceNumber();
		if (!ok())
		{
			return QuickInsertResult.FocusChanged;
		}
		if (!ClipboardHolds(text) || GetClipboardSequenceNumber() != owned)
		{
			return QuickInsertResult.ClipboardChanged;
		}
		if (!Send(Chord(Control, KeyV)))
		{
			return QuickInsertResult.Failed;
		}
		// The next step writes the clipboard again; a box that reads a paste asynchronously gets time to read this one.
		await Task.Delay(150, token);
		return null;
	}

	private static bool ClipboardHolds(string text)
	{
		try
		{
			return Clipboard.ContainsText() && Clipboard.GetText() == text;
		}
		catch
		{
			return false;
		}
	}

	private static async Task<bool> ModifiersReleasedAsync(CancellationToken token)
	{
		for (int i = 0; i < 40; i++)
		{
			if (!new[] { Shift, Control, Menu, LeftWin, RightWin }.Any((ushort key) => (GetAsyncKeyState(key) & 0x8000) != 0))
			{
				return true;
			}
			await Task.Delay(25, token);
		}
		return false;
	}

	private static void Collapse(Func<bool> ok)
	{
		if (ok())
		{
			Send(Chord(Control, End));
		}
	}

	private static KeyboardEvent[] SelectAll()
	{
		return Chord(Control, KeyA);
	}

	private static KeyboardEvent[] FromStart(string piece)
	{
		return Chord(Control, Home).Concat(Extend(Right, MentionText.CaretStops(piece))).Concat(Chord(Control, KeyC)).ToArray();
	}

	private static KeyboardEvent[] FromEnd(string piece)
	{
		return Chord(Control, End).Concat(Extend(Left, MentionText.CaretStops(piece))).Concat(Chord(Control, KeyC)).ToArray();
	}

	private static KeyboardEvent[] Extend(ushort arrow, int stops)
	{
		return new[] { Key(Shift, up: false) }.Concat(Enumerable.Range(0, stops).SelectMany((int _) => Tap(arrow))).Append(Key(Shift, up: true)).ToArray();
	}

	private static KeyboardEvent[] Chord(ushort modifier, ushort key)
	{
		return new[] { Key(modifier, up: false), Key(key, up: false), Key(key, up: true), Key(modifier, up: true) };
	}

	private static KeyboardEvent[] Tap(ushort key)
	{
		return new[] { Key(key, up: false), Key(key, up: true) };
	}

	private static KeyboardEvent Key(ushort key, bool up)
	{
		uint flags = up ? 2u : 0u;
		// The navigation block, not the number pad: with Num Lock on, Shift+number-pad arrow reaches the app without Shift.
		if (key is End or Home or Left or Right or Delete)
		{
			flags |= 1u;
		}
		return new KeyboardEvent
		{
			Type = 1u,
			Data = new KeyboardEventData
			{
				Keyboard = new KeyboardInput
				{
					VirtualKey = key,
					Scan = (ushort)MapVirtualKey(key, 0u),
					Flags = flags
				}
			}
		};
	}

	private static bool Send(KeyboardEvent[] keys)
	{
		if (SendInput((uint)keys.Length, keys, Marshal.SizeOf<KeyboardEvent>()) == (uint)keys.Length)
		{
			return true;
		}
		DiagnosticLog.Warn("draft.sendinput.failed", $"win32={Marshal.GetLastWin32Error()} keys={keys.Length}");
		return false;
	}
}
