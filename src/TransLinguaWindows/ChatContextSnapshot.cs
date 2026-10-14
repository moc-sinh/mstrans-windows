using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace TransLinguaWindows;

public sealed record ChatContextSnapshot(IReadOnlyList<ChatContextMessage> Messages, string Source, string Confidence, bool SpeakerReliable, IReadOnlyList<TranslationMemoryEntry>? Memory = null, ContactProfile? Profile = null)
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

	[CompilerGenerated]
	private ChatContextSnapshot(ChatContextSnapshot original)
	{
		Messages = original.Messages;
		Source = original.Source;
		Confidence = original.Confidence;
		SpeakerReliable = original.SpeakerReliable;
		Memory = original.Memory;
		Profile = original.Profile;
	}
}
