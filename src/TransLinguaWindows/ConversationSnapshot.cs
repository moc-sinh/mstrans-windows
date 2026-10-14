using System.Collections.Generic;

namespace TransLinguaWindows;

public sealed record ConversationSnapshot(IReadOnlyList<string> Lines, string Source, float Confidence);
