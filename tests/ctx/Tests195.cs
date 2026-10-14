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

sealed class SseHandler : HttpMessageHandler
{
	public readonly List<string> Bodies = new();
	public string Content = "";
	public string MediaType = "text/event-stream";
	public HttpStatusCode Status = HttpStatusCode.OK;
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
	{
		Bodies.Add(request.Content == null ? "" : await request.Content.ReadAsStringAsync(token));
		return new HttpResponseMessage(Status) { Content = new StringContent(Content, Encoding.UTF8, MediaType) };
	}
}

sealed class SlowStream : System.IO.Stream
{
	readonly Queue<byte[]> _chunks;
	public SlowStream(IEnumerable<string> events) { _chunks = new Queue<byte[]>(events.Select(e => Encoding.UTF8.GetBytes(e))); }
	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
	{
		if (_chunks.Count == 0) return 0;
		await Task.Delay(80, token);
		byte[] c = _chunks.Peek();
		int n = Math.Min(c.Length, buffer.Length);
		c.AsSpan(0, n).CopyTo(buffer.Span);
		_chunks.Dequeue();
		if (n < c.Length) { var rest = new Queue<byte[]>(); rest.Enqueue(c[n..]); foreach (var x in _chunks) rest.Enqueue(x); _chunks.Clear(); foreach (var x in rest) _chunks.Enqueue(x); }
		return n;
	}
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => ReadAsync(buffer.AsMemory(offset, count), token).AsTask();
	public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
	public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
	public override long Length => throw new NotSupportedException(); public override long Position { get => 0; set { } }
	public override void Flush() { } public override long Seek(long o, System.IO.SeekOrigin s) => 0; public override void SetLength(long v) { } public override void Write(byte[] b, int o, int c) { }
}

sealed class SlowSseHandler : HttpMessageHandler
{
	public string[] Events = Array.Empty<string>();
	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
	{
		var content = new StreamContent(new SlowStream(Events));
		content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/event-stream");
		return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
	}
}

sealed class Recorder : IProgress<string>
{
	public readonly List<string> Items = new();
	public void Report(string value) => Items.Add(value);
}

static class Tests195
{
	static string Event(object payload) => "event: " + JsonSerializer.SerializeToElement(payload).GetProperty("type").GetString() + "\ndata: " + JsonSerializer.Serialize(payload) + "\n\n";

