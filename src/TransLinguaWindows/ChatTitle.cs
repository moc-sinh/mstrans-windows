using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

public static class ChatTitle
{
	public const int MaxLength = 80;

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled);

	private static readonly Regex StatusText = new Regex("^(đang hoạt động|vừa (mới )?truy cập|truy cập .*trước|hoạt động .*trước|vừa hoạt động.*|online|offline|active now|active .* ago|last seen.*|typing.*|đang soạn.*|đang nhập.*|is typing.*|click here.*|tap here.*|nhấn vào đây.*|bấm vào đây.*|nhấp vào đây.*|\\d+ thành viên|\\d+ members?|\\d+ participants?|you|bạn|me|tôi|tìm kiếm.*|search.*|cuộc gọi.*|call.*|video call|gọi video|thông tin.*|info.*|menu|more options|tùy chọn.*|tuỳ chọn.*|đã xem|seen|\\d{1,2}[:h]\\d{2}( ?[ap]m)?|hôm nay|hôm qua|today|yesterday)$", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static string Clean(string? text)
	{
		string text2 = Spaces.Replace(text ?? "", " ").Trim();
		if (text2.Length > 80)
		{
			return "";
		}
		return text2;
	}

	public static bool IsLikelyTitle(string? text)
	{
		string text2 = Clean(text);
		if (text2.Length == 0 || StatusText.IsMatch(text2))
		{
			return false;
		}
		switch (text2.ToLowerInvariant())
		{
		case "zalo":
		case "whatsapp":
		case "zalo pc":
		case "whatsapp desktop":
			return false;
		default:
		{
			string text3 = text2;
			for (int i = 0; i < text3.Length; i++)
			{
				if (char.IsLetter(text3[i]))
				{
					return true;
				}
			}
			return false;
		}
		}
	}

	public static string Normalize(string? title)
	{
		return Clean(title).Normalize(NormalizationForm.FormC).ToLower(CultureInfo.InvariantCulture);
	}

	public static string ContactKey(string appId, string? title)
	{
		string text = Normalize(title);
		if (text.Length == 0)
		{
			return "";
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("mstrans-contact-v1|" + (appId ?? "").ToLowerInvariant() + "|" + text)), 0, 12).ToLowerInvariant();
	}
}
