using System.Collections.Generic;

namespace TransLinguaWindows;

public sealed record AssistantResult(string Result, string DetectedLanguage, IReadOnlyList<string> Suggestions);
