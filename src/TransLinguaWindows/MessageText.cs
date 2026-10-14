using System.Linq;
using System.Text;

namespace TransLinguaWindows;

public static class MessageText
{
	public static int Count(string text)
	{
		return text.EnumerateRunes().Count();
	}

	public static string Limit(string text, int maximum = 4000)
	{
		if (Count(text) <= maximum)
		{
			return text;
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (Rune item in text.EnumerateRunes().Take(maximum))
		{
			stringBuilder.Append(item.ToString());
		}
		return stringBuilder.ToString();
	}
}
