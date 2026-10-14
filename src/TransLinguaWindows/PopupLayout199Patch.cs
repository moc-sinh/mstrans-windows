using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace TransLinguaWindows;

// Injected into the supplied 1.9.9 assembly. No text capture, network, settings or clipboard access.
public static class PopupLayout199Patch
{
    public static PixelRect? Resolve(ChatWindowInfo chat, (int X, int Y) cursor, PixelRect? anchor)
    {
        PixelRect area = CompanionPlacement.VisibleArea(chat.Bounds, chat.WorkArea);
        bool valid = anchor.HasValue && anchor.Value.Width > 0 && anchor.Value.Height > 0
            && anchor.Value.Height < area.Height * .65 && anchor.Value.Width <= area.Width
            && anchor.Value.Right > area.Left && anchor.Value.Left < area.Right
            && anchor.Value.Bottom > area.Top && anchor.Value.Top < area.Bottom;
        if (ChatWindows.GetForegroundWindow() != chat.Handle) return valid ? anchor : null;
        int x = valid ? anchor!.Value.Left + anchor.Value.Width / 2 : cursor.X;
        int y = valid ? anchor!.Value.Top + anchor.Value.Height / 2 : cursor.Y;
        if (x < area.Left || x >= area.Right || y < area.Top || y >= area.Bottom)
            return valid ? anchor : null;
        // The optical fallback is for native Zalo, whose selection bounds can be absent.
        // Existing bounds on other apps remain authoritative.
        if (chat.AppId != "zalo") return valid ? anchor : null;
        // Foreground alone does not prove that a minimized/covered window is painted here.
        if (!ChatWindows.IsRegionUnobscured(chat, new PixelRect(x - 1, y - 1, x + 1, y + 1)))
            return valid ? anchor : null;
        try
        {
            using (var bitmap = new Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(area.Left, area.Top, 0, 0, bitmap.Size, CopyPixelOperation.SourceCopy);
                var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                int[] pixels = new int[bitmap.Width * bitmap.Height];
                try
                {
                    for (int row = 0; row < bitmap.Height; row++)
                        Marshal.Copy(data.Scan0 + row * data.Stride, pixels, row * bitmap.Width, bitmap.Width);
                }
                finally { bitmap.UnlockBits(data); }
                var found = DetectBubble(pixels, bitmap.Width, bitmap.Height, x - area.Left, y - area.Top, chat.Scale);
                if (found.HasValue)
                {
                    PixelRect r = found.Value;
                    return new PixelRect(r.Left + area.Left, r.Top + area.Top, r.Right + area.Left, r.Bottom + area.Top);
                }
            }
        }
        catch { /* Geometry fallback must never fail a translation. */ }
        return valid ? anchor : null;
    }

