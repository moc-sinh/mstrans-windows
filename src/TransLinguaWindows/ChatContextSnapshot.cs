using System;
using System.Collections.Generic;

namespace TransLinguaWindows;

public sealed record ChatContextSnapshot(IReadOnlyList<ChatContextMessage> Messages, string Source, string Confidence, bool SpeakerReliable, IReadOnlyList<TranslationMemoryEntry>? Memory = null)
{
	public static ChatContextSnapshot Empty { get; } = new ChatContextSnapshot(Array.Empty<ChatContextMessage>(), "none", "none", SpeakerReliable: false);

	public bool HasUsableContext
	{
		get
		{
			if (Messages.Count > 0)
			{
				return ChatContextConfidence.IsUsable(Confidence);
			}
			return false;
		}
	}
}
