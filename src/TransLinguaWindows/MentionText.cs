using System.Globalization;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

// An @mention in a Zalo or WhatsApp draft is a tag, not text: pasting the same characters back gives plain text and
// the tag is gone. So the chat box is edited around the mentions instead of being replaced: Kept stays in the box as
// it is, Head (before it) becomes NewHead and Tail (after it) becomes NewTail. Kept is where the draft and the
// translation agree from the first mention on, which works because the prompt asks the model to copy mentions
// exactly. Mentions after Kept with other words in between cannot be kept that way; they are counted in Lost.
public static class MentionText
{
	public sealed record Plan(string Head, string NewHead, string Kept, string Tail, string NewTail, int Lost);

	// "@" at the start or after a space or punctuation, followed by a letter or digit; e-mail addresses do not match.
	private static readonly Regex Anchor = new Regex("(?<![\\p{L}\\p{M}\\p{N}_.@])@(?=[\\p{L}\\p{N}_])", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool HasMention(string text)
	{
		return Anchor.IsMatch(text);
	}

	// Null when the draft has no mention, or when the translation does not carry the first one over unchanged.
	public static Plan? PlanFor(string draft, string translation)
	{
		MatchCollection anchors = Anchor.Matches(draft);
		if (anchors.Count == 0)
		{
			return null;
		}
		int start = anchors[0].Index;
		int at = -1;
		int length = 0;
		foreach (Match match in Anchor.Matches(translation))
		{
			int run = 0;
			while (start + run < draft.Length && match.Index + run < translation.Length && draft[start + run] == translation[match.Index + run])
			{
				run++;
			}
			if (run > length)
			{
				at = match.Index;
				length = run;
			}
		}
		// End Kept after a space or punctuation, never inside a word that goes on differently in either text.
		while (length > 0 && IsWord(draft[start + length - 1]) && (IsWordAt(draft, start + length) || IsWordAt(translation, at + length)))
		{
			length--;
		}
		if (length < 2)
		{
			return null;
		}
		int lost = 0;
		foreach (Match match in anchors)
		{
			if (match.Index >= start + length)
			{
				lost++;
			}
		}
		return new Plan(draft.Substring(0, start), translation.Substring(0, at), draft.Substring(start, length), draft.Substring(start + length), translation.Substring(at + length), lost);
	}

	// Caret stops for the arrow keys: one per user-perceived character (Vietnamese letters with combining marks and
	// emoji sequences included), one per line break.
	public static int CaretStops(string text)
	{
		return new StringInfo(text.Replace("\r\n", "\n")).LengthInTextElements;
	}

	// What a chat box copies back is compared after this: line breaks, no-break spaces and zero-width spaces vary.
	public static string Plain(string text)
	{
		return text.Replace("\r\n", "\n").Replace('\r', '\n').Replace(' ', ' ').Replace("​", "");
	}

	internal static bool SelfTest()
	{
		Plan? lead = PlanFor("@Olga Kashparova Tôi muốn dịch", "@Olga Kashparova I want to translate");
		Plan? middle = PlanFor("Chào @Olga, em gửi hóa đơn", "Hi @Olga, I'm sending the invoice");
		Plan? comma = PlanFor("@Olga Kashparova ok chị", "@Olga Kashparova, okay");
		Plan? two = PlanFor("@Olga @Elena xin chào", "@Olga @Elena hello");
		Plan? spread = PlanFor("@Olga chào chị, @Elena cảm ơn", "@Olga hi, @Elena thanks");
		return lead == new Plan("", "", "@Olga Kashparova ", "Tôi muốn dịch", "I want to translate", 0)
			&& middle == new Plan("Chào ", "Hi ", "@Olga, ", "em gửi hóa đơn", "I'm sending the invoice", 0)
			&& comma == new Plan("", "", "@Olga Kashparova", " ok chị", ", okay", 0)
			&& two == new Plan("", "", "@Olga @Elena ", "xin chào", "hello", 0)
			&& spread?.Kept == "@Olga " && spread.Lost == 1
			&& PlanFor("@Olga Kashparova Tôi", "@Ольга I") == null
			&& PlanFor("@Olga Kashparova Tôi muốn", "@Olga Kashparova Tomorrow")?.Kept == "@Olga Kashparova "
			&& !HasMention("gửi a@b.com nhé") && HasMention("(@Olga)")
			&& CaretStops("Tiếng Việt") == 10 && CaretStops("ok 👍🏽\r\nmai") == 8 && CaretStops("á") == 1;
	}

	private static bool IsWordAt(string text, int index)
	{
		if (index >= 0 && index < text.Length)
		{
			return IsWord(text[index]);
		}
		return false;
	}

	private static bool IsWord(char c)
	{
		if (!char.IsLetterOrDigit(c) && c != '_')
		{
			return CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark;
		}
		return true;
	}
}
