using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TransLinguaWindows;

public sealed class ContactProfile
{
	public const int MaxCharacters = 700;

	public const int MaxNames = 6;

	public const int MaxTerms = 10;

	public const int MaxFacts = 8;

	private static readonly Regex Spaces = new Regex("\\s+", RegexOptions.Compiled);

	private static readonly Regex Sensitive = new Regex("(\\d[\\d .-]{6,}\\d)|([\\w.+-]+@[\\w-]+\\.[\\w.]+)|(\\b(otp|password|mật khẩu|pin|cvv|stk|số tài khoản)\\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public int Version { get; set; } = 1;

	public string AddressUserToThem { get; set; } = "";

	public string AddressThemToUser { get; set; } = "";

	public List<string> Names { get; set; } = new List<string>();

	public List<ContactTerm> Terms { get; set; } = new List<ContactTerm>();

	public List<string> Facts { get; set; } = new List<string>();

	public string LanguagePair { get; set; } = "";

	public DateTime UpdatedUtc { get; set; }

	[JsonIgnore]
	public bool IsEmpty
	{
		get
		{
			if (AddressUserToThem.Length == 0 && AddressThemToUser.Length == 0 && Names.Count == 0 && Terms.Count == 0 && Facts.Count == 0)
			{
				return LanguagePair.Length == 0;
			}
			return false;
		}
	}

	[JsonIgnore]
	public int CharacterCount => AddressUserToThem.Length + AddressThemToUser.Length + LanguagePair.Length + Names.Sum((string x) => x.Length) + Terms.Sum((ContactTerm x) => x.Source.Length + x.Target.Length) + Facts.Sum((string x) => x.Length);

	public ContactProfile Normalized()
	{
		ContactProfile contactProfile = new ContactProfile
		{
			Version = 1,
			AddressUserToThem = Clean(AddressUserToThem, 60),
			AddressThemToUser = Clean(AddressThemToUser, 60),
			LanguagePair = Clean(LanguagePair, 24),
			UpdatedUtc = UpdatedUtc,
			Names = (from x in Names ?? new List<string>()
				select Clean(x, 40) into x
				where x.Length > 0
				select x).Distinct<string>(StringComparer.OrdinalIgnoreCase).Take(6).ToList(),
			Terms = (from x in Terms ?? new List<ContactTerm>()
				where x != null
				select new ContactTerm(Clean(x.Source, 40), Clean(x.Target, 60)) into x
				where x.Source.Length > 0 && x.Target.Length > 0
				select x).DistinctBy((ContactTerm x) => x.Source.ToLowerInvariant()).Take(10).ToList(),
			Facts = (from x in Facts ?? new List<string>()
				select Clean(x, 120) into x
				where x.Length > 0
				select x).Distinct<string>(StringComparer.OrdinalIgnoreCase).Take(8).ToList()
		};
		while (contactProfile.CharacterCount > 700 && contactProfile.Facts.Count > 0)
		{
			contactProfile.Facts.RemoveAt(0);
		}
		while (contactProfile.CharacterCount > 700 && contactProfile.Terms.Count > 0)
		{
			contactProfile.Terms.RemoveAt(0);
		}
		while (contactProfile.CharacterCount > 700 && contactProfile.Names.Count > 0)
		{
			contactProfile.Names.RemoveAt(0);
		}
		return contactProfile;
	}

	public JsonObject ToApiJson()
	{
		JsonArray jsonArray = new JsonArray();
		foreach (string name in Names)
		{
			jsonArray.Add(name);
		}
		JsonArray jsonArray2 = new JsonArray();
		foreach (ContactTerm term in Terms)
		{
			jsonArray2.Add(new JsonObject
			{
				["source"] = term.Source,
				["target"] = term.Target
			});
		}
		JsonArray jsonArray3 = new JsonArray();
		foreach (string fact in Facts)
		{
			jsonArray3.Add(fact);
		}
		return new JsonObject
		{
			["address_user_to_them"] = AddressUserToThem,
			["address_them_to_user"] = AddressThemToUser,
			["names"] = jsonArray,
			["terms"] = jsonArray2,
			["facts"] = jsonArray3,
			["language_pair"] = LanguagePair
		};
	}

	public static ContactProfile FromApiJson(JsonElement root)
	{
		if (root.ValueKind != JsonValueKind.Object)
		{
			throw new JsonException("profile must be an object");
		}
		ContactProfile contactProfile = new ContactProfile
		{
			AddressUserToThem = Text(root, "address_user_to_them"),
			AddressThemToUser = Text(root, "address_them_to_user"),
			LanguagePair = Text(root, "language_pair"),
			Names = Strings(root, "names"),
			Facts = Strings(root, "facts")
		};
		if (root.TryGetProperty("terms", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object)
				{
					contactProfile.Terms.Add(new ContactTerm(Text(item, "source"), Text(item, "target")));
				}
			}
		}
		return contactProfile;
	}

	private static string Text(JsonElement element, string name)
	{
		if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "";
		}
		return value.GetString() ?? "";
	}

	private static List<string> Strings(JsonElement element, string name)
	{
		List<string> list = new List<string>();
		if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.String)
				{
					list.Add(item.GetString() ?? "");
				}
			}
		}
		return list;
	}

	private static string Clean(string? text, int max)
	{
		string text2 = Spaces.Replace(text ?? "", " ").Trim();
		if (text2.Length == 0 || Sensitive.IsMatch(text2))
		{
			return "";
		}
		if (text2.Length <= max)
		{
			return text2;
		}
		int num = max;
		if (char.IsHighSurrogate(text2[num - 1]))
		{
			num--;
		}
		return text2.Substring(0, num);
	}
}
