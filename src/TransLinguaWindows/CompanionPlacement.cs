using System;

namespace TransLinguaWindows;

public static class CompanionPlacement
{
	public static PixelRect VisibleArea(PixelRect window, PixelRect work)
	{
		PixelRect result = new PixelRect(Math.Max(window.Left, work.Left), Math.Max(window.Top, work.Top), Math.Min(window.Right, work.Right), Math.Min(window.Bottom, work.Bottom));
		if (result.Width < 100 || result.Height < 100)
		{
			return work;
		}
		return result;
	}

	public static PixelRect Clamp(PixelRect desired, PixelRect area, int margin = 8)
	{
		margin = Math.Max(0, Math.Min(margin, Math.Min(area.Width, area.Height) / 4));
		int num = Math.Min(desired.Width, Math.Max(1, area.Width - margin * 2));
		int num2 = Math.Min(desired.Height, Math.Max(1, area.Height - margin * 2));
		int num3 = Math.Clamp(desired.Left, area.Left + margin, area.Right - margin - num);
		int num4 = Math.Clamp(desired.Top, area.Top + margin, area.Bottom - margin - num2);
		return new PixelRect(num3, num4, num3 + num, num4 + num2);
	}

	public static PixelRect Toolbar(ChatWindowInfo chat, ToolbarPosition position, double width, double height)
	{
		position = position.Clone();
		position.Normalize();
		PixelRect area = VisibleArea(chat.Bounds, chat.WorkArea);
		int num = (int)Math.Round(width * chat.Scale);
		int num2 = (int)Math.Round(height * chat.Scale);
		int num3 = area.Left + (int)Math.Round(position.X * (double)Math.Max(0, area.Width - num));
		int num4 = area.Top + (int)Math.Round(position.Y * (double)Math.Max(0, area.Height - num2));
		return Clamp(new PixelRect(num3, num4, num3 + num, num4 + num2), area);
	}

	public static ToolbarPosition Remember(PixelRect toolbar, ChatWindowInfo chat)
	{
		PixelRect pixelRect = VisibleArea(chat.Bounds, chat.WorkArea);
		ToolbarPosition toolbarPosition = new ToolbarPosition();
		toolbarPosition.X = (double)(toolbar.Left - pixelRect.Left) / (double)Math.Max(1, pixelRect.Width - toolbar.Width);
		toolbarPosition.Y = (double)(toolbar.Top - pixelRect.Top) / (double)Math.Max(1, pixelRect.Height - toolbar.Height);
		toolbarPosition.Normalize();
		return toolbarPosition;
	}

	public static PixelRect Panel(ChatWindowInfo chat, PixelRect toolbar, double width, double height)
	{
		int num = (int)Math.Round(width * chat.Scale);
		int num2 = (int)Math.Round(height * chat.Scale);
		int num3 = (int)Math.Round(10.0 * chat.Scale);
		return Clamp(new PixelRect(toolbar.Right - num, toolbar.Top - num3 - num2, toolbar.Right, toolbar.Top - num3), chat.WorkArea);
	}

	public static PixelRect NearAnchor(ChatWindowInfo chat, PixelRect anchor, double width, double height, int logicalGap = 8)
	{
		int num = (int)Math.Round(width * chat.Scale);
		int num2 = (int)Math.Round(height * chat.Scale);
		int num3 = (int)Math.Round((double)logicalGap * chat.Scale);
		PixelRect area = VisibleArea(chat.Bounds, chat.WorkArea);
		if (anchor.Width <= 0 || anchor.Height <= 0)
		{
			(int, int) tuple = ChatWindows.Cursor();
			anchor = new PixelRect(tuple.Item1, tuple.Item2, tuple.Item1 + 1, tuple.Item2 + 1);
		}
		int num4 = anchor.Right - num;
		int num5 = anchor.Top - num3 - num2;
		if (num5 < area.Top + 8)
		{
			num5 = anchor.Bottom + num3;
		}
		if (num5 + num2 > area.Bottom - 8)
		{
			num5 = anchor.Top + (anchor.Height - num2) / 2;
		}
		return Clamp(new PixelRect(num4, num5, num4 + num, num5 + num2), area);
	}
}
