namespace TransLinguaWindows;

// Translation rules carried over from the MSTrans iPhone/Android prompts (10/2026): amounts written the way the target
// language writes them, a register per target language, Hán Việt names, Vietnamese chat shorthand, and the frozen
// food / fresh fruit trade terms. Shared and TradeTerms never change, so every request starts with the same long
// prefix and OpenAI's prompt cache (1,024 tokens and up) can reuse it; what depends on the direction comes last.
public static class TranslationRules
{
	public const string Shared = "Keep every number, price, quantity and currency exactly: never round, drop or add one; where the target language counts or writes amounts differently, convert the value exactly as the rules for that language say. Vietnamese chat shorthand, typos and missing diacritics (ko, k, hok, dc, đc, j, bn, sp, đh, ib, a/e/c for anh/em/chị, ok…) are normal: read them as intended. ";

	public const string TradeTerms = "The user trades frozen food (chicken, meat, seafood) and fresh fruit with partners in China and other countries. In this trade 柜 (一柜, 一个柜) is a container, usually a reefer; 件 and 箱 are cartons (thùng); 一票 and 一批 are a shipment (lô hàng); 吨 is a ton; prices go per kg, per ton, per carton or per container, in USD (美金, 美元) or yuan (元, 块, RMB: tệ). Keep trade terms and codes exactly as written: CIF, FOB, CFR, EXW, T/T, L/C, D/P, B/L, IQF, HOSO, HLSO, PD, PUD, Ri6, grades (A级 = loại A) and size counts such as 16/20 or 21/25, container, B/L, invoice and HS numbers. Use these terms (Vietnamese | Chinese | English); a glossary entry from the user wins over them:\n"
		+ "container lạnh | 冷柜 | reefer container\n"
		+ "container 40 feet cao (40'HC) | 40尺高柜 | 40ft high cube (40'HC)\n"
		+ "hàng lẻ ghép container (LCL) | 拼柜 | less than container load (LCL)\n"
		+ "lô hàng | 一票, 一批 | shipment\n"
		+ "thùng | 件, 箱 | carton\n"
		+ "hàng đông lạnh | 冻品 | frozen goods\n"
		+ "cấp đông rời (IQF) | 单冻 | individually quick frozen (IQF)\n"
		+ "đông block | 块冻 | block frozen\n"
		+ "mạ băng | 镀冰, 包冰 | glazing\n"
		+ "trọng lượng tịnh | 净重 | net weight\n"
		+ "trọng lượng cả bì | 毛重 | gross weight\n"
		+ "kho lạnh | 冷库 | cold storage\n"
		+ "chuỗi lạnh | 冷链 | cold chain\n"
		+ "lịch tàu | 船期 | shipping schedule\n"
		+ "ngày tàu chạy (ETD) | 开船日期 | ETD\n"
		+ "ngày tàu đến (ETA) | 到港日期 | ETA\n"
		+ "cảng đến | 目的港 | port of destination\n"
		+ "cước tàu | 海运费 | ocean freight\n"
		+ "phí lưu bãi (DEM) | 滞港费 | demurrage (DEM)\n"
		+ "phí lưu container (DET) | 滞箱费 | detention (DET)\n"
		+ "vận đơn (B/L) | 提单 | bill of lading (B/L)\n"
		+ "vận đơn gốc | 正本提单 | original B/L\n"
		+ "điện giao hàng (telex release) | 电放 | telex release\n"
		+ "hóa đơn thương mại | 商业发票 | commercial invoice\n"
		+ "phiếu đóng gói | 装箱单 | packing list\n"
		+ "chân gà | 鸡爪, 凤爪 | chicken feet (paws)\n"
		+ "cánh gà | 鸡翅 | chicken wings\n"
		+ "đùi gà | 鸡腿 | chicken legs\n"
		+ "mề gà | 鸡胗 | chicken gizzards\n"
		+ "phụ phẩm, nội tạng | 副产品, 内脏 | offal, by-products\n"
		+ "tôm thẻ chân trắng | 南美白虾 | whiteleg shrimp (vannamei)\n"
		+ "tôm sú | 黑虎虾 | black tiger shrimp\n"
		+ "tôm nguyên con (HOSO) | 带头带壳虾 | head-on shell-on (HOSO)\n"
		+ "tôm bỏ đầu (HLSO) | 去头虾 | headless shell-on (HLSO)\n"
		+ "tôm nõn (PD, PUD) | 虾仁 | peeled shrimp (PD, PUD)\n"
		+ "ghẹ xanh | 远洋梭子蟹 | blue swimming crab\n"
		+ "cá tra (basa) | 巴沙鱼 | pangasius (basa)\n"
		+ "size (con/kg) | 规格 | size (count per kg)\n"
		+ "loại A, loại B | A级, B级 | grade A, grade B\n"
		+ "sầu riêng Monthong | 金枕榴莲 | Monthong durian\n"
		+ "sầu riêng Musang King | 猫山王榴莲 | Musang King durian\n"
		+ "sầu riêng Ri6 | Ri6榴莲 | Ri6 durian\n"
		+ "thanh long ruột đỏ | 红心火龙果 | red dragon fruit\n"
		+ "thanh long ruột trắng | 白心火龙果 | white dragon fruit\n"
		+ "chanh leo (chanh dây) | 百香果 | passion fruit\n"
		+ "na (mãng cầu) | 释迦果 | custard apple\n"
		+ "vải thiều | 荔枝 | lychee\n"
		+ "nhãn | 龙眼 | longan\n"
		+ "măng cụt | 山竹 | mangosteen\n"
		+ "chôm chôm | 红毛丹 | rambutan\n"
		+ "mít | 菠萝蜜 | jackfruit\n"
		+ "bưởi | 柚子 | pomelo\n"
		+ "độ ngọt (Brix) | 糖度 | Brix\n"
		+ "tỷ lệ hao hụt | 损耗率 | loss rate\n"
		+ "thông quan | 清关 | customs clearance\n"
		+ "khai báo hải quan | 报关 | customs declaration\n"
		+ "Tổng cục Hải quan Trung Quốc (GACC) | 海关总署 | GACC\n"
		+ "mã đăng ký GACC | 在华注册编号 | GACC registration number\n"
		+ "giấy chứng nhận kiểm dịch thực vật | 植物检疫证书 | phytosanitary certificate\n"
		+ "chứng thư vệ sinh | 卫生证书 | health certificate\n"
		+ "giấy chứng nhận xuất xứ (C/O) | 原产地证 | certificate of origin (C/O)\n"
		+ "mã số vùng trồng | 果园注册号 | orchard registration code\n"
		+ "mã số cơ sở đóng gói | 包装厂注册号 | packing house code\n"
		+ "xông hơi khử trùng | 熏蒸 | fumigation\n"
		+ "kiểm tra xác suất | 抽检 | random inspection\n"
		+ "dư lượng thuốc bảo vệ thực vật | 农残 | pesticide residue\n"
		+ "chính ngạch | 正关 | official customs channel\n"
		+ "tiểu ngạch (biên mậu) | 边贸 | border trade\n"
		+ "ùn ứ xe ở cửa khẩu | 口岸压车 | truck congestion at the border gate\n"
		+ "cửa khẩu Hữu Nghị | 友谊关 | Huu Nghi border gate\n"
		+ "Bằng Tường | 凭祥 | Pingxiang\n"
		+ "Pò Chài (đối diện Tân Thanh) | 浦寨 | Puzhai (opposite Tan Thanh)\n"
		+ "Đông Hưng (đối diện Móng Cái) | 东兴 | Dongxing (opposite Mong Cai)\n"
		+ "Hà Khẩu (đối diện Lào Cai) | 河口 | Hekou (opposite Lao Cai)\n"
		+ "đặt cọc | 定金 | deposit\n"
		+ "tiền thanh toán nốt | 尾款 | balance payment\n"
		+ "thư tín dụng (L/C) | 信用证 | letter of credit (L/C)\n"
		+ "chuyển tiền (T/T) | 电汇 | telegraphic transfer (T/T)\n"
		+ "số lượng đặt tối thiểu (MOQ) | 起订量 | minimum order quantity (MOQ)\n"
		+ "thời gian giao hàng | 交货期 | delivery time\n"
		+ "khiếu nại bồi thường | 索赔 | claim\n"
		+ "hạn sử dụng | 保质期 | shelf life\n"
		+ "hàng bị trả về | 退货 | returned goods\n";

