using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace TransLinguaWindows;

// 1.11.0 dropped the settings of removed features (Smart Translate, conversation window, gateway, contact memory,
// pre-translation, meaning check, economy mode, extra chat apps) and the switches that were always on. Older
// settings files still load: unknown properties are ignored.
public sealed class AppSettings
{
	public int SchemaVersion { get; set; }

	public string ProtectedOpenAiKey { get; set; } = "";

	public string ReadTarget { get; set; } = "vi";

	public string WriteTarget { get; set; } = "en";

	public string SourceLanguage { get; set; } = "auto";

	public string? ReadSourceLanguage { get; set; }

	public string WriteSourceLanguage { get; set; } = "auto";

	public string Tone { get; set; } = "natural";

	public ShortcutBinding ReadShortcut { get; set; } = ShortcutBinding.ReadDefault();

	public ShortcutBinding WriteShortcut { get; set; } = ShortcutBinding.WriteDefault();

	public bool FastReplaceOutgoing { get; set; }

	public bool SelectionButtonEnabled { get; set; } = true;

	public bool AutoCopyQuickResult { get; set; } = true;

	public bool ContextEnabled { get; set; } = true;

	public int ContextMessageLimit { get; set; } = 12;

	public int ContextMaxCharacters { get; set; } = 4000;

	public bool BackgroundContextEnabled { get; set; } = true;

	public bool NumberCheckEnabled { get; set; } = true;

	public bool DraftTranslateEnabled { get; set; } = true;

	public bool TradeTermsEnabled { get; set; } = true;

	public string GlossaryText { get; set; } = "";

	public bool CompactMode { get; set; } = true;

	public double CompactWidth { get; set; } = 470.0;

	public double CompactHeight { get; set; } = 680.0;

	public double? Left { get; set; }

	public double? Top { get; set; }

	public double Width { get; set; } = 575.0;

	public double Height { get; set; } = 720.0;

	[JsonIgnore]
	public string OpenAiKey => TransLinguaWindows.SecretProtector.Unprotect(ProtectedOpenAiKey);

	[JsonIgnore]
	public bool IsConfigured => !string.IsNullOrWhiteSpace(OpenAiKey);

	public AppSettings Clone()
	{
		return new AppSettings
		{
			SchemaVersion = SchemaVersion,
			ProtectedOpenAiKey = ProtectedOpenAiKey,
			ReadTarget = ReadTarget,
			WriteTarget = WriteTarget,
			SourceLanguage = SourceLanguage,
			ReadSourceLanguage = ReadSourceLanguage,
			WriteSourceLanguage = WriteSourceLanguage,
			Tone = Tone,
			ReadShortcut = (ReadShortcut ?? ShortcutBinding.ReadDefault()).Clone(),
			WriteShortcut = (WriteShortcut ?? ShortcutBinding.WriteDefault()).Clone(),
			FastReplaceOutgoing = FastReplaceOutgoing,
			SelectionButtonEnabled = SelectionButtonEnabled,
			AutoCopyQuickResult = AutoCopyQuickResult,
			ContextEnabled = ContextEnabled,
			ContextMessageLimit = ContextMessageLimit,
			ContextMaxCharacters = ContextMaxCharacters,
			BackgroundContextEnabled = BackgroundContextEnabled,
			NumberCheckEnabled = NumberCheckEnabled,
			DraftTranslateEnabled = DraftTranslateEnabled,
			TradeTermsEnabled = TradeTermsEnabled,
			GlossaryText = GlossaryText,
			CompactMode = CompactMode,
			CompactWidth = CompactWidth,
			CompactHeight = CompactHeight,
			Left = Left,
			Top = Top,
			Width = Width,
			Height = Height
		};
	}

	public void Normalize()
	{
		if (SchemaVersion <= 4)
		{
			SchemaVersion = 4;
		}
		ProtectedOpenAiKey ??= "";
		ReadShortcut ??= ShortcutBinding.ReadDefault();
		WriteShortcut ??= ShortcutBinding.WriteDefault();
		ReadTarget = (LanguageCatalog.All.Any((Language x) => x.Code == ReadTarget) ? ReadTarget : "vi");
		WriteTarget = (LanguageCatalog.All.Any((Language x) => x.Code == WriteTarget) ? WriteTarget : "en");
		ReadSourceLanguage ??= SourceLanguage;
		ReadSourceLanguage = LanguageCatalog.Find(ReadSourceLanguage ?? "auto").Code;
		WriteSourceLanguage = LanguageCatalog.Find(WriteSourceLanguage ?? "auto").Code;
		Tone = ((Tone == "casual" || Tone == "polite") ? Tone : "natural");
		ContextMessageLimit = Math.Clamp(ContextMessageLimit, 0, 60);
		ContextMaxCharacters = Math.Clamp(ContextMaxCharacters, 400, 20000);
		GlossaryText ??= "";
		if (GlossaryText.Length > 6000)
		{
			GlossaryText = GlossaryText.Substring(0, 6000);
		}
		CompactWidth = (double.IsFinite(CompactWidth) ? Math.Clamp(CompactWidth, 450.0, 850.0) : 470.0);
		CompactHeight = (double.IsFinite(CompactHeight) ? Math.Clamp(CompactHeight, 500.0, 1100.0) : 680.0);
		if (Left.HasValue && !double.IsFinite(Left.GetValueOrDefault()))
		{
			Left = null;
		}
		if (Top.HasValue && !double.IsFinite(Top.GetValueOrDefault()))
		{
			Top = null;
		}
		Width = (double.IsFinite(Width) ? Math.Clamp(Width, 510.0, 1200.0) : 575.0);
		Height = (double.IsFinite(Height) ? Math.Clamp(Height, 560.0, 1200.0) : 720.0);
	}
}
