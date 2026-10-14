using System;
using System.Collections.Generic;
using System.Linq;

namespace TransLinguaWindows;

public static class SpeakerLayout
{
	public const double WideRow = 0.8;

	public const double GapMargin = 0.1;

	public const double MinSeparation = 0.15;

	public const double CalibratedMargin = 0.1;

	public static string[] Classify(IReadOnlyList<PixelRect?> rows, PixelRect area, double outgoingThreshold, double incomingThreshold)
	{
		string[] array = new string[rows.Count];
		double num = area.Width;
		if (num <= 0.0)
		{
			Array.Fill(array, "unknown");
			return array;
		}
		int num2 = 0;
		int num3 = 0;
		List<(double, double)> list = new List<(double, double)>();
		foreach (PixelRect? row in rows)
		{
			if (row.HasValue && row.Value.Width > 0)
			{
				num2++;
				if ((double)row.Value.Width / num > 0.8)
				{
					num3++;
				}
				else
				{
					list.Add((Center(row.Value, area), Skew(row.Value, area)));
				}
			}
		}
		bool flag = num3 * 2 > num2;
		double? num4 = (flag ? ((double?)null) : Boundary(list));
		for (int i = 0; i < rows.Count; i++)
		{
			PixelRect? pixelRect = rows[i];
			if (!pixelRect.HasValue || pixelRect.Value.Width <= 0)
			{
				array[i] = "unknown";
				continue;
			}
			PixelRect value = pixelRect.Value;
			double num5 = Center(value, area);
			if (flag)
			{
				array[i] = ((num5 >= outgoingThreshold) ? "me" : ((num5 <= incomingThreshold) ? "them" : "unknown"));
				continue;
			}
			double num6 = Skew(value, area);
			string text = ((num6 > 0.1) ? "me" : ((num6 < -0.1) ? "them" : "unknown"));
			if ((double)value.Width / num > 0.8 || !num4.HasValue)
			{
				array[i] = text;
				continue;
			}
			double value2 = num4.Value;
			string text2 = ((num5 > value2 + 0.02) ? "me" : ((num5 < value2 - 0.02) ? "them" : "unknown"));
			if (text != "unknown")
			{
				array[i] = ((text2 == "unknown" || text2 == text) ? text : "unknown");
			}
			else
			{
				array[i] = ((Math.Abs(num5 - value2) >= 0.1) ? text2 : "unknown");
			}
		}
		return array;
	}

	private static double Center(PixelRect rect, PixelRect area)
	{
		return ((double)(rect.Left + rect.Right) / 2.0 - (double)area.Left) / (double)area.Width;
	}

	private static double Skew(PixelRect rect, PixelRect area)
	{
		return ((double)(rect.Left - area.Left) - (double)(area.Right - rect.Right)) / (double)area.Width;
	}

	internal static double? Boundary(IReadOnlyList<(double Center, double Skew)> rows)
	{
		if (rows.Count < 2)
		{
			return null;
		}
		double num = rows.Min(((double Center, double Skew) r) => r.Center);
		double num2 = rows.Max(((double Center, double Skew) r) => r.Center);
		if (num2 - num < 0.15)
		{
			return null;
		}
		(double, double)[] array = Array.Empty<(double, double)>();
		(double, double)[] array2 = Array.Empty<(double, double)>();
		for (int num3 = 0; num3 < 10; num3++)
		{
			double mid = (num + num2) / 2.0;
			array = (from r in rows
				where r.Center <= mid
				select (Center: r.Center, Skew: r.Skew)).ToArray();
			array2 = (from r in rows
				where r.Center > mid
				select (Center: r.Center, Skew: r.Skew)).ToArray();
			if (array.Length == 0 || array2.Length == 0)
			{
				return null;
			}
			num = array.Average(((double, double) r) => r.Item1);
			num2 = array2.Average(((double, double) r) => r.Item1);
		}
		if (num2 - num < 0.15 || !(array.Average(((double, double) r) => r.Item2) < 0.0) || !(array2.Average(((double, double) r) => r.Item2) > 0.0))
		{
			return null;
		}
		return (num + num2) / 2.0;
	}
}
