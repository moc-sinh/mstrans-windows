namespace TransLinguaWindows;

public static class ChatContextConfidence
{
	public const string None = "none";

	public const string Low = "low";

	public const string Medium = "medium";

	public const string High = "high";

	public static bool IsUsable(string? value)
	{
		if (value == "medium" || value == "high")
		{
			return true;
		}
		return false;
	}
}
