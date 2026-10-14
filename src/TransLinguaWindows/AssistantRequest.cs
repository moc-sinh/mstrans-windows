namespace TransLinguaWindows;

public sealed record AssistantRequest(string Action, string Text, string SourceLanguage, string TargetLanguage, string ReplyLanguage, string Tone, ChatContextSnapshot? Context = null, string Direction = "unknown");