	// The rules that depend on where the message goes: the target language's register and number writing, and, for
	// the user's own Vietnamese, how its forms of address carry over.
	public static string For(string target, bool fromVietnamese)
	{
		string name = LanguageCatalog.EnglishName(target);
		string rules = target switch
		{
			"vi" => " Write natural Vietnamese, as if the partner had written it in Vietnamese, with the same tone and politeness; never word for word. Write amounts the Vietnamese way so they cannot be misread: nghìn, triệu, tỷ for large amounts and a decimal comma (2,5 triệu). Chinese 万 is ten thousand and 亿 a hundred million: 5万 = 50 nghìn, 30万 = 300 nghìn, 100万 = 1 triệu, 1亿 = 100 triệu, 10亿 = 1 tỷ. English k or thousand, million, billion are nghìn, triệu, tỷ. 元, 块 and RMB are tệ (nhân dân tệ); 毛 and 角 are a tenth of one; 斤 is half a kilogram: write cân (0,5 kg). Write Chinese names of people and places in their Hán Việt reading, as Vietnamese say them (王 Vương, 张 Trương, 李 Lý, 深圳 Thâm Quyến, 广州 Quảng Châu), unless the trade terms or the glossary give another name; company and brand names as they are known. Choose Vietnamese forms of address that fit the relationship shown in conversation_context and translation_memory; if nothing shows it, use polite neutral forms (bên tôi or chúng tôi for the partner's side, anh/chị for the user).",
			"zh-Hans" => " Write Simplified Chinese the way mainland Chinese business people chat (for example on WeChat with a supplier or customer): concise and natural; use 您 where respect is natural; avoid stiff, literary or overly formal phrasing. Convert amounts exactly into 万 and 亿: 50 nghìn = 5万, 500 nghìn = 50万, 1 triệu = 100万, 15 triệu = 1500万, 100 triệu = 1亿, 1 tỷ = 10亿 (k after a number is nghìn); tệ is 元.",
			"zh-Hant" => " Write Traditional Chinese the way people in Taiwan write business messages. Convert amounts exactly into 萬 and 億: 50 nghìn = 5萬, 500 nghìn = 50萬, 1 triệu = 100萬, 15 triệu = 1500萬, 100 triệu = 1億, 1 tỷ = 10億 (k after a number is nghìn); tệ is 元.",
			"en" => " Write clear, natural business English, the way a native professional would; avoid stiff or flowery phrasing. Amounts: nghìn = thousand, triệu = million, tỷ = billion (k after a number is thousand), 万 = ten thousand, 亿 = a hundred million; write them the English way (1,000,000; 2.5), not with Vietnamese dots and a decimal comma.",
			"ja" => " Use polite です/ます style by default and appropriate keigo when the tone is polite; avoid stiff textbook phrasing. Convert Vietnamese nghìn, triệu, tỷ (k = nghìn) exactly into 万 and 億 where Japanese uses them.",
			"ko" => " Use polite 해요체 by default and 하십시오체 when the tone is polite; never use 반말. Convert Vietnamese nghìn, triệu, tỷ (k = nghìn) exactly into 만 and 억 where Korean uses them.",
			_ => " Convert Vietnamese nghìn, triệu, tỷ (k after a number is nghìn) and Chinese 万, 亿 exactly into the way " + name + " writes numbers.",
		};
		if (fromVietnamese && target != "vi")
		{
			rules += " selected_message is the user's own Vietnamese: its forms of address and particles (anh, chị, em, bên em, bên anh, ạ, nhé, nha, dạ…) carry politeness and the relationship; express them the way " + name + " does, never word for word, and keep brand names and terms already written in " + name + ".";
		}
		return rules;
	}
}
