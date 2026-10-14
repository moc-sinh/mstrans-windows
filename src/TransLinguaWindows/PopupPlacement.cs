using System;

namespace TransLinguaWindows;

public static class PopupPlacement
{
	public static double WidthFor(PixelRect anchor, PixelRect area, double scale, double minWidth, double padding)
	{
		double max = Math.Max(minWidth, (double)(area.Width - 16) / scale);
		return Math.Clamp((double)anchor.Width / scale + padding, minWidth, max);
	}

	public static PixelRect AboveMessage(PixelRect anchor, PixelRect area, int width, int height, int gap, int inset)
	{
		int num = anchor.Left - inset;
		if (num + width > area.Right - 8)
		{
			num = area.Right - 8 - width;
		}
		num = Math.Max(num, area.Left + 8);
		int num2 = anchor.Top - gap - height;
		if (num2 < area.Top + 8)
		{
			num2 = anchor.Bottom + gap;
			if (num2 + height > area.Bottom - 8)
			{
				num2 = area.Top + 8;
			}
		}
		int num3 = Math.Min(width, Math.Max(1, area.Width - 16));
		int num4 = Math.Min(height, Math.Max(1, area.Height - 16));
		num2 = Math.Clamp(num2, area.Top + 8, Math.Max(area.Top + 8, area.Bottom - 8 - num4));
		return new PixelRect(num, num2, num + num3, num2 + num4);
	}
}
