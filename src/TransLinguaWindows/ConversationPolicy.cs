using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

public static class ConversationPolicy
{
	private static readonly Regex Metadata = new Regex("^(?:(?:[01]?\\d|2[0-3]):[0-5]\\d(?:\\s+(?:Hôm nay|Hôm qua|Hôm trước|Today|Yesterday))?|[^\\s\\\\/:*?\"<>|]+\\.(?:pdf|docx?|xlsx?|pptx?|png|jpe?g|zip|rar|aac|ogg|mp[34])|\\d+(?:[.,]\\d+)?\\s*(?:KB|MB|GB)(?:\\s*Đã có trên zCloud\\.?)?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50.0));

	public const int MaxLines = 80;

	public const int MaxCharacters = 10000;

	public static bool IsDisplayMetadata(string text)
	{
		return Metadata.IsMatch(text.Trim());
	}

	public static bool Contains(PixelRect area, PixelRect line)
	{
		if (line.Width > 0 && line.Height > 0 && line.Left >= area.Left && line.Top >= area.Top && line.Right <= area.Right)
		{
			return line.Bottom <= area.Bottom;
		}
		return false;
	}

	public static void Validate(IReadOnlyList<string> lines)
	{
		if (lines.Count == 0)
		{
			throw new InvalidOperationException("Không đọc được chữ trong vùng đã chọn. Chọn vùng nhỏ hơn hoặc phóng to chữ trong app chat.");
		}
		if (lines.Count > 80 || ((IEnumerable<string>)lines).Sum((Func<string, int>)MessageText.Count) > 10000 || lines.Any(string.IsNullOrWhiteSpace))
		{
			throw new InvalidOperationException("Vùng chat quá dài (tối đa 80 đoạn / 10.000 ký tự). Chọn vùng nhỏ hơn; MSTrans không cắt mất tin âm thầm.");
		}
	}

	public static IReadOnlyList<string> ParseTranslations(JsonElement root, int expected)
	{
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("translations", out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != expected)
		{
			throw new InvalidOperationException("AI trả thiếu hoặc thừa đoạn dịch. Hãy thử lại; bản gốc vẫn được giữ.");
		}
		List<string> list = new List<string>();
		foreach (JsonElement item in value.EnumerateArray())
		{
			if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var value2) || value2.ValueKind != JsonValueKind.Number || !value2.TryGetInt32(out var value3) || value3 != list.Count || !item.TryGetProperty("text", out var value4) || value4.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value4.GetString()) || MessageText.Count(value4.GetString()) > 10000)
			{
				throw new InvalidOperationException("AI trả thứ tự hoặc nội dung không hợp lệ. Hãy thử lại.");
			}
			list.Add(value4.GetString());
		}
		if (((IEnumerable<string>)list).Sum((Func<string, int>)MessageText.Count) > 30000)
		{
			throw new InvalidOperationException("Kết quả quá dài. Chọn vùng nhỏ hơn.");
		}
		return list;
	}
}
