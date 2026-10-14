using System.Runtime.InteropServices;
using System.Windows;

namespace TransLinguaWindows;

public sealed class QuickDesktop : IQuickDesktop
{
	public nint Foreground => ChatWindows.GetForegroundWindow();

	public uint ClipboardSequence => GetClipboardSequenceNumber();

	public (int X, int Y) Cursor => ChatWindows.Cursor();

	[DllImport("user32.dll")]
	private static extern uint GetClipboardSequenceNumber();

	public bool IsCurrent(ChatWindowInfo chat)
	{
		return ChatWindows.IsCurrent(chat);
	}

	public void SetClipboardText(string text)
	{
		Clipboard.SetText(text);
	}
}
