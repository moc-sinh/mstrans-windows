using System;

namespace TransLinguaWindows;

public sealed class ToolbarPosition
{
	public double X { get; set; } = 0.64;

	public double Y { get; set; } = 0.88;

	public ToolbarPosition Clone()
	{
		return new ToolbarPosition
		{
			X = X,
			Y = Y
		};
	}

	public void Normalize()
	{
		X = (double.IsFinite(X) ? Math.Clamp(X, 0.0, 1.0) : 0.64);
		Y = (double.IsFinite(Y) ? Math.Clamp(Y, 0.0, 1.0) : 0.88);
	}
}
