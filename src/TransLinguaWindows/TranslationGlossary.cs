using System;
using System.Collections.Generic;

namespace TransLinguaWindows;

public static class TranslationGlossary
{
	public static IReadOnlyList<TranslationGlossaryEntry> Parse(string? text, int maxEntries = 80)
	{
		if (string.IsNullOrWhiteSpace(text) || maxEntries <= 0)
		{
			return Array.Empty<TranslationGlossaryEntry>();
		}
		List<TranslationGlossaryEntry> list = new List<TranslationGlossaryEntry>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] array = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
		foreach (string text2 in array)
		{
			if (list.Count >= maxEntries)
			{
				break;
			}
			string text3 = text2.Trim();
			if (text3.Length == 0 || text3.StartsWith('#'))
			{
				continue;
			}
			(string, string)? tuple = SplitMapping(text3);
			string text4;
			string text5;
			bool flag;
			if (!tuple.HasValue)
			{
				text4 = Clean(text3, 120);
				text5 = text4;
				flag = true;
			}
			else
			{
				text4 = Clean(tuple.Value.Item1, 120);
				text5 = Clean(tuple.Value.Item2, 200);
				flag = text5.Length == 0 || string.Equals(text4, text5, StringComparison.OrdinalIgnoreCase);
				if (flag)
				{
					text5 = text4;
				}
			}
			if (text4.Length != 0 && hashSet.Add(text4))
			{
				list.Add(new TranslationGlossaryEntry(text4, text5, flag));
			}
		}
		return list;
	}

	private static (string Source, string Target)? SplitMapping(string line)
	{
		string[] array = new string[3] { "=>", "→", "=" };
		foreach (string text in array)
		{
			int num = line.IndexOf(text, StringComparison.Ordinal);
			if (num > 0)
			{
				string item = line.Substring(0, num);
				int num2 = num + text.Length;
				return (item, line.Substring(num2, line.Length - num2));
			}
		}
		return null;
	}

	private static string Clean(string text, int max)
	{
		string text2 = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
		if (text2.Length <= max)
		{
			return text2;
		}
		return text2.Substring(0, max);
	}
}
