using System;
using System.Collections.Generic;
using System.Linq;

namespace TransLinguaWindows;

public static class OptimizationOptions
{
	public sealed record Option(string Key, string Label, string Cost, Func<AppSettings, bool> Get, Action<AppSettings, bool> Set, bool InTray = true);

	public static IReadOnlyList<Option> All { get; } = new Option[16]
	{
		new Option("economy", "Chế độ tiết kiệm chi phí", "tối đa 5 tin ngữ cảnh; tạm tắt bộ nhớ dịch, nhớ theo người, dịch trước, tự kiểm tra nghĩa", (AppSettings s) => s.EconomyMode, delegate(AppSettings s, bool v)
		{
			s.EconomyMode = v;
		}),
		new Option("background", "Đọc ngầm ngữ cảnh hội thoại", "không tốn thêm phí; nhanh hơn khi dịch", (AppSettings s) => s.BackgroundContextEnabled, delegate(AppSettings s, bool v)
		{
			s.BackgroundContextEnabled = v;
		}),
		new Option("memory", "Bộ nhớ dịch trong phiên (giữ xưng hô)", "thêm ~100–300 token mỗi lần dịch", (AppSettings s) => s.TranslationMemoryEnabled, delegate(AppSettings s, bool v)
		{
			s.TranslationMemoryEnabled = v;
		}),
		new Option("cache", "Dùng lại bản dịch đã có", "tiết kiệm phí; tắt thì luôn gọi AI", (AppSettings s) => s.ResultCacheEnabled, delegate(AppSettings s, bool v)
		{
			s.ResultCacheEnabled = v;
		}),
		new Option("streaming", "Hiện bản dịch dần (streaming)", "không tốn thêm phí", (AppSettings s) => s.StreamingEnabled, delegate(AppSettings s, bool v)
		{
			s.StreamingEnabled = v;
		}),
		new Option("contact", "Nhớ dài hạn theo từng người (lưu mã hoá)", "thêm 1 yêu cầu nhỏ sau mỗi ~6 lần dịch", (AppSettings s) => s.ContactMemoryEnabled, delegate(AppSettings s, bool v)
		{
			s.ContactMemoryEnabled = v;
		}, InTray: false),
		new Option("speaker", "Nhận người nói thông minh", "không tốn phí; tắt để dùng cách đoán cũ", (AppSettings s) => s.AdaptiveSpeakerEnabled, delegate(AppSettings s, bool v)
		{
			s.AdaptiveSpeakerEnabled = v;
		}),
		new Option("numbers", "Cảnh báo lệch số/giá trong bản dịch", "không tốn phí (kiểm tra trên máy)", (AppSettings s) => s.NumberCheckEnabled, delegate(AppSettings s, bool v)
		{
			s.NumberCheckEnabled = v;
		}),
		new Option("meaning", "Nút \"Kiểm tra nghĩa\" cho tin gửi đi", "chỉ tốn phí khi bấm (~0,00015 USD/lần)", (AppSettings s) => s.MeaningCheckEnabled, delegate(AppSettings s, bool v)
		{
			s.MeaningCheckEnabled = v;
		}),
		new Option("meaning_auto", "Tự kiểm tra nghĩa mọi tin gửi đi", "thêm 1 yêu cầu mỗi tin gửi đi", (AppSettings s) => s.MeaningCheckAuto, delegate(AppSettings s, bool v)
		{
			s.MeaningCheckAuto = v;
		}),
		new Option("extra_apps", "Hỗ trợ Telegram Desktop và Messenger (thử nghiệm)", "không tốn thêm phí", (AppSettings s) => s.ExtraChatAppsEnabled, delegate(AppSettings s, bool v)
		{
			s.ExtraChatAppsEnabled = v;
		}),
		new Option("whatsapp_read", "Đọc ngữ cảnh trên WhatsApp", "không tốn phí; WhatsApp có thể dùng thêm chút CPU khi đang mở", (AppSettings s) => s.WhatsAppDeepReadEnabled, delegate(AppSettings s, bool v)
		{
			s.WhatsAppDeepReadEnabled = v;
		}, InTray: false),
		new Option("zalo_screen", "Zalo: đọc ngữ cảnh từ màn hình", "không tốn phí; không làm Zalo giật (tắt thì đọc qua giao diện Zalo như bản cũ)", (AppSettings s) => s.ZaloScreenContextEnabled, delegate(AppSettings s, bool v)
		{
			s.ZaloScreenContextEnabled = v;
		}, InTray: false),
		new Option("whatsapp_selection", "Lấy đoạn bôi đen trên WhatsApp không qua clipboard", "không tốn phí; giữ nguyên nội dung bạn đã sao chép", (AppSettings s) => s.WhatsAppSelectionEnabled, delegate(AppSettings s, bool v)
		{
			s.WhatsAppSelectionEnabled = v;
		}, InTray: false),
		new Option("fast_start", "Hiện khung dịch ngay khi bấm", "không tốn phí; chuẩn bị kết nối và ngữ cảnh cùng lúc", (AppSettings s) => s.QuickFastStartEnabled, delegate(AppSettings s, bool v)
		{
			s.QuickFastStartEnabled = v;
		}, InTray: false),
		new Option("prompt_cache", "Gửi phần hướng dẫn cố định lên trước", "không tốn thêm; khi yêu cầu đủ dài, OpenAI dùng lại phần đã xử lý nên rẻ hơn", (AppSettings s) => s.PromptCacheLayoutEnabled, delegate(AppSettings s, bool v)
		{
			s.PromptCacheLayoutEnabled = v;
		}, InTray: false)
	};

	public static Option? Find(string key)
	{
		return All.FirstOrDefault((Option x) => x.Key == key);
	}

	public static string CostSummary(AppSettings settings)
	{
		List<string> list = new List<string>();
		if (settings.EconomyMode)
		{
			return "Đang ở chế độ tiết kiệm: tối đa 5 tin ngữ cảnh, không gọi thêm AI ngoài lượt dịch.";
		}
		if (settings.ContextEnabled && settings.ContextMessageLimit > 12)
		{
			list.Add($"{settings.ContextMessageLimit} tin ngữ cảnh");
		}
		if (settings.TranslationMemoryEnabled)
		{
			list.Add("bộ nhớ dịch");
		}
		if (settings.ContactMemoryEnabled)
		{
			list.Add("nhớ theo người");
		}
		if (settings.PretranslateChats != null && settings.PretranslateChats.Count > 0)
		{
			list.Add($"dịch trước {settings.PretranslateChats.Count} chat");
		}
		if (settings.MeaningCheckAuto && settings.MeaningCheckEnabled)
		{
			list.Add("tự kiểm tra nghĩa");
		}
		if (list.Count != 0)
		{
			return "Đang làm tăng phí: " + string.Join(", ", list) + ".";
		}
		return "Không có tính năng nào làm tăng phí ngoài lượt dịch.";
	}
}
