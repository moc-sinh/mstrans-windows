using System;
using System.Text;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

public static class PretranslatePolicy
{
	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled);

	private static readonly Regex OnlyUrl = new Regex("^(https?://|www\\.)\\S+$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string NormalizeForMatch(string? text)
	{
		string input = (text ?? "").Replace("\u200b", "").Replace("\u200c", "").Replace("\u200d", "")
			.Replace("\ufeff", "");
		return Spaces.Replace(input, " ").Trim().Normalize(NormalizationForm.FormC)
			.ToLowerInvariant();
	}

	public static bool ShouldTranslate(string? text)
	{
		string text2 = (text ?? "").Trim();
		if (text2.Length < 2 || text2.Length > 1500 || OnlyUrl.IsMatch(text2))
		{
			return false;
		}
		int num = 0;
		string text3 = text2;
		for (int i = 0; i < text3.Length; i++)
		{
			if (char.IsLetter(text3[i]))
			{
				num++;
				if (num >= 2)
				{
					return true;
				}
			}
		}
		return false;
	}

	public static bool LooksLikeLanguage(string? text, string target)
	{
		string text2 = (text ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant();
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = 0;
		int num8 = 0;
		string text3 = text2;
		foreach (char c in text3)
		{
			if (!char.IsLetter(c))
			{
				continue;
			}
			num++;
			switch (c)
			{
			case 'ă':
			case 'đ':
			case 'ơ':
			case 'ư':
			case 'ạ':
			case 'Ả':
			case 'ả':
			case 'Ấ':
			case 'ấ':
			case 'Ầ':
			case 'ầ':
			case 'Ẩ':
			case 'ẩ':
			case 'Ẫ':
			case 'ẫ':
			case 'Ậ':
			case 'ậ':
			case 'Ắ':
			case 'ắ':
			case 'Ằ':
			case 'ằ':
			case 'Ẳ':
			case 'ẳ':
			case 'Ẵ':
			case 'ẵ':
			case 'Ặ':
			case 'ặ':
			case 'Ẹ':
			case 'ẹ':
			case 'Ẻ':
			case 'ẻ':
			case 'Ẽ':
			case 'ẽ':
			case 'Ế':
			case 'ế':
			case 'Ề':
			case 'ề':
			case 'Ể':
			case 'ể':
			case 'Ễ':
			case 'ễ':
			case 'Ệ':
			case 'ệ':
			case 'Ỉ':
			case 'ỉ':
			case 'Ị':
			case 'ị':
			case 'Ọ':
			case 'ọ':
			case 'Ỏ':
			case 'ỏ':
			case 'Ố':
			case 'ố':
			case 'Ồ':
			case 'ồ':
			case 'Ổ':
			case 'ổ':
			case 'Ỗ':
			case 'ỗ':
			case 'Ộ':
			case 'ộ':
			case 'Ớ':
			case 'ớ':
			case 'Ờ':
			case 'ờ':
			case 'Ở':
			case 'ở':
			case 'Ỡ':
			case 'ỡ':
			case 'Ợ':
			case 'ợ':
			case 'Ụ':
			case 'ụ':
			case 'Ủ':
			case 'ủ':
			case 'Ứ':
			case 'ứ':
			case 'Ừ':
			case 'ừ':
			case 'Ử':
			case 'ử':
			case 'Ữ':
			case 'ữ':
			case 'Ự':
			case 'ự':
			case 'Ỳ':
			case 'ỳ':
			case 'Ỵ':
			case 'ỵ':
			case 'Ỷ':
			case 'ỷ':
			case 'Ỹ':
			case 'ỹ':
				num2++;
				continue;
			}
			if (c >= '가' && c <= '힣')
			{
				num3++;
			}
			else if ((c >= 'ぁ' && c <= 'ゟ') || (c >= '゠' && c <= 'ヿ'))
			{
				num4++;
			}
			else if (c >= '一' && c <= '鿿')
			{
				num5++;
			}
			else if (c >= '\u0e00' && c <= '\u0e7f')
			{
				num6++;
			}
			else if (c >= 'Ѐ' && c <= 'ӿ')
			{
				num7++;
			}
			else if (c >= 'a' && c <= 'z')
			{
				num8++;
			}
		}
		if (num == 0)
		{
			return false;
		}
		switch (target)
		{
		case "vi":
			if (num2 >= 1)
			{
				if (num2 < 2)
				{
					return num <= 30;
				}
				return true;
			}
			return false;
		case "ko":
			return num3 * 2 >= num;
		case "ja":
			if (num4 > 0)
			{
				return (num4 + num5) * 2 >= num;
			}
			return false;
		case "zh-Hans":
		case "zh-Hant":
			if (num4 == 0)
			{
				return num5 * 2 >= num;
			}
			return false;
		case "th":
			return num6 * 2 >= num;
		case "ru":
		case "uk":
		case "bg":
		case "sr":
			return num7 * 2 >= num;
		default:
			return false;
		}
	}

	public static bool IsMatch(string? pretranslated, string? selection)
	{
		string text = NormalizeForMatch(pretranslated);
		string text2 = NormalizeForMatch(selection);
		if (text.Length == 0 || text2.Length == 0)
		{
			return false;
		}
		if (text == text2)
		{
			return true;
		}
		string text3 = ((text.Length >= text2.Length) ? text : text2);
		string text4 = ((text.Length >= text2.Length) ? text2 : text);
		if (text4.Length >= 4 && text4.Length * 5 >= text3.Length * 4)
		{
			return text3.Contains(text4, StringComparison.Ordinal);
		}
		return false;
	}

	public static string SettingsKey(string sourceLanguage, string targetLanguage, string tone, string? glossary)
	{
		return string.Join("\u001f", sourceLanguage ?? "", targetLanguage ?? "", tone ?? "", (glossary ?? "").Trim());
	}
}
