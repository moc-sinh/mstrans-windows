namespace TransLinguaWindows;

public enum QuickInsertResult
{
	Replaced,
	FocusChanged,
	TextChanged,
	Unsupported,
	ClipboardBusy,
	ClipboardChanged,
	Failed,
	// The translation does not carry the draft's @mention over unchanged, so replacing would lose the tag.
	MentionChanged,
	// Text was replaced but the box does not read back as the translation.
	ReplacedUnverified
}