	static object Completed(string? text, string status = "completed") => new
	{
		type = "response.completed",
		response = text == null
			? (object)new { status = status, output = Array.Empty<object>() }
			: new { status = status, output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = text } } } } }
	};

	static string Sse(string finalJson, bool complete = true, int seed = 1, string? completedText = "same")
	{
		var sb = new StringBuilder();
		sb.Append(": keep-alive comment\n\n");
		sb.Append(Event(new { type = "response.created", response = new { status = "in_progress" } }));
		int i = 0, k = seed;
		while (i < finalJson.Length)
		{
			int n = Math.Min(finalJson.Length - i, 1 + (k++ % 5));
			sb.Append(Event(new { type = "response.output_text.delta", delta = finalJson.Substring(i, n) }));
			i += n;
		}
		sb.Append(Event(new { type = "response.output_text.done", text = finalJson }));
		if (complete) sb.Append(Event(Completed(completedText == "same" ? finalJson : completedText)));
		return sb.ToString();
	}

	public static async Task RunAsync(Action<bool, string> check)
	{
		// --- StreamingJson ---
		check(StreamingJson.TryReadStringProperty("{\"result\":\"Anh gửi", "result") == "Anh gửi", "json: partial string");
		check(StreamingJson.TryReadStringProperty("{\"result\":\"a\\", "result") == "a", "json: dangling backslash dropped");
		check(StreamingJson.TryReadStringProperty("{\"result\":\"a\\u00", "result") == "a", "json: partial \\u escape dropped");
		check(StreamingJson.TryReadStringProperty("{\"result\":\"a\\u00e1b", "result") == "aáb", "json: \\u escape decoded");
		check(StreamingJson.TryReadStringProperty("{\"result\":\"x\\ud83d", "result") == "x", "json: half surrogate dropped");
		check(StreamingJson.TryReadStringProperty("{\"result\":\"x\\ud83d\\ude00\"", "result") == "x😀", "json: surrogate pair decoded");
		check(StreamingJson.TryReadStringProperty("{\"result\":\"say \\\"hi\\\" ok\",\"detected_language\":\"en\"", "result") == "say \"hi\" ok", "json: escaped quotes");
		check(StreamingJson.TryReadStringProperty("{\"detected_language\":\"en\",\"suggestions\":[\"a\",\"b]\"],\"result\":\"xin", "result") == "xin", "json: result after other fields");
		check(StreamingJson.TryReadStringProperty("{\"res", "result") == null && StreamingJson.TryReadStringProperty("{\"result\":", "result") == null, "json: nothing before value starts");
		check(StreamingJson.TryReadStringProperty("{\n  \"result\" : \"ok\\nla", "result") == "ok\nla", "json: whitespace + newline escape");

		// --- Streaming over fake SSE ---
		var settings = new AppSettings { ProtectedOpenAiKey = "sk-test", ContextEnabled = true, ContextDefaultsRevision = 1 };
		var request = new AssistantRequest("translate", "Did you ship the \"goods\"?", "auto", "vi", "auto", "natural", ChatContextSnapshot.Empty, "incoming");
		string expected = "Anh gửi \"hàng\" chưa?\nEm cảm ơn 😀";
		string finalJson = JsonSerializer.Serialize(new { result = expected, detected_language = "en", suggestions = Array.Empty<string>() });
		var h = new SseHandler { Content = Sse(finalJson) };
		var rec = new Recorder();
		var res = await AssistantClient.SendStreamingAsync(settings, request, rec, new HttpClient(h), CancellationToken.None);
		check(res.Result == expected, "stream: final result");
		check(rec.Items.Count >= 1 && rec.Items.All(x => expected.StartsWith(x, StringComparison.Ordinal)), $"stream: partials are prefixes ({rec.Items.Count} reports)");
		check(h.Bodies[0].Contains("\"stream\":true"), "stream: request has stream=true");
		using (var doc = JsonDocument.Parse(h.Bodies[0]))
			check(doc.RootElement.GetProperty("model").GetString() == "gpt-6-luna" && !doc.RootElement.GetProperty("store").GetBoolean(), "stream: model/store unchanged");

		// slow network: deltas arrive 80 ms apart -> text must appear progressively
		var slowEvents = new List<string>();
		for (int i = 0; i < finalJson.Length; i += 8) slowEvents.Add(Event(new { type = "response.output_text.delta", delta = finalJson.Substring(i, Math.Min(8, finalJson.Length - i)) }));
		slowEvents.Add(Event(Completed(finalJson)));
		var slowRec = new Recorder();
		var sw = System.Diagnostics.Stopwatch.StartNew();
		var slowRes = await AssistantClient.SendStreamingAsync(settings, request, slowRec, new HttpClient(new SlowSseHandler { Events = slowEvents.ToArray() }), CancellationToken.None);
		check(slowRes.Result == expected && slowRec.Items.Count >= 4 && slowRec.Items.Zip(slowRec.Items.Skip(1)).All(p => p.Second.StartsWith(p.First) && p.Second.Length > p.First.Length), $"stream: progressive on slow network ({slowRec.Items.Count} updates, first '{slowRec.Items.FirstOrDefault()}', {sw.ElapsedMilliseconds} ms)");

		// many different chunkings, every partial must be a prefix
		bool allPrefix = true;
		for (int seed = 0; seed < 25; seed++)
		{
			var r2 = new Recorder();
			var h2 = new SseHandler { Content = Sse(finalJson, seed: seed) };
			var x = await AssistantClient.SendStreamingAsync(settings, request, r2, new HttpClient(h2), CancellationToken.None);
			allPrefix &= x.Result == expected && r2.Items.All(p => expected.StartsWith(p, StringComparison.Ordinal));
		}
		check(allPrefix, "stream: 25 chunkings ok");

		async Task<string> ErrorOf(SseHandler handler, AppSettings? s = null)
		{
			try { await AssistantClient.SendStreamingAsync(s ?? settings, request, new Recorder(), new HttpClient(handler), CancellationToken.None); return "no error"; }
			catch (Exception e) { return e.Message; }
		}
		check((await ErrorOf(new SseHandler { Content = Sse(finalJson, complete: false) })).Contains("Mất kết nối"), "stream: cut before completed -> error, no partial result");
		check((await ErrorOf(new SseHandler { Content = Event(new { type = "response.refusal.delta", delta = "no" }) })).Contains("không xử lý"), "stream: refusal");
		check((await ErrorOf(new SseHandler { Content = Event(new { type = "response.failed", response = new { status = "failed", error = new { code = "server_error" } } }) })).Contains("gặp lỗi"), "stream: response.failed");
		check((await ErrorOf(new SseHandler { Content = Event(new { type = "response.incomplete", response = new { status = "incomplete" } }) })).Contains("chưa hoàn thành"), "stream: incomplete");
		check((await ErrorOf(new SseHandler { Content = Event(Completed(finalJson, "incomplete")) })).Contains("chưa hoàn thành"), "stream: completed with bad status");
		check((await ErrorOf(new SseHandler { Status = HttpStatusCode.Unauthorized, MediaType = "application/json", Content = "{\"error\":{\"code\":\"invalid_api_key\"}}" })).Contains("API key không đúng"), "stream: 401 mapped like before");
		var plain = new SseHandler { MediaType = "application/json", Content = JsonSerializer.Serialize(new { status = "completed", output = new[] { new { type = "message", content = new[] { new { type = "output_text", text = finalJson } } } } }) };
		check((await AssistantClient.SendStreamingAsync(settings, request, new Recorder(), new HttpClient(plain), CancellationToken.None)).Result == expected, "stream: server answered plain JSON");
		var noOutput = new SseHandler { Content = Sse(finalJson, completedText: null) };
		check((await AssistantClient.SendStreamingAsync(settings, request, new Recorder(), new HttpClient(noOutput), CancellationToken.None)).Result == expected, "stream: completed without output uses streamed text");

		var off = settings.Clone(); off.StreamingEnabled = false;
		var hOff = new SseHandler { MediaType = "application/json", Content = plain.Content };
		await AssistantClient.SendStreamingAsync(off, request, new Recorder(), new HttpClient(hOff), CancellationToken.None);
		check(!hOff.Bodies[0].Contains("\"stream\""), "stream off: old request body");
		var hNull = new SseHandler { MediaType = "application/json", Content = plain.Content };
		await AssistantClient.SendStreamingAsync(settings, request, null, new HttpClient(hNull), CancellationToken.None);
		check(!hNull.Bodies[0].Contains("\"stream\""), "no progress sink: old request body");
		var gw = new AppSettings { ConnectionMode = "gateway", GatewayUrl = "https://gw.example.com/", ProtectedGatewayToken = "t", ContextDefaultsRevision = 1 };
		var hGw = new SseHandler { MediaType = "application/json", Content = finalJson };
		var gres = await AssistantClient.SendStreamingAsync(gw, request, new Recorder(), new HttpClient(hGw), CancellationToken.None);
		check(gres.Result == expected && !hGw.Bodies[0].Contains("\"stream\""), "gateway: no streaming, same schema");
		using (var cts = new CancellationTokenSource())
		{
			cts.Cancel();
			bool cancelled = false;
			try { await AssistantClient.SendStreamingAsync(settings, request, new Recorder(), new HttpClient(new SseHandler { Content = Sse(finalJson) }), cts.Token); }
			catch (OperationCanceledException) { cancelled = true; }
			check(cancelled, "stream: cancellation honoured");
		}

		// --- TranslationCache ---
		DateTime now = new DateTime(2026, 10, 8, 10, 0, 0, DateTimeKind.Utc);
		var cache = new TranslationCache(capacity: 2, lifetime: TimeSpan.FromMinutes(30), clock: () => now);
		var entry = new TranslationCache.Entry(new AssistantResult("Xin chào", "en", Array.Empty<string>()), ChatContextSnapshot.Empty, "12 tin ngữ cảnh");
		string k1 = TranslationCache.KeyFor(100, "zalo", "translate", "Hello  there", "auto", "vi", "natural", "incoming", "");
		string k1b = TranslationCache.KeyFor(100, "zalo", "translate", " Hello there ", "auto", "vi", "natural", "incoming", "");
		string kTone = TranslationCache.KeyFor(100, "zalo", "translate", "Hello there", "auto", "vi", "polite", "incoming", "");
		string kChat = TranslationCache.KeyFor(200, "zalo", "translate", "Hello there", "auto", "vi", "natural", "incoming", "");
		string kGloss = TranslationCache.KeyFor(100, "zalo", "translate", "Hello there", "auto", "vi", "natural", "incoming", "there=đó");
		cache.Put(k1, entry);
		check(cache.TryGet(k1b)?.Result.Result == "Xin chào", "cache: hit (whitespace-insensitive)");
		check(cache.TryGet(kTone) == null && cache.TryGet(kChat) == null && cache.TryGet(kGloss) == null, "cache: tone/chat/glossary change -> miss");
		now = now.AddMinutes(31);
		check(cache.TryGet(k1) == null, "cache: expires after 30 min");
		cache.Put("a", entry); cache.Put("b", entry); cache.TryGet("a"); cache.Put("c", entry);
		check(cache.TryGet("a") != null && cache.TryGet("b") == null && cache.TryGet("c") != null, "cache: LRU eviction");
		cache.Put("empty", entry with { Result = new AssistantResult(" ", "und", Array.Empty<string>()) });
		check(cache.TryGet("empty") == null, "cache: empty result not stored");
		cache.Clear();
		check(cache.Count == 0, "cache: clear");

		// --- 60 messages ---
		var many = Enumerable.Range(1, 80).Select(i => new ChatContextMessage(i % 2 == 0 ? "me" : "them", $"tin {i}")).ToArray();
		var n60 = ChatContextPolicy.Normalize(new ChatContextSnapshot(many, "background_buffer", "high", true), 60, 20000);
		check(n60.Messages.Count == 60 && n60.Messages[0].Text == "tin 21" && n60.Messages[^1].Text == "tin 80", "context: 60 newest kept");
		check(ChatContextPolicy.EffectiveMaxCharacters(new AppSettings { ContextMessageLimit = 60, ContextMaxCharacters = 4000, ContextDefaultsRevision = 1 }) == 14400, "context: 60 msgs -> 14400 chars budget");
		var big = new AppSettings { ContextMessageLimit = 100, ContextMaxCharacters = 50000, ContextDefaultsRevision = 1 }; big.Normalize();
		check(big.ContextMessageLimit == 60 && big.ContextMaxCharacters == 20000, "settings: clamp 60 / 20000");
		var s2 = new AppSettings { ProtectedOpenAiKey = "sk", ContextEnabled = true, ContextMessageLimit = 60, ContextDefaultsRevision = 1 };
		var h60 = new SseHandler { MediaType = "application/json", Content = plain.Content };
		await AssistantClient.SendAsync(s2, request with { Context = new ChatContextSnapshot(many, "background_buffer", "high", true) }, new HttpClient(h60), CancellationToken.None);
		using (var d = JsonDocument.Parse(h60.Bodies[0]))
		using (var inp = JsonDocument.Parse(d.RootElement.GetProperty("input").GetString()!))
			check(inp.RootElement.GetProperty("conversation_context").GetArrayLength() == 60, "request: 60 context messages sent");
		check(new AppSettings().StreamingEnabled && !new AppSettings { StreamingEnabled = false }.Clone().StreamingEnabled, "settings: StreamingEnabled default on, Clone keeps it");
	}
}
