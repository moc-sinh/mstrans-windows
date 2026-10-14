using System;

namespace TransLinguaWindows;

public static class QuickCopyPolicy
{
	public static QuickCopyDecision Decide(bool enabled, bool cancelled, nint target, nint foreground, uint expectedSequence, uint currentSequence)
	{
		if (!cancelled)
		{
			if (enabled)
			{
				if (target != IntPtr.Zero && target == foreground)
				{
					if (expectedSequence == currentSequence)
					{
						return QuickCopyDecision.Copy;
					}
					return QuickCopyDecision.ClipboardChanged;
				}
				return QuickCopyDecision.FocusChanged;
			}
			return QuickCopyDecision.Disabled;
		}
		return QuickCopyDecision.Cancelled;
	}
}
