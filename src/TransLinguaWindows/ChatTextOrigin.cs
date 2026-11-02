namespace TransLinguaWindows;

public enum ChatTextOrigin
{
	Selection,
	Draft,
	Clipboard,
	// The whole chat box copied with Ctrl+A, Ctrl+C (DraftKeys): replaced with the keyboard, around its @mentions.
	DraftCopy
}
