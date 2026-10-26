using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace TransLinguaWindows;

public sealed class AppSettings
{
	public int SchemaVersion { get; set; }

	public string ConnectionMode { get; set; } = "direct";

	public string GatewayUrl { get; set; } = "";

	public string ProtectedOpenAiKey { get; set; } = "";

	public string ProtectedGatewayToken { get; set; } = "";

	public string ReadTarget { get; set; } = "vi";

	public string WriteTarget { get; set; } = "en";

	public string SourceLanguage { get; set; } = "auto";

	public string? ReadSourceLanguage { get; set; }

	public string WriteSourceLanguage { get; set; } = "auto";

	public string Tone { get; set; } = "natural";

	public ShortcutBinding ReadShortcut { get; set; } = ShortcutBinding.ReadDefault();

	public ShortcutBinding WriteShortcut { get; set; } = ShortcutBinding.WriteDefault();

	public ShortcutBinding SmartShortcut { get; set; } = ShortcutBinding.SmartDefault();

	public bool SmartTranslateEnabled { get; set; } = true;

	public ShortcutBinding ConversationShortcut { get; set; } = ShortcutBinding.ConversationDefault();

	public bool ConversationTranslateEnabled { get; set; } = true;

	public bool FastReplaceOutgoing { get; set; }

	public bool AutoTranslateOnCapture { get; set; } = true;

	public string CaptureMode { get; set; } = "selection";

	public bool ChatToolbarEnabled { get; set; } = true;

	public bool QuickTranslateEnabled { get; set; } = true;

	public bool SelectionButtonEnabled { get; set; } = true;

	public bool AutoCopyQuickResult { get; set; } = true;

	public bool ContextEnabled { get; set; } = true;

	public int ContextMessageLimit { get; set; } = 12;

	public int ContextMaxCharacters { get; set; } = 4000;

	public bool BackgroundContextEnabled { get; set; } = true;

	public bool TranslationMemoryEnabled { get; set; } = true;

	public int ContextDefaultsRevision { get; set; }

	public bool StreamingEnabled { get; set; } = true;

	public bool ContactMemoryEnabled { get; set; }

	public List<string> PretranslateChats { get; set; } = new List<string>();

	public bool ResultCacheEnabled { get; set; } = true;

	public bool AdaptiveSpeakerEnabled { get; set; } = true;

	public bool NumberCheckEnabled { get; set; } = true;

	public bool MeaningCheckEnabled { get; set; } = true;

	public bool MeaningCheckAuto { get; set; }

	public bool ExtraChatAppsEnabled { get; set; }

	public bool EconomyMode { get; set; }

	public bool WhatsAppDeepReadEnabled { get; set; } = true;

	public bool QuickFastStartEnabled { get; set; } = true;

	public bool WhatsAppSelectionEnabled { get; set; } = true;

	public bool ZaloScreenContextEnabled { get; set; } = true;

	public bool PromptCacheLayoutEnabled { get; set; } = true;

	[JsonIgnore]
	public bool UseTranslationMemory
	{
		get
		{
			if (TranslationMemoryEnabled)
			{
				return !EconomyMode;
			}
			return false;
		}
	}

	[JsonIgnore]
	public bool UseContactMemory
	{
		get
		{
			if (ContactMemoryEnabled)
			{
				return !EconomyMode;
			}
			return false;
		}
	}

	[JsonIgnore]
	public bool UseMeaningCheckAuto
	{
		get
		{
			if (MeaningCheckAuto && MeaningCheckEnabled)
			{
				return !EconomyMode;
			}
			return false;
		}
	}

	public string GlossaryText { get; set; } = "";

	public bool CompactMode { get; set; } = true;

	public double CompactWidth { get; set; } = 470.0;

	public double CompactHeight { get; set; } = 680.0;

	public Dictionary<string, ToolbarPosition> ToolbarPositions { get; set; } = new Dictionary<string, ToolbarPosition>();

	public double? Left { get; set; }

	public double? Top { get; set; }

	public double Width { get; set; } = 575.0;

	public double Height { get; set; } = 720.0;

	[JsonIgnore]
	public string OpenAiKey => TransLinguaWindows.SecretProtector.Unprotect(ProtectedOpenAiKey);

	[JsonIgnore]
	public string GatewayToken => TransLinguaWindows.SecretProtector.Unprotect(ProtectedGatewayToken);

