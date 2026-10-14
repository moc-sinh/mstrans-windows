using System;
using System.Collections.Generic;
using System.Linq;

namespace TransLinguaWindows;

public static class ChatContextPolicy
{
	public const int DefaultMessageLimit = 5;

	public const int EconomyMessageLimit = 5;

	public const int EconomyMaxCharacters = 2000;

	public const int DefaultMaxCharacters = 2600;

	public static int EffectiveMessageLimit(AppSettings settings)
	{
		int num = Math.Clamp(settings.ContextMessageLimit, 1, 60);
		if (!settings.EconomyMode)
		{
			return num;
		}
		return Math.Min(num, 5);
	}

	public static int RequestMessageLimit(AppSettings settings)
	{
		if (!settings.EconomyMode)
		{
			return settings.ContextMessageLimit;
		}
		return Math.Min(settings.ContextMessageLimit, 5);
	}

	public static int EffectiveMaxCharacters(AppSettings settings)
	{
		int num = Math.Clamp(Math.Max(settings.ContextMaxCharacters, EffectiveMessageLimit(settings) * 240), 400, 20000);
		if (!settings.EconomyMode)
		{
			return num;
		}
		return Math.Min(num, 2000);
	}

	public static ChatContextSnapshot Normalize(ChatContextSnapshot? snapshot, int messageLimit, int maxCharacters = 2600)
	{
		if ((object)snapshot == null || !snapshot.HasUsableContext || messageLimit <= 0 || maxCharacters <= 0)
		{
			if ((object)snapshot != null)
			{
				return snapshot with
				{
					Messages = Array.Empty<ChatContextMessage>()
				};
			}
			return ChatContextSnapshot.Empty;
		}
		messageLimit = Math.Clamp(messageLimit, 1, 60);
		maxCharacters = Math.Clamp(maxCharacters, 400, 20000);
		List<ChatContextMessage> list = (from x in snapshot.Messages
			select new ChatContextMessage(NormalizeSpeaker(x.Speaker), CleanMessage(x.Text)) into x
			where x.Text.Length > 0
			select x).TakeLast(messageLimit).ToList();
		if (list.Count == 0)
		{
			return snapshot with
			{
				Messages = Array.Empty<ChatContextMessage>()
			};
		}
		List<ChatContextMessage> list2 = new List<ChatContextMessage>();
		int num = 0;
		for (int num2 = list.Count - 1; num2 >= 0; num2--)
		{
			ChatContextMessage chatContextMessage = list[num2];
			int num3 = maxCharacters - num;
			if (num3 <= 0)
			{
				break;
			}
			if (chatContextMessage.Text.Length > num3)
			{
				if (list2.Count <= 0)
				{
					string text = chatContextMessage.Text;
					int num4 = num3;
					int length = text.Length;
					int num5 = length - num4;
					string text2 = text.Substring(num5, length - num5);
					if (text2.Length > 0 && char.IsLowSurrogate(text2[0]))
					{
						string text3 = text2;
						text2 = text3.Substring(1, text3.Length - 1);
					}
					if (text2.Length > 0)
					{
						list2.Add(chatContextMessage with
						{
							Text = text2
						});
						num += text2.Length;
					}
				}
				break;
			}
			list2.Add(chatContextMessage);
			num += chatContextMessage.Text.Length;
		}
		list2.Reverse();
		return snapshot with
		{
			Messages = list2
		};
	}

	public static string NormalizeSpeaker(string? speaker)
	{
		return speaker switch
		{
			"me" => "me", 
			"them" => "them", 
			"system" => "system", 
			_ => "unknown", 
		};
	}

	public static string CleanMessage(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return "";
		}
		string[] value = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		return string.Join("\n", value).Trim();
	}
}
