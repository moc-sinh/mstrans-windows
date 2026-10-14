namespace TransLinguaWindows;

public interface IQuickDesktop
{
	nint Foreground { get; }

	uint ClipboardSequence { get; }

	(int X, int Y) Cursor { get; }

	bool IsCurrent(ChatWindowInfo chat);

	void SetClipboardText(string text);
}
