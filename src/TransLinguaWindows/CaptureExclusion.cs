using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TransLinguaWindows;

// MSTrans's own floating windows (translation popup, chip) are left out of screen captures, so the Zalo screen reader
// can copy the chat from the screen even while the popup covers part of it. Before this, a covered chat was read with
// PrintWindow, which often gives Zalo (Chromium, GPU) a blank or stale image: in the 10/2026 logs 18 of 27 reads made
// at translation time went that way, and most Zalo translations ended up without context. Also hides these windows
// from the user's own screenshots and screen sharing (Windows 10 2004 and later).
public static class CaptureExclusion
{
	private const uint ExcludeFromCapture = 0x11;

	private static readonly ConcurrentDictionary<nint, byte> Excluded = new ConcurrentDictionary<nint, byte>();

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

	// Call once the window has a handle (SourceInitialized or later).
	public static bool Apply(Window window)
	{
		nint handle = new WindowInteropHelper(window).Handle;
		if (handle == 0)
		{
			return false;
		}
		if (!SetWindowDisplayAffinity(handle, ExcludeFromCapture))
		{
			DiagnosticLog.Warn("capture.exclude.failed", $"window={window.GetType().Name} win32={Marshal.GetLastWin32Error()}");
			return false;
		}
		Excluded[handle] = 0;
		window.Closed += delegate
		{
			Excluded.TryRemove(handle, out _);
		};
		return true;
	}

	// A window a screen capture does not see, so it does not hide what lies under it.
	public static bool IsExcluded(nint window)
	{
		return Excluded.ContainsKey(window);
	}
}
