using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

public static class MeaningCheck
{
	// A number after a Latin letter is a code (CRSU6124767, A4), not an amount; after a Chinese character it is an
	// amount (订500台). Chinese units sit right against the next character, so they need no word boundary.
	private static readonly Regex Number = new Regex("(?<![A-Za-z\\u00C0-\\u024F\\u1E00-\\u1EFF\\d.,])(\\d{1,3}(?:[.,\\u00a0 ]\\d{3})+(?![\\d])|\\d+(?:[.,]\\d+)?)(?:\\s*(?:(k|nghìn|ngàn|thousand|tr|triệu|củ|million|tỷ|tỉ|billion|bn)\\b|(万|萬|亿|億|千(?![克米瓦]))))?", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex Thousands = new Regex("^\\d{1,3}(?:[.,\\u00a0 ]\\d{3})+$", RegexOptions.Compiled);

	// annotations: false drops a number right after "(", which a translation adds to explain a unit: 20 cân (10 kg).
	internal static IReadOnlyList<(decimal Value, string Text)> Numbers(string? text, bool annotations = true)
	{
		List<(decimal, string)> list = new List<(decimal, string)>();
		foreach (Match item in Number.Matches(text ?? ""))
		{
			if (!annotations && item.Index > 0 && text![item.Index - 1] == '(')
			{
				continue;
			}
			string value = item.Groups[1].Value;
			decimal result;
			if (Thousands.IsMatch(value))
			{
				if (!decimal.TryParse(new string(value.Where(char.IsDigit).ToArray()), NumberStyles.None, CultureInfo.InvariantCulture, out result))
				{
					continue;
				}
			}
			else if (!decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result))
			{
				continue;
			}
			string text2 = (item.Groups[2].Success ? item.Groups[2].Value : item.Groups[3].Value).ToLowerInvariant();
			decimal num;
			switch (text2)
			{
			case "千":
				num = 1000m;
				break;
			case "万":
			case "萬":
				num = 10000m;
				break;
			case "亿":
			case "億":
				num = 100000000m;
				break;
			case "nghìn":
			case "k":
			case "ngàn":
			case "thousand":
				num = 1000m;
				break;
			case "triệu":
			case "củ":
			case "tr":
			case "million":
				num = 1000000m;
				break;
			case "tỉ":
			case "tỷ":
			case "bn":
			case "billion":
				num = 1000000000m;
				break;
			default:
				num = 1m;
				break;
			}
			decimal num2 = result * num;
			if (num2 > 10m || text2.Length > 0)
			{
				list.Add((num2, item.Value.Trim()));
			}
		}
		return list;
	}

	public static NumberDiff Compare(string? source, string? translation)
	{
		List<(decimal, string)> list = Numbers(translation, annotations: false).ToList();
		List<string> list2 = new List<string>();
		foreach (var item in Numbers(source))
		{
			int num = list.FindIndex(((decimal Value, string Text) x) => x.Value == item.Value);
			if (num >= 0)
			{
				list.RemoveAt(num);
			}
			else
			{
				list2.Add(item.Text);
			}
		}
		return new NumberDiff(list2.Distinct().Take(5).ToArray(), list.Select<(decimal, string), string>(((decimal Value, string Text) x) => x.Text).Distinct().Take(5)
			.ToArray());
	}

	public static string? Warning(string? source, string? translation)
	{
		NumberDiff numberDiff = Compare(source, translation);
		if (numberDiff.IsEmpty)
		{
			return null;
		}
		List<string> list = new List<string>();
		if (numberDiff.Missing.Count > 0)
		{
			list.Add("tin gốc có " + string.Join(", ", numberDiff.Missing) + " nhưng bản dịch không có");
		}
		if (numberDiff.Extra.Count > 0)
		{
			list.Add("bản dịch có thêm " + string.Join(", ", numberDiff.Extra));
		}
		return "⚠ Kiểm tra lại số: " + string.Join("; ", list) + ".";
	}
}