    private static bool Same(int a, int b)
    {
        return Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255)) <= 3
            && Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)) <= 3
            && Math.Abs((a & 255) - (b & 255)) <= 3;
    }

    private static double Fraction(int[] pixels, int width, int row, int left, int right, int color)
    {
        int step = Math.Max(1, (right - left) / 160), count = 0, matched = 0;
        for (int x = left + 3; x < right - 3; x += step)
        { count++; if (Same(pixels[row * width + x], color)) matched++; }
        return count == 0 ? 0 : (double)matched / count;
    }

    private static bool InsideRow(int[] pixels, int width, int row, int left, int right, int color, double scale)
    {
        if (Fraction(pixels, width, row, left, right, color) >= .52) return true;
        // Dense Chinese strokes can cover most of a text row. The padding strips
        // at BOTH sides still identify the bubble; do not stop at that text row.
        int inset = Math.Max(4, (int)(4 * scale));
        int strip = Math.Max(4, (int)(7 * scale));
        int matchedLeft = 0, matchedRight = 0;
        for (int i = 0; i < strip; i++)
        {
            if (Same(pixels[row * width + left + inset + i], color)) matchedLeft++;
            if (Same(pixels[row * width + right - inset - i - 1], color)) matchedRight++;
        }
        return matchedLeft >= strip * .75 && matchedRight >= strip * .75;
    }

    // Pixel geometry only: no OCR and no message text is read or retained.
    public static PixelRect? DetectBubble(int[] pixels, int width, int height, int px, int py, double scale)
    {
        if (pixels.Length != width * height || px < 0 || py < 0 || px >= width || py >= height) return null;
        scale = scale > 0 ? scale : 1;
        int minWidth = Math.Max(80, (int)(85 * scale));
        int limitGap = Math.Max(12, (int)(25 * scale));
        int maxHeight = Math.Min((int)(300 * scale), height / 2);
        int[] shifts = { 0, -5, 5, -12, 12, -24, 24, -40, 40, -64, 64 };
        PixelRect? best = null; double bestScore = double.MaxValue;
        foreach (int sy in shifts)
        {
            int row = py + (int)(sy * scale);
            if (row < 8 || row >= height - 8) continue;
            for (int sx = -16; sx <= 16; sx += 8)
            {
                int seed = Math.Clamp(px + (int)(sx * scale), 4, width - 5);
                int color = pixels[row * width + seed];
                int left = seed, right = seed + 1, gap = 0;
                for (int x = seed - 1; x >= 0; x--)
                {
                    if (Same(pixels[row * width + x], color)) { left = x; gap = 0; }
                    else if (++gap > limitGap) break;
                }
                gap = 0;
                for (int x = seed + 1; x < width; x++)
                {
                    if (Same(pixels[row * width + x], color)) { right = x + 1; gap = 0; }
                    else if (++gap > limitGap) break;
                }
                if (right - left < minWidth || right - left > width * .91 || left < width * .12
                    || right > width - 5 || Fraction(pixels, width, row, left, right, color) < .58) continue;
                int top = row, bottom = row + 1;
                for (int y = row - 1; y >= 4 && row - y <= maxHeight; y--)
                {
                    if (!InsideRow(pixels, width, y, left, right, color, scale)) break;
                    top = y;
                }
                for (int y = row + 1; y < height - 4 && y - row <= maxHeight; y++)
                {
                    if (!InsideRow(pixels, width, y, left, right, color, scale)) break;
                    bottom = y + 1;
                }
                if (bottom - top < 12 * scale || bottom - top >= maxHeight
                    || top < 45 * scale || bottom > height - 55 * scale) continue;
                double dx = px < left ? left - px : px >= right ? px - right : 0;
                double dy = py < top ? top - py : py >= bottom ? py - bottom : 0;
                double score = dx * dx + dy * dy;
                if (score < bestScore || (score == bestScore && best.HasValue && (right - left) > best.Value.Width))
                { bestScore = score; best = new PixelRect(left, top, right, bottom); }
            }
        }
        return best;
    }

    public static PixelRect Placement(PixelRect area, PixelRect? anchor, (int X, int Y) cursor,
        double scale, double desiredHeight, double previousHeight, bool growOnly)
    {
        scale = scale > 0 ? scale : 1;
        int edge = Math.Max(4, (int)Math.Round(8 * scale));
        int gap = Math.Max(4, (int)Math.Round(6 * scale));
        int availableWidth = Math.Max(1, area.Width - edge * 2);
        int minWidth = Math.Min(availableWidth, (int)Math.Round(360 * scale));
        int width = anchor.HasValue ? Math.Clamp(anchor.Value.Width, minWidth, availableWidth)
            : Math.Min(availableWidth, (int)Math.Round(800 * scale));
        int left = anchor.HasValue ? anchor.Value.Left : cursor.X - width / 2;
        left = Math.Clamp(left, area.Left + edge, Math.Max(area.Left + edge, area.Right - edge - width));
        int maxHeight = Math.Max(1, area.Height - edge * 2);
        int naturalHeight = Math.Clamp((int)Math.Ceiling(desiredHeight * scale), Math.Min(maxHeight, (int)(110 * scale)), maxHeight);
        if (growOnly) naturalHeight = Math.Min(maxHeight, Math.Max(naturalHeight, (int)Math.Round(previousHeight * scale)));
        int top, height;
        if (anchor.HasValue)
        {
            int above = Math.Max(0, anchor.Value.Top - gap - area.Top - edge);
            int below = Math.Max(0, area.Bottom - edge - anchor.Value.Bottom - gap);
            // Prefer immediately above. Scroll rather than move down when useful space exists above.
            if (above >= Math.Min(naturalHeight, (int)(125 * scale)) || above >= below)
            { height = Math.Min(naturalHeight, Math.Max(1, above)); top = anchor.Value.Top - gap - height; }
            else
            { height = Math.Min(naturalHeight, Math.Max(1, below)); top = anchor.Value.Bottom + gap; }
        }
        else
        {
            height = Math.Min(naturalHeight, maxHeight);
            top = cursor.Y - gap - height;
        }
        top = Math.Clamp(top, area.Top + edge, Math.Max(area.Top + edge, area.Bottom - edge - height));
        return new PixelRect(left, top, left + width, top + height);
    }

    public static void Layout(Window window, Border root, ChatWindowInfo? chat, (int X, int Y) cursor, PixelRect? anchor, bool growOnly)
    {
        if (chat == null || !window.IsVisible) return;
        double scale = chat.Scale > 0 ? chat.Scale : 1;
        PixelRect area = CompanionPlacement.VisibleArea(chat.Bounds, chat.WorkArea);
        PixelRect first = Placement(area, anchor, cursor, scale, 160, 0, false);
        double width = first.Width / scale;
        // Removing the old explicit height before Measure allows the wrapped text to request its full height.
        root.Measure(new System.Windows.Size(width, double.PositiveInfinity));
        double naturalHeight = Math.Ceiling(root.DesiredSize.Height);
        PixelRect placed = Placement(area, anchor, cursor, scale, naturalHeight, window.Height, growOnly);
        window.Width = placed.Width / scale;
        window.Height = placed.Height / scale;
        ChatWindows.Place(new WindowInteropHelper(window).Handle, placed);
    }
}
