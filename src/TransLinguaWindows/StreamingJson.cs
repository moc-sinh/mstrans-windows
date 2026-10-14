using System.Text;

namespace TransLinguaWindows;

public static class StreamingJson
{
	public static string? TryReadStringProperty(string json, string property)
	{
		if (string.IsNullOrEmpty(json))
		{
			return null;
		}
		int i = 0;
		SkipWhitespace(json, ref i);
		if (i >= json.Length || json[i] != '{')
		{
			return null;
		}
		i++;
		while (true)
		{
			SkipWhitespace(json, ref i);
			if (i >= json.Length)
			{
				return null;
			}
			if (json[i] == ',')
			{
				i++;
				continue;
			}
			if (json[i] == '}')
			{
				return null;
			}
			if (json[i] != '"')
			{
				return null;
			}
			bool complete;
			string text = ReadString(json, ref i, out complete);
			if (text == null || !complete)
			{
				return null;
			}
			SkipWhitespace(json, ref i);
			if (i >= json.Length || json[i] != ':')
			{
				return null;
			}
			i++;
			SkipWhitespace(json, ref i);
			if (i >= json.Length)
			{
				return null;
			}
			if (text == property)
			{
				if (json[i] != '"')
				{
					return null;
				}
				bool complete2;
				return ReadString(json, ref i, out complete2);
			}
			if (!SkipValue(json, ref i))
			{
				break;
			}
		}
		return null;
	}

	private static void SkipWhitespace(string json, ref int i)
	{
		while (i < json.Length && (json[i] == ' ' || json[i] == '\t' || json[i] == '\r' || json[i] == '\n'))
		{
			i++;
		}
	}

	private static string? ReadString(string json, ref int i, out bool complete)
	{
		complete = false;
		if (i >= json.Length || json[i] != '"')
		{
			return null;
		}
		i++;
		StringBuilder stringBuilder = new StringBuilder();
		while (i < json.Length)
		{
			char c = json[i];
			switch (c)
			{
			case '"':
				i++;
				complete = true;
				return stringBuilder.ToString();
			default:
				stringBuilder.Append(c);
				i++;
				continue;
			case '\\':
				break;
			}
			if (i + 1 >= json.Length)
			{
				break;
			}
			switch (json[i + 1])
			{
			case '"':
				stringBuilder.Append('"');
				i += 2;
				continue;
			case '\\':
				stringBuilder.Append('\\');
				i += 2;
				continue;
			case '/':
				stringBuilder.Append('/');
				i += 2;
				continue;
			case 'b':
				stringBuilder.Append('\b');
				i += 2;
				continue;
			case 'f':
				stringBuilder.Append('\f');
				i += 2;
				continue;
			case 'n':
				stringBuilder.Append('\n');
				i += 2;
				continue;
			case 'r':
				stringBuilder.Append('\r');
				i += 2;
				continue;
			case 't':
				stringBuilder.Append('\t');
				i += 2;
				continue;
			case 'u':
			{
				if (i + 6 <= json.Length && TryHex(json, i + 2, out var value))
				{
					stringBuilder.Append((char)value);
					i += 6;
					continue;
				}
				break;
			}
			}
			break;
		}
		if (stringBuilder.Length > 0 && char.IsHighSurrogate(stringBuilder[stringBuilder.Length - 1]))
		{
			stringBuilder.Length--;
		}
		return stringBuilder.ToString();
	}

	private static bool TryHex(string json, int start, out int value)
	{
		value = 0;
		for (int i = start; i < start + 4; i++)
		{
			int num;
			switch (json[i])
			{
			case '0':
			case '1':
			case '2':
			case '3':
			case '4':
			case '5':
			case '6':
			case '7':
			case '8':
			case '9':
				num = json[i] - 48;
				break;
			case 'a':
			case 'b':
			case 'c':
			case 'd':
			case 'e':
			case 'f':
				num = json[i] - 97 + 10;
				break;
			case 'A':
			case 'B':
			case 'C':
			case 'D':
			case 'E':
			case 'F':
				num = json[i] - 65 + 10;
				break;
			default:
				num = -1;
				break;
			}
			int num2 = num;
			if (num2 < 0)
			{
				return false;
			}
			value = value * 16 + num2;
		}
		return true;
	}

	private static bool SkipValue(string json, ref int i)
	{
		if (i >= json.Length)
		{
			return false;
		}
		switch (json[i])
		{
		case '"':
		{
			ReadString(json, ref i, out var complete2);
			return complete2;
		}
		case '[':
		case '{':
		{
			int num = 0;
			while (i < json.Length)
			{
				switch (json[i])
				{
				case '"':
				{
					ReadString(json, ref i, out var complete);
					if (complete)
					{
						continue;
					}
					return false;
				}
				case '[':
				case '{':
					num++;
					break;
				case ']':
				case '}':
					num--;
					if (num == 0)
					{
						i++;
						return true;
					}
					break;
				}
				i++;
			}
			return false;
		}
		}
		while (i < json.Length && json[i] != ',' && json[i] != '}')
		{
			i++;
		}
		return i < json.Length;
	}
}