	[JsonIgnore]
	public bool IsConfigured
	{
		get
		{
			if (!(ConnectionMode == "direct"))
			{
				if (AssistantClient.TryGatewayAddress(GatewayUrl, out Uri _))
				{
					return !string.IsNullOrWhiteSpace(GatewayToken);
				}
				return false;
			}
			return !string.IsNullOrWhiteSpace(OpenAiKey);
		}
	}

	public AppSettings Clone()
	{
		return new AppSettings
		{
			SchemaVersion = SchemaVersion,
			ConnectionMode = ConnectionMode,
			GatewayUrl = GatewayUrl,
			ProtectedOpenAiKey = ProtectedOpenAiKey,
			ProtectedGatewayToken = ProtectedGatewayToken,
			ReadTarget = ReadTarget,
			WriteTarget = WriteTarget,
			SourceLanguage = SourceLanguage,
			ReadSourceLanguage = ReadSourceLanguage,
			WriteSourceLanguage = WriteSourceLanguage,
			Tone = Tone,
			ReadShortcut = (ReadShortcut ?? ShortcutBinding.ReadDefault()).Clone(),
			WriteShortcut = (WriteShortcut ?? ShortcutBinding.WriteDefault()).Clone(),
			SmartShortcut = (SmartShortcut ?? ShortcutBinding.SmartDefault()).Clone(),
			SmartTranslateEnabled = SmartTranslateEnabled,
			ConversationShortcut = (ConversationShortcut ?? ShortcutBinding.ConversationDefault()).Clone(),
			ConversationTranslateEnabled = ConversationTranslateEnabled,
			FastReplaceOutgoing = FastReplaceOutgoing,
			AutoTranslateOnCapture = AutoTranslateOnCapture,
			CaptureMode = CaptureMode,
			ChatToolbarEnabled = ChatToolbarEnabled,
			QuickTranslateEnabled = QuickTranslateEnabled,
			SelectionButtonEnabled = SelectionButtonEnabled,
			AutoCopyQuickResult = AutoCopyQuickResult,
			ContextEnabled = ContextEnabled,
			ContextMessageLimit = ContextMessageLimit,
			ContextMaxCharacters = ContextMaxCharacters,
			BackgroundContextEnabled = BackgroundContextEnabled,
			TranslationMemoryEnabled = TranslationMemoryEnabled,
			ContextDefaultsRevision = ContextDefaultsRevision,
			StreamingEnabled = StreamingEnabled,
			ContactMemoryEnabled = ContactMemoryEnabled,
			PretranslateChats = (PretranslateChats ?? new List<string>()).ToList(),
			ResultCacheEnabled = ResultCacheEnabled,
			AdaptiveSpeakerEnabled = AdaptiveSpeakerEnabled,
			NumberCheckEnabled = NumberCheckEnabled,
			MeaningCheckEnabled = MeaningCheckEnabled,
			MeaningCheckAuto = MeaningCheckAuto,
			ExtraChatAppsEnabled = ExtraChatAppsEnabled,
			EconomyMode = EconomyMode,
			WhatsAppDeepReadEnabled = WhatsAppDeepReadEnabled,
			QuickFastStartEnabled = QuickFastStartEnabled,
			WhatsAppSelectionEnabled = WhatsAppSelectionEnabled,
			ZaloScreenContextEnabled = ZaloScreenContextEnabled,
			PromptCacheLayoutEnabled = PromptCacheLayoutEnabled,
			GlossaryText = GlossaryText,
			CompactMode = CompactMode,
			CompactWidth = CompactWidth,
			CompactHeight = CompactHeight,
			ToolbarPositions = (ToolbarPositions ?? new Dictionary<string, ToolbarPosition>()).Where((KeyValuePair<string, ToolbarPosition> x) => x.Value != null).ToDictionary((KeyValuePair<string, ToolbarPosition> x) => x.Key, (KeyValuePair<string, ToolbarPosition> x) => x.Value.Clone()),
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
		ConnectionMode = ((ConnectionMode == "gateway") ? "gateway" : "direct");
		string text3;
		if (GatewayUrl == null)
		{
			string text = (GatewayUrl = "");
			text3 = text;
		}
		if (ProtectedOpenAiKey == null)
		{
			string text = (ProtectedOpenAiKey = "");
			text3 = text;
		}
		if (ProtectedGatewayToken == null)
		{
			string text = (ProtectedGatewayToken = "");
			text3 = text;
		}
		if (ReadShortcut == null)
		{
			ShortcutBinding shortcutBinding = (ReadShortcut = ShortcutBinding.ReadDefault());
		}
		if (WriteShortcut == null)
		{
			ShortcutBinding shortcutBinding = (WriteShortcut = ShortcutBinding.WriteDefault());
		}
		if (SmartShortcut == null)
		{
			ShortcutBinding shortcutBinding = (SmartShortcut = ShortcutBinding.SmartDefault());
		}
		if (ConversationShortcut == null)
		{
			ShortcutBinding shortcutBinding = (ConversationShortcut = ShortcutBinding.ConversationDefault());
		}
		ReadTarget = (LanguageCatalog.All.Any((Language x) => x.Code == ReadTarget) ? ReadTarget : "vi");
		WriteTarget = (LanguageCatalog.All.Any((Language x) => x.Code == WriteTarget) ? WriteTarget : "en");
		if (ReadSourceLanguage == null)
		{
			string text = (ReadSourceLanguage = SourceLanguage);
			text3 = text;
		}
		ReadSourceLanguage = LanguageCatalog.Find(ReadSourceLanguage ?? "auto").Code;
		WriteSourceLanguage = LanguageCatalog.Find(WriteSourceLanguage ?? "auto").Code;
		text3 = Tone;
		bool flag = ((text3 == "casual" || text3 == "polite") ? true : false);
		Tone = (flag ? Tone : "natural");
		CaptureMode = ((CaptureMode == "clipboard") ? "clipboard" : "selection");
		if (ContextDefaultsRevision < 1)
		{
			if (ContextMessageLimit == 5 && ContextMaxCharacters == 2600)
			{
				ContextMessageLimit = 12;
				ContextMaxCharacters = 4000;
			}
			ContextDefaultsRevision = 1;
		}
		ContextMessageLimit = Math.Clamp(ContextMessageLimit, 0, 60);
		ContextMaxCharacters = Math.Clamp(ContextMaxCharacters, 400, 20000);
		if (GlossaryText == null)
		{
			string text = (GlossaryText = "");
			text3 = text;
		}
		if (GlossaryText.Length > 6000)
		{
			GlossaryText = GlossaryText.Substring(0, 6000);
		}
		PretranslateChats = (from x in PretranslateChats ?? new List<string>()
			where !string.IsNullOrWhiteSpace(x) && x.Length <= 64
			select x.Trim().ToLowerInvariant()).Distinct<string>(StringComparer.Ordinal).Take(50).ToList();
		CompactWidth = (double.IsFinite(CompactWidth) ? Math.Clamp(CompactWidth, 450.0, 850.0) : 470.0);
		CompactHeight = (double.IsFinite(CompactHeight) ? Math.Clamp(CompactHeight, 500.0, 1100.0) : 680.0);
		if (ToolbarPositions == null)
		{
			Dictionary<string, ToolbarPosition> dictionary = (ToolbarPositions = new Dictionary<string, ToolbarPosition>());
		}
		ToolbarPositions = ToolbarPositions.Where(delegate(KeyValuePair<string, ToolbarPosition> x)
		{
			switch (x.Key)
			{
			default:
				if (0 == 0)
				{
					return false;
				}
				goto case "zalo";
			case "zalo":
			case "whatsapp":
			case "telegram":
			case "messenger":
				return x.Value != null;
			}
		}).ToDictionary((KeyValuePair<string, ToolbarPosition> x) => x.Key, (KeyValuePair<string, ToolbarPosition> x) => x.Value.Clone());
		foreach (ToolbarPosition value in ToolbarPositions.Values)
		{
			value.Normalize();
		}
		double? left = Left;
		if (left.HasValue && !double.IsFinite(left.GetValueOrDefault()))
		{
			Left = null;
		}
		left = Top;
		if (left.HasValue && !double.IsFinite(left.GetValueOrDefault()))
		{
			Top = null;
		}
		Width = (double.IsFinite(Width) ? Math.Clamp(Width, 510.0, 1200.0) : 575.0);
		Height = (double.IsFinite(Height) ? Math.Clamp(Height, 560.0, 1200.0) : 720.0);
	}
}
