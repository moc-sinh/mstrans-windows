using System.Collections.Generic;

namespace TransLinguaWindows;

public sealed record NumberDiff(IReadOnlyList<string> Missing, IReadOnlyList<string> Extra)
{
	public bool IsEmpty
	{
		get
		{
			if (Missing.Count == 0)
			{
				return Extra.Count == 0;
			}
			return false;
		}
	}
}
