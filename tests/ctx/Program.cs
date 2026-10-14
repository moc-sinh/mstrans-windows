using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TransLinguaWindows;

sealed class FakeHandler : HttpMessageHandler
{
	public readonly List<(string Url, string Body)> Requests = new();
	public string Reply = "";
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
	{
		string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(token);
		Requests.Add((request.RequestUri!.ToString(), body));
		return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Reply, Encoding.UTF8, "application/json") };
	}
}

static class P
{
	static int failures;
	static void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; }

	static async Task<int> Main()
	{
		Environment.SetEnvironmentVariable("MSTRANS_TEST_MODE", "1");
		Environment.SetEnvironmentVariable("MSTRANS_TEST_DATA_DIR", "/tmp/mstrans-test");
		var fresh = new AppSettings();
		Check(fresh.ContextMessageLimit == 12 && fresh.ContextMaxCharacters == 4000, "defaults 12 messages / 4000 chars");
		Check(fresh.BackgroundContextEnabled && fresh.TranslationMemoryEnabled, "background + memory enabled by default");
		var clone = new AppSettings { BackgroundContextEnabled = false, TranslationMemoryEnabled = false }.Clone();
		Check(!clone.BackgroundContextEnabled && !clone.TranslationMemoryEnabled, "Clone keeps new flags");
		Check(ChatContextPolicy.EffectiveMaxCharacters(new AppSettings { ContextMessageLimit = 30, ContextMaxCharacters = 2600 }) == 7200, "char budget grows with message limit");
		Check(ChatContextPolicy.EffectiveMaxCharacters(new AppSettings { ContextMessageLimit = 5, ContextMaxCharacters = 2600 }) == 2600, "old settings keep old char budget");

		var legacy = JsonSerializer.Deserialize<AppSettings>("{\"SchemaVersion\":4,\"ContextMessageLimit\":5,\"ContextMaxCharacters\":2600}")!;
		legacy.Normalize();
		Check(legacy.ContextMessageLimit == 12 && legacy.ContextMaxCharacters == 4000 && legacy.BackgroundContextEnabled, "1.9.3 default settings upgraded to 12/4000");
		var custom = JsonSerializer.Deserialize<AppSettings>("{\"SchemaVersion\":4,\"ContextMessageLimit\":3,\"ContextMaxCharacters\":2600}")!;
		custom.Normalize();
		Check(custom.ContextMessageLimit == 3, "custom value from 1.9.3 kept");
		var chosen = legacy.Clone(); chosen.ContextMessageLimit = 5; chosen.ContextMaxCharacters = 2600; chosen.Normalize();
		Check(chosen.ContextMessageLimit == 5, "value chosen in 1.9.4 not overridden");
		var many = Enumerable.Range(1, 40).Select(i => new ChatContextMessage(i % 2 == 0 ? "me" : "them", $"tin {i}")).ToArray();
		var norm = ChatContextPolicy.Normalize(new ChatContextSnapshot(many, "background_buffer", "high", true), 30, 12000);
		Check(norm.Messages.Count == 30 && norm.Messages[0].Text == "tin 11" && norm.Messages[^1].Text == "tin 40", "Normalize keeps newest 30 in order");

		var handler = new FakeHandler { Reply = JsonSerializer.Serialize(new { status = "completed", output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = "{\"result\":\"Anh gửi hàng chưa ạ?\",\"detected_language\":\"en\",\"suggestions\":[]}" } } } } }) };
		var client = new HttpClient(handler);
		var settings = new AppSettings { ProtectedOpenAiKey = "sk-test", ContextEnabled = true, ContextMessageLimit = 12 };
		var memory = new[] { new TranslationMemoryEntry("outgoing", "Em gửi anh báo giá nhé", "I'll send you the quote"), new TranslationMemoryEntry("incoming", "Thanks", "Cảm ơn em") };
		var context = new ChatContextSnapshot(many.Take(20).ToArray(), "background_buffer", "high", true, memory);
		var result = await AssistantClient.SendAsync(settings, new AssistantRequest("translate", "Did you ship it?", "auto", "vi", "auto", "natural", context, "incoming"), client, CancellationToken.None);
		Check(result.Result == "Anh gửi hàng chưa ạ?", "direct: parses result");
		using (var doc = JsonDocument.Parse(handler.Requests[0].Body))
		{
			var root = doc.RootElement;
			string instructions = root.GetProperty("instructions").GetString()!;
			Check(instructions.Contains("translation_memory lists this user's recent translations"), "direct: instructions mention translation_memory");
			using var input = JsonDocument.Parse(root.GetProperty("input").GetString()!);
			var names = input.RootElement.EnumerateObject().Select(x => x.Name).ToArray();
			Console.WriteLine("     input keys: " + string.Join(", ", names));
			Check(names.Last() == "selected_message" && names.First() == "direction", "direct: selected_message is last");
			Check(input.RootElement.GetProperty("conversation_context").GetArrayLength() == 12, "direct: context capped at 12");
			Check(input.RootElement.GetProperty("translation_memory").GetArrayLength() == 2, "direct: translation memory sent");
			Check(input.RootElement.GetProperty("context_meta").GetProperty("source").GetString() == "background_buffer", "direct: source background_buffer");
			Check(root.GetProperty("model").GetString() == "gpt-6-luna" && root.GetProperty("store").GetBoolean() == false, "direct: model/store unchanged");
			Console.WriteLine($"     request bytes: {handler.Requests[0].Body.Length}");
		}

		handler.Requests.Clear();
		settings.TranslationMemoryEnabled = false;
		await AssistantClient.SendAsync(settings, new AssistantRequest("translate", "Did you ship it?", "auto", "vi", "auto", "natural", context, "incoming"), client, CancellationToken.None);
		using (var doc = JsonDocument.Parse(handler.Requests[0].Body))
		using (var input = JsonDocument.Parse(doc.RootElement.GetProperty("input").GetString()!))
			Check(input.RootElement.GetProperty("translation_memory").GetArrayLength() == 0, "memory off: nothing sent");

		handler.Requests.Clear();
		settings.TranslationMemoryEnabled = true;
		settings.ContextEnabled = false;
		await AssistantClient.SendAsync(settings, new AssistantRequest("translate", "Did you ship it?", "auto", "vi", "auto", "natural", context, "incoming"), client, CancellationToken.None);
		using (var doc = JsonDocument.Parse(handler.Requests[0].Body))
		using (var input = JsonDocument.Parse(doc.RootElement.GetProperty("input").GetString()!))
			Check(input.RootElement.GetProperty("translation_memory").GetArrayLength() == 0 && input.RootElement.GetProperty("conversation_context").GetArrayLength() == 0, "context off: no context, no memory");

		handler.Requests.Clear();
		handler.Reply = "{\"result\":\"Anh gửi hàng chưa ạ?\",\"detected_language\":\"en\",\"suggestions\":[]}";
		var gw = new AppSettings { ConnectionMode = "gateway", GatewayUrl = "https://gw.example.com/", ProtectedGatewayToken = "t", ContextEnabled = true };
		await AssistantClient.SendAsync(gw, new AssistantRequest("translate", "Did you ship it?", "auto", "vi", "auto", "natural", context, "incoming"), client, CancellationToken.None);
		using (var doc = JsonDocument.Parse(handler.Requests[0].Body))
		{
			Check(doc.RootElement.GetProperty("context_meta").GetProperty("source").GetString() == "uia_messages", "gateway: background_buffer mapped to uia_messages");
			Check(!doc.RootElement.TryGetProperty("translation_memory", out _), "gateway: memory not sent (schema unchanged)");
		}
		await Tests195.RunAsync(Check);
		Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
		return failures == 0 ? 0 : 1;
	}
}
