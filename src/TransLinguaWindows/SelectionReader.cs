namespace TransLinguaWindows;

public static class SelectionReader
{
	public static ChatTextCapture? Read(ChatWindowInfo chat, (int X, int Y) cursor)
	{
		return ChatSurfaceReader.ReadSelection(chat, cursor);
	}
}
