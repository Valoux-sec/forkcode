using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using ForkCode.Models;

namespace ForkCode.Services;

/// <summary>UI'ın agent'a sağladığı köprü.</summary>
public interface IAgentHost
{
    void AddItem(ChatItem item);
    void OnFileChanged(string fullPath);
    void AppendTerminal(string line);
    /// <summary>One of <see cref="Approvals"/>: ask | edits | full.</summary>
    string Approval { get; }
    void OnUsage(TokenUsage usage);
}

/// <summary>Agent modu: agent = her şeyi yapar, plan = sadece okur ve plan yazar, write = araçsız sohbet.</summary>
public static class AgentModes
{
    public static readonly (string Id, string Name, string Icon, string Description)[] All =
    [
        ("agent", "Agent", "I.Sparkle", L.T("Kodu okur, düzenler, komut çalıştırır")),
        ("plan", "Plan", "I.ListTodo", L.T("Sadece okur, adım adım plan çıkarır")),
        ("write", L.T("Yazı"), "I.Message", L.T("Araç kullanmaz, sadece konuşur")),
    ];

    public static string Name(string id) => All.FirstOrDefault(m => m.Id == id).Name ?? "Agent";
    public static string Icon(string id) => All.FirstOrDefault(m => m.Id == id).Icon ?? "I.Sparkle";
}

/// <summary>
/// Cursor/Antigravity tarzı ajan döngüsü (streaming):
/// modelden akış al → metni/düşünceyi/tool girdisini canlı göster → tool'ları çalıştır → sonuçları yolla → bitene kadar.
/// Anthropic modelleri SDK ile, diğer sağlayıcılar (OpenRouter, OpenAI, Gemini...) OpenAI uyumlu /chat/completions ile çalışır.
/// </summary>
public sealed class AgentService
{
    private readonly List<MessageParam> _history = [];
    private readonly List<JsonObject> _oaiHistory = [];
    /// <summary>Sağlayıcı değişince ya da geçmişten açılınca geçmişi yeniden kurmak için düz metin döküm.</summary>
    private readonly List<(string Role, string Text)> _plain = [];
    private string? _historyKind; // "anthropic" | "openai" | null (yeniden kurulmalı)
    private readonly List<string> _pendingNotes = [];
    private IReadOnlyList<ImageInput>? _images;
    private readonly ToolExecutor _tools;
    /// <summary>stream_options kabul etmeyen adresler.</summary>
    private readonly HashSet<string> _noUsage = [];
    private readonly AppSettings _settings;
    private static readonly List<ToolUnion> ToolDefs = ToolExecutor.Definitions();
    private static readonly HttpClient StreamHttp = new() { Timeout = Timeout.InfiniteTimeSpan };

    public AgentService(string workspaceRoot, AppSettings settings)
    {
        _tools = new ToolExecutor(workspaceRoot);
        _settings = settings;
    }

    public string Root => _tools.Root;
    public ToolExecutor Tools => _tools;

    /// <summary>Bu sohbette kullanılan son model (router otomatik modda bunu sabit tutar).</summary>
    public string? ConversationModel { get; private set; }

    public IReadOnlyList<(string Role, string Text)> Transcript => _plain;

    public void Reset()
    {
        _history.Clear(); _oaiHistory.Clear(); _plain.Clear(); _pendingNotes.Clear();
        _historyKind = null; ConversationModel = null;
    }

    /// <summary>Geçmişten açılan sohbet: düz metin dökümden devam edilir (araç çağrıları özet olarak kalır).</summary>
    public void LoadTranscript(IEnumerable<(string Role, string Text)> items, string? model)
    {
        Reset();
        _plain.AddRange(items.Where(i => !string.IsNullOrWhiteSpace(i.Text)));
        ConversationModel = model;
    }

    /// <summary>Kullanıcının UI'da yaptığı şeyleri (geri alma vb.) bir sonraki mesajda agent'a bildir.</summary>
    public void AddNote(string note) => _pendingNotes.Add(note);

    private static readonly string[] RuleFiles = [".forkcode/rules.md", "AGENTS.md", "CLAUDE.md", ".cursorrules"];

    private string ProjectRules()
    {
        if (!_settings.UseProjectRules) return "";
        var sb = new StringBuilder();
        foreach (var rel in RuleFiles)
        {
            var p = Path.Combine(_tools.Root, rel);
            try
            {
                if (!File.Exists(p)) continue;
                var text = File.ReadAllText(p);
                if (text.Length > 20_000) text = text[..20_000] + "\n[truncated]";
                sb.Append($"\n<project_rules file=\"{rel}\">\n{text.Trim()}\n</project_rules>\n");
            }
            catch { }
        }
        return sb.ToString();
    }

    // Sistem prompt'u turlar arasında sabit kalır (önbellek için); sadece mod/ayar/kurallar değişirse değişir.
    private string BuildSystemPrompt(string mode)
    {
        var shell = _settings.Shell switch { "pwsh" => "PowerShell 7", "cmd" => "cmd.exe", _ => "Windows PowerShell 5.1" };
        var sb = new StringBuilder($"""
            You are ForkCode, an autonomous coding agent embedded in a desktop code editor.
            Workspace root: {_tools.Root}
            OS: Windows. run_command uses {shell}.

            How to work:
            - Explore before editing: list_dir, search and read_file to understand the code.
            - Change code with edit_file (exact, unique replacements) or write_file (new files / full rewrites).
            - Verify when practical (build, tests) with run_command.
            - All paths are relative to the workspace root.
            - The user may be asked before a tool runs and can say no. Do not try to reach the same result another way after a no.
            - The user sees every tool call and every diff in the UI, so do not paste file contents back into chat.
            - Keep replies short and concrete. Use Markdown (code blocks with a language tag) when it helps.
            - Reply in the language the user writes in.
            - Do not use emoji in replies.
            - Text you write between tool calls is folded into a collapsible work log, so keep it to one short sentence
              (or say nothing). When the user really needs to see something mid-task (a finding, a problem, a risk,
              a decision), call notify_user with it; that message is shown outside the work log. Do not use notify_user
              for routine narration or for the final answer. Put the full answer in your final message after the last tool call.
            - You can also see and use the Windows desktop: screenshot (optionally of one app's window), list_windows, focus_window,
              mouse_click, type_text, press_keys and scroll. Take a screenshot first, act using its pixel coordinates,
              then take another screenshot to check the result. Use these only when the task needs the screen or another app.
            """);
        if (mode == "plan")
            sb.Append("""


                You are in PLAN mode. You may only use list_dir, read_file and search; do not create, edit or delete files and do not run commands.
                Investigate what is needed, then answer with a concise implementation plan in Markdown: the goal, numbered steps naming the files to change and what changes in each, and risks or open questions.
                """);
        else if (mode == "write")
            sb.Append("""


                You are in WRITE (chat) mode. Do not call any tools. Answer from the conversation and the editor context the user provides.
                When code is useful, write it in Markdown code blocks so the user can copy it.
                """);
        var rules = ProjectRules();
        if (rules.Length > 0) sb.Append("\n\nThe project defines these rules; follow them:\n").Append(rules);
        if (!string.IsNullOrWhiteSpace(_settings.CustomInstructions))
            sb.Append("\n\n<user_instructions>\n").Append(_settings.CustomInstructions.Trim()).Append("\n</user_instructions>");
        return sb.ToString();
    }

    private static Effort EffortValue(string effort) => effort.Trim().ToLowerInvariant() switch
    {
        "low" => Effort.Low,
        "medium" => Effort.Medium,
        "xhigh" => Effort.Xhigh,
        "max" => Effort.Max,
        _ => Effort.High,
    };

    // Stream sırasında her content block için biriktirici
    private sealed class BlockAcc
    {
        public string Type = "";
        public readonly StringBuilder Text = new();
        public readonly StringBuilder Json = new();
        public string Id = "", Name = "", Signature = "", RedactedData = "";
        public AssistantChatItem? TextItem;
        public ThinkingChatItem? ThinkItem;
        public ToolChatItem? ToolItem;
        public int LastPreviewLen;
    }

    /// <summary>Kullanıcının mesaja eklediği resimler (bu tur için; geçmiş dökümde sadece adı kalır).</summary>
    public sealed record ImageInput(string Name, string MediaType, byte[] Data);

    public async Task RunAsync(string userText, RouteDecision route, string mode, IAgentHost host, CancellationToken ct, IReadOnlyList<ImageInput>? images = null)
    {
        _images = images is { Count: > 0 } ? images : null;
        if (_pendingNotes.Count > 0)
        {
            userText = "[Notes from the editor]\n" + string.Join("\n", _pendingNotes) + "\n\n" + userText;
            _pendingNotes.Clear();
        }
        var model = ModelRef.Parse(route.Model);
        var provider = Providers.Find(model.Provider) ?? Providers.All[0];
        var kind = provider.IsAnthropic ? "anthropic" : "openai";
        ConversationModel = route.Model;

        // Sağlayıcı türü değiştiyse (ya da geçmişten açıldıysa) geçmişi düz dökümden yeniden kur
        if (_historyKind != kind) RebuildHistory(kind);
        _plain.Add(("user", _images is null ? userText : userText + "\n\n[Attached images: " + string.Join(", ", _images.Select(i => i.Name)) + "]"));
        var reply = new StringBuilder();
        try
        {
            if (kind == "anthropic") await RunAnthropicAsync(userText, model.Id, route.Effort, mode, host, reply, ct);
            else await RunOpenAiAsync(userText, provider, model.Id, route.Effort, mode, host, reply, ct);
        }
        finally
        {
            if (reply.Length > 0) _plain.Add(("assistant", reply.ToString().Trim()));
        }
    }

    private void RebuildHistory(string kind)
    {
        _history.Clear();
        _oaiHistory.Clear();
        // Ardışık aynı rolleri birleştir; ilk mesaj kullanıcı olmalı
        var merged = new List<(string Role, string Text)>();
        foreach (var (role, text) in _plain)
        {
            if (merged.Count > 0 && merged[^1].Role == role) merged[^1] = (role, merged[^1].Text + "\n\n" + text);
            else if (merged.Count > 0 || role == "user") merged.Add((role, text));
        }
        foreach (var (role, text) in merged)
        {
            if (kind == "anthropic")
            {
                if (role == "user") _history.Add(new UserMessageParam { Content = text });
                else _history.Add(new AssistantMessageParam { Content = new List<ContentBlockParam> { new TextBlockParam { Text = text } } });
            }
            else _oaiHistory.Add(new JsonObject { ["role"] = role, ["content"] = text });
        }
        // Son mesaj kullanıcıysa (cevapsız kalmış) ve yeni kullanıcı mesajı gelecekse sırayı bozmasın
        if (merged.Count > 0 && merged[^1].Role == "user")
        {
            if (kind == "anthropic") _history.Add(new AssistantMessageParam { Content = new List<ContentBlockParam> { new TextBlockParam { Text = "(no reply)" } } });
            else _oaiHistory.Add(new JsonObject { ["role"] = "assistant", ["content"] = "(no reply)" });
        }
        _historyKind = kind;
    }

    // =====================================================================================
    // Anthropic (SDK)
    // =====================================================================================
    private async Task RunAnthropicAsync(string userText, string modelId, string effort, string mode, IAgentHost host, StringBuilder reply, CancellationToken ct)
    {
        if (_images is null) _history.Add(new UserMessageParam { Content = userText });
        else
        {
            var parts = new List<ContentBlockParam>();
            foreach (var im in _images)
                parts.Add(new ImageBlockParam { Source = new Base64ImageSource { Data = Convert.ToBase64String(im.Data), MediaType = im.MediaType == "image/png" ? MediaType.ImagePng : MediaType.ImageJpeg } });
            parts.Add(new TextBlockParam { Text = userText });
            _history.Add(new UserMessageParam { Content = parts });
        }

        // API key ayarlarda yoksa SDK; ANTHROPIC_API_KEY ortam değişkenini veya `ant auth login` profilini kullanır.
        var client = ModelCatalog.CreateClient(_settings);
        var system = BuildSystemPrompt(mode);
        bool showThinking = _settings.ShowThinking;
        int maxSteps = !_settings.LimitSteps || _settings.MaxSteps <= 0 ? int.MaxValue : _settings.MaxSteps; // sınır kapalı = sınırsız

        for (int step = 0; step < maxSteps; step++)
        {
            ct.ThrowIfCancellationRequested();

            var blocks = new SortedDictionary<long, BlockAcc>();
            string stop = "";
            string refusalInfo = "";
            long inTokens = 0, cached = 0, outTokens = 0;

            try
            {
                var parameters = new MessageCreateParams
                {
                    Model = modelId,
                    MaxTokens = 64000,
                    System = system,
                    Thinking = new ThinkingConfigAdaptive { Display = showThinking ? Display.Summarized : Display.Omitted },
                    OutputConfig = effort.Length > 0 ? new OutputConfig { Effort = EffortValue(effort) } : null,
                    CacheControl = new CacheControlEphemeral(),
                    Tools = ToolDefs,
                    Messages = [.. _history],
                };

                await foreach (RawMessageStreamEvent ev in client.Messages.CreateStreaming(parameters, ct))
                {
                    if (ev.TryPickStart(out var begin))
                    {
                        var u = begin.Message.Usage;
                        cached = u.CacheReadInputTokens ?? 0;
                        inTokens = u.InputTokens + cached + (u.CacheCreationInputTokens ?? 0);
                    }
                    else if (ev.TryPickContentBlockStart(out var start))
                    {
                        var acc = new BlockAcc();
                        var cb = start.ContentBlock;
                        if (cb.TryPickText(out var t)) { acc.Type = "text"; acc.Text.Append(t.Text); }
                        else if (cb.TryPickThinking(out var th))
                        {
                            acc.Type = "thinking";
                            acc.Text.Append(th.Thinking);
                            acc.Signature = th.Signature ?? "";
                            if (showThinking)
                            {
                                acc.ThinkItem = new ThinkingChatItem { Text = th.Thinking ?? "" };
                                host.AddItem(acc.ThinkItem);
                            }
                        }
                        else if (cb.TryPickRedactedThinking(out var rt)) { acc.Type = "redacted"; acc.RedactedData = rt.Data; }
                        else if (cb.TryPickToolUse(out var tu))
                        {
                            acc.Type = "tool_use";
                            acc.Id = tu.ID;
                            acc.Name = tu.Name;
                            acc.ToolItem = Describe(tu.ID, tu.Name);
                            host.AddItem(acc.ToolItem);
                        }
                        blocks[start.Index] = acc;
                    }
                    else if (ev.TryPickContentBlockDelta(out var d))
                    {
                        if (!blocks.TryGetValue(d.Index, out var acc)) continue;
                        if (d.Delta.TryPickText(out var td))
                        {
                            acc.Text.Append(td.Text);
                            if (acc.TextItem is null && acc.Text.ToString().Trim().Length > 0)
                            {
                                acc.TextItem = new AssistantChatItem();
                                host.AddItem(acc.TextItem);
                            }
                            if (acc.TextItem != null) acc.TextItem.Text = acc.Text.ToString().TrimStart();
                        }
                        else if (d.Delta.TryPickThinking(out var thd))
                        {
                            acc.Text.Append(thd.Thinking);
                            if (acc.ThinkItem != null) acc.ThinkItem.Text = acc.Text.ToString().Trim();
                        }
                        else if (d.Delta.TryPickSignature(out var sd))
                        {
                            acc.Signature += sd.Signature;
                        }
                        else if (d.Delta.TryPickInputJson(out var jd))
                        {
                            acc.Json.Append(jd.PartialJson);
                            if (acc.ToolItem != null && acc.Json.Length - acc.LastPreviewLen > 80)
                            {
                                acc.LastPreviewLen = acc.Json.Length;
                                PreviewPartial(acc.ToolItem, acc.Json.ToString());
                            }
                        }
                    }
                    else if (ev.TryPickContentBlockStop(out var bs))
                    {
                        if (blocks.TryGetValue(bs.Index, out var acc))
                        {
                            if (acc.ThinkItem != null) acc.ThinkItem.IsActive = false;
                            if (acc.ToolItem != null) PreviewPartial(acc.ToolItem, acc.Json.ToString());
                        }
                    }
                    else if (ev.TryPickDelta(out var md))
                    {
                        outTokens = md.Usage.OutputTokens;
                        if (md.Delta.StopReason is { } sr) stop = sr.ToString() ?? "";
                        if (md.Delta.StopDetails is { } det) refusalInfo = $" ({det.Category}: {det.Explanation})";
                    }
                }
            }
            catch (AnthropicRateLimitException ex)
            {
                MarkAbandoned(blocks.Values);
                host.AddItem(new NoticeChatItem { IsError = true, Text = "Rate limit: " + ex.Message });
                return;
            }
            catch (AnthropicApiException ex)
            {
                MarkAbandoned(blocks.Values);
                host.AddItem(new NoticeChatItem { IsError = true, Text = L.T("API hatası: ") + ex.Message });
                return;
            }
            catch (OperationCanceledException)
            {
                MarkAbandoned(blocks.Values);
                throw;
            }

            if (inTokens > 0) host.OnUsage(new TokenUsage(inTokens, cached, outTokens));
            foreach (var b in blocks.Values) if (b.ThinkItem != null) b.ThinkItem.IsActive = false;
            foreach (var b in blocks.Values) if (b.Type == "text" && b.Text.Length > 0) reply.Append(b.Text).Append("\n\n");
            stop = stop.ToLowerInvariant();

            // Refusal: bu turun tool'ları asla çalıştırılmaz.
            if (stop.Contains("refusal"))
            {
                MarkAbandoned(blocks.Values);
                host.AddItem(new NoticeChatItem { IsError = true, Text = L.T("Model bu isteği reddetti") + refusalInfo });
                return;
            }

            // Asistan mesajını yeniden kur
            var assistantContent = new List<ContentBlockParam>();
            var toolCalls = new List<(BlockAcc acc, IReadOnlyDictionary<string, JsonElement>? input, string raw)>();
            foreach (var acc in blocks.Values)
            {
                switch (acc.Type)
                {
                    case "text":
                        if (acc.Text.Length > 0) assistantContent.Add(new TextBlockParam { Text = acc.Text.ToString() });
                        break;
                    case "thinking":
                        assistantContent.Add(new ThinkingBlockParam { Thinking = acc.Text.ToString(), Signature = acc.Signature });
                        break;
                    case "redacted":
                        assistantContent.Add(new RedactedThinkingBlockParam { Data = acc.RedactedData });
                        break;
                    case "tool_use":
                        var raw = acc.Json.Length == 0 ? "{}" : acc.Json.ToString();
                        var input = TryParse(raw);
                        assistantContent.Add(new ToolUseBlockParam
                        {
                            ID = acc.Id,
                            Name = acc.Name,
                            Input = input ?? new Dictionary<string, JsonElement>(),
                        });
                        toolCalls.Add((acc, input, raw));
                        break;
                }
            }

            if (toolCalls.Count == 0)
            {
                if (assistantContent.Count > 0) _history.Add(new AssistantMessageParam { Content = assistantContent });
                if (stop.Contains("max_tokens"))
                    host.AddItem(new NoticeChatItem { IsError = true, Text = L.T("Yanıt max_tokens sınırında kesildi. 'devam et' yazabilirsin.") });
                return;
            }

            // Tool'ları çalıştır; asistan mesajı + sonuçlar birlikte eklenir ki geçmiş tutarlı kalsın.
            var results = new List<ContentBlockParam>();
            bool truncated = stop.Contains("max_tokens");
            bool cancelled = false;
            foreach (var (acc, input, raw) in toolCalls)
            {
                var (output, isError, wasCancelled) = await RunToolCall(acc.ToolItem!, input, raw, truncated, cancelled, mode, host, ct);
                cancelled |= wasCancelled;
                if (!isError && acc.ToolItem?.ImagePng is { } img)
                    results.Add(new ToolResultBlockParam
                    {
                        ToolUseID = acc.Id,
                        Content = new List<Block>
                        {
                            new TextBlockParam { Text = output },
                            new ImageBlockParam { Source = new Base64ImageSource { Data = Convert.ToBase64String(img), MediaType = MediaType.ImageJpeg } },
                        },
                    });
                else
                    results.Add(new ToolResultBlockParam { ToolUseID = acc.Id, Content = output, IsError = isError });
            }

            _history.Add(new AssistantMessageParam { Content = assistantContent });
            _history.Add(new UserMessageParam { Content = results });

            if (cancelled) throw new OperationCanceledException(ct);
        }

        host.AddItem(new NoticeChatItem { IsError = true, Text = L.F("{0} adım sınırına ulaşıldı, durduruldu. Ayarlar > Agent'tan artırabilir ya da 'devam et' yazabilirsin.", maxSteps) });
    }

    // =====================================================================================
    // OpenAI uyumlu sağlayıcılar (OpenRouter, OpenAI, Gemini, DeepSeek, xAI, Groq, Mistral, Ollama, özel)
    // =====================================================================================
    private sealed class CallAcc
    {
        public string Id = "", Name = "";
        public readonly StringBuilder Args = new();
        public ToolChatItem? Item;
        public int LastPreviewLen;
    }

    /// <summary>Geçmişteki image_url parçalarını "[image omitted]" metniyle değiştirir; bir şey çıkardıysa true.</summary>
    private bool StripOaiImages()
    {
        bool any = false;
        foreach (var m in _oaiHistory)
        {
            if (m["content"] is not JsonArray parts) continue;
            for (int i = 0; i < parts.Count; i++)
                if (parts[i] is JsonObject p && (string?)p["type"] == "image_url")
                {
                    parts[i] = new JsonObject { ["type"] = "text", ["text"] = "[image omitted: this model does not accept images]" };
                    any = true;
                }
        }
        return any;
    }

    private static string OaiEffort(string e) => e switch { "low" => "low", "medium" => "medium", _ => "high" };

    private async Task RunOpenAiAsync(string userText, ProviderDef provider, string modelId, string effort, string mode, IAgentHost host, StringBuilder reply, CancellationToken ct)
    {
        if (_images is null) _oaiHistory.Add(new JsonObject { ["role"] = "user", ["content"] = userText });
        else
        {
            var parts = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = userText } };
            foreach (var im in _images)
                parts.Add(new JsonObject { ["type"] = "image_url", ["image_url"] = new JsonObject { ["url"] = $"data:{im.MediaType};base64," + Convert.ToBase64String(im.Data) } });
            _oaiHistory.Add(new JsonObject { ["role"] = "user", ["content"] = parts });
        }

        var url = Providers.BaseUrl(_settings, provider) + "/chat/completions";
        var key = Providers.Key(_settings, provider);
        var system = BuildSystemPrompt(mode);
        var tools = ToolExecutor.OpenAiDefinitions();
        bool showThinking = _settings.ShowThinking;
        int maxSteps = !_settings.LimitSteps || _settings.MaxSteps <= 0 ? int.MaxValue : _settings.MaxSteps; // sınır kapalı = sınırsız

        for (int step = 0; step < maxSteps; step++)
        {
            ct.ThrowIfCancellationRequested();

            var messages = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = system } };
            foreach (var m in _oaiHistory) messages.Add(m.DeepClone());
            var body = new JsonObject
            {
                ["model"] = modelId,
                ["stream"] = true,
                ["messages"] = messages,
                ["tools"] = tools.DeepClone(),
                ["tool_choice"] = mode == "write" ? "none" : "auto",
            };
            if (!_noUsage.Contains(url)) body["stream_options"] = new JsonObject { ["include_usage"] = true };
            if (provider.Id == "openrouter") body["usage"] = new JsonObject { ["include"] = true };
            // Düşünme seviyesi sadece model destekliyorsa (effort boş değilse) gönderilir
            if (effort.Length > 0)
            {
                if (provider.Id == "openrouter") body["reasoning"] = new JsonObject { ["effort"] = OaiEffort(effort) };
                else body["reasoning_effort"] = effort; // effort zaten modelin desteklediği seviyeye sıkıştırıldı
            }

            var text = new StringBuilder();
            var think = new StringBuilder();
            AssistantChatItem? textItem = null;
            ThinkingChatItem? thinkItem = null;
            var calls = new SortedDictionary<int, CallAcc>();
            string finish = "";
            TokenUsage? usage = null;

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
                };
                if (key.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                if (provider.Id == "openrouter") req.Headers.TryAddWithoutValidation("X-Title", "ForkCode");
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

                using var res = await StreamHttp.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                if (!res.IsSuccessStatusCode)
                {
                    var err = await res.Content.ReadAsStringAsync(ct);
                    // stream_options tanımayan sunucu: token sayısı olmadan devam
                    if ((int)res.StatusCode is 400 or 422 && err.Contains("stream_options") && _noUsage.Add(url)) { step--; continue; }
                    // Model resim almıyorsa resimleri çıkarıp bir kez daha dene
                    if ((int)res.StatusCode is 400 or 415 or 422 && err.Contains("image", StringComparison.OrdinalIgnoreCase) && StripOaiImages())
                    {
                        host.AddItem(new NoticeChatItem { Text = L.T("Bu model resim desteklemiyor; resimler çıkarılıp sadece metin gönderildi. Resim için görsel destekli bir model seç.") });
                        step--;
                        continue;
                    }
                    host.AddItem(new NoticeChatItem { IsError = true, Text = L.F("{0} hatası ({1}): {2}", provider.Name, (int)res.StatusCode, ErrorText(err)) });
                    return;
                }

                using var stream = await res.Content.ReadAsStreamAsync(ct);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (await reader.ReadLineAsync(ct) is { } line)
                {
                    if (!line.StartsWith("data:")) continue;
                    var payload = line[5..].Trim();
                    if (payload == "[DONE]") break;
                    if (payload.Length == 0) continue;

                    JsonNode? node;
                    try { node = JsonNode.Parse(payload); } catch (JsonException) { continue; }
                    if (node?["error"] is { } errNode)
                    {
                        host.AddItem(new NoticeChatItem { IsError = true, Text = L.F("{0} hatası: {1}", provider.Name, errNode["message"]?.ToString() ?? errNode.ToJsonString()) });
                        MarkAbandoned(calls.Values);
                        if (thinkItem != null) thinkItem.IsActive = false;
                        return;
                    }
                    usage = TokenUsage.FromOpenAi(node?["usage"]) ?? usage;
                    if (node?["choices"] is not JsonArray choices || choices.Count == 0) continue;
                    var choice = choices[0]!;
                    if (choice["finish_reason"] is JsonValue fr && fr.TryGetValue<string>(out var f) && f != null) finish = f;
                    var delta = choice["delta"];
                    if (delta is null) continue;

                    // Düşünce (OpenRouter "reasoning", DeepSeek "reasoning_content")
                    var rs = Str(delta["reasoning"]) ?? Str(delta["reasoning_content"]);
                    if (!string.IsNullOrEmpty(rs))
                    {
                        think.Append(rs);
                        if (showThinking)
                        {
                            if (thinkItem is null) { thinkItem = new ThinkingChatItem(); host.AddItem(thinkItem); }
                            thinkItem.Text = think.ToString().Trim();
                        }
                    }

                    var content = Str(delta["content"]);
                    if (!string.IsNullOrEmpty(content))
                    {
                        if (thinkItem != null) thinkItem.IsActive = false;
                        text.Append(content);
                        if (textItem is null && text.ToString().Trim().Length > 0) { textItem = new AssistantChatItem(); host.AddItem(textItem); }
                        if (textItem != null) textItem.Text = text.ToString().TrimStart();
                    }

                    if (delta["tool_calls"] is JsonArray tcs)
                    {
                        if (thinkItem != null) thinkItem.IsActive = false;
                        foreach (var tc in tcs)
                        {
                            if (tc is null) continue;
                            int idx = tc["index"] is JsonValue iv && iv.TryGetValue<int>(out var ii) ? ii : calls.Count;
                            if (!calls.TryGetValue(idx, out var acc)) calls[idx] = acc = new CallAcc();
                            if (Str(tc["id"]) is { Length: > 0 } id) acc.Id = id;
                            var fn = tc["function"];
                            if (Str(fn?["name"]) is { Length: > 0 } nm) acc.Name += nm;
                            if (Str(fn?["arguments"]) is { } a) acc.Args.Append(a);
                            if (acc.Item is null && acc.Name.Length > 0)
                            {
                                acc.Item = Describe(acc.Id, acc.Name);
                                host.AddItem(acc.Item);
                            }
                            if (acc.Item != null && acc.Args.Length - acc.LastPreviewLen > 80)
                            {
                                acc.LastPreviewLen = acc.Args.Length;
                                PreviewPartial(acc.Item, acc.Args.ToString());
                            }
                        }
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                MarkAbandoned(calls.Values);
                if (thinkItem != null) thinkItem.IsActive = false;
                host.AddItem(new NoticeChatItem { IsError = true, Text = L.F("{0} bağlantı hatası: {1}", provider.Name, ex.Message) });
                return;
            }
            catch (OperationCanceledException)
            {
                MarkAbandoned(calls.Values);
                if (thinkItem != null) thinkItem.IsActive = false;
                throw;
            }

            if (usage is { Input: > 0 }) host.OnUsage(usage);
            if (thinkItem != null) thinkItem.IsActive = false;
            if (text.Length > 0) reply.Append(text).Append("\n\n");

            var assistant = new JsonObject { ["role"] = "assistant", ["content"] = text.Length > 0 ? text.ToString() : null };
            if (calls.Count == 0)
            {
                if (text.Length > 0) _oaiHistory.Add(assistant);
                if (finish == "length") host.AddItem(new NoticeChatItem { IsError = true, Text = L.T("Yanıt uzunluk sınırında kesildi. 'devam et' yazabilirsin.") });
                else if (text.Length == 0) host.AddItem(new NoticeChatItem { Text = L.T("Model boş yanıt döndü.") });
                return;
            }

            var tcArr = new JsonArray();
            int n = 0;
            foreach (var acc in calls.Values)
            {
                if (acc.Id.Length == 0) acc.Id = $"call_{step}_{n}";
                n++;
                acc.Item ??= Describe(acc.Id, acc.Name.Length > 0 ? acc.Name : "unknown");
                if (acc.Item.ToolUseId.Length == 0) { /* id sonradan geldi; UI için önemsiz */ }
                PreviewPartial(acc.Item, acc.Args.ToString());
                tcArr.Add(new JsonObject
                {
                    ["id"] = acc.Id, ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = acc.Name, ["arguments"] = acc.Args.Length == 0 ? "{}" : acc.Args.ToString() },
                });
            }
            assistant["tool_calls"] = tcArr;
            _oaiHistory.Add(assistant);

            bool truncated = finish == "length";
            bool cancelled = false;
            foreach (var acc in calls.Values)
            {
                var raw = acc.Args.Length == 0 ? "{}" : acc.Args.ToString();
                var (output, _, wasCancelled) = await RunToolCall(acc.Item!, TryParse(raw), raw, truncated, cancelled, mode, host, ct);
                cancelled |= wasCancelled;
                _oaiHistory.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = acc.Id, ["content"] = output });
            }
            // OpenAI uyumlu API'lerde tool mesajı resim taşıyamaz: ekran görüntülerini ardından kullanıcı mesajı olarak ekle
            var shots = calls.Values.Where(c => c.Item?.ImagePng != null).ToList();
            if (shots.Count > 0)
            {
                var parts = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = "[Screenshot result of the tool call above]" } };
                foreach (var c in shots)
                    parts.Add(new JsonObject
                    {
                        ["type"] = "image_url",
                        ["image_url"] = new JsonObject { ["url"] = "data:image/jpeg;base64," + Convert.ToBase64String(c.Item!.ImagePng!) },
                    });
                _oaiHistory.Add(new JsonObject { ["role"] = "user", ["content"] = parts });
            }
            if (cancelled) throw new OperationCanceledException(ct);
        }

        host.AddItem(new NoticeChatItem { IsError = true, Text = L.F("{0} adım sınırına ulaşıldı, durduruldu. Ayarlar > Agent'tan artırabilir ya da 'devam et' yazabilirsin.", maxSteps) });
    }

    private static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static string ErrorText(string body)
    {
        try
        {
            var n = JsonNode.Parse(body);
            var m = n?["error"]?["message"]?.ToString() ?? n?["message"]?.ToString() ?? n?["error"]?.ToString();
            if (!string.IsNullOrEmpty(m)) return m;
        }
        catch { }
        return body.Length > 300 ? body[..300] + "…" : body;
    }

    // =====================================================================================
    // Ortak: araç çalıştırma
    // =====================================================================================
    private async Task<(string Output, bool IsError, bool Cancelled)> RunToolCall(ToolChatItem item, IReadOnlyDictionary<string, JsonElement>? input, string raw,
        bool truncated, bool cancelled, string mode, IAgentHost host, CancellationToken ct)
    {
        if (cancelled || ct.IsCancellationRequested)
        {
            item.State = ToolState.Failed;
            return ("Cancelled by user.", true, true);
        }
        if (truncated)
        {
            item.State = ToolState.Failed;
            item.Output = L.T("Yanıt sınırda kesildi, araç çalıştırılmadı.");
            return ("Your output hit the token limit before this tool input was complete, so it was not run. Split the work into smaller steps (e.g. several edit_file calls instead of one huge write_file).", true, false);
        }
        if (input is null)
        {
            item.State = ToolState.Failed;
            item.Output = L.T("Geçersiz JSON girdisi");
            return (JsonSerializer.Serialize(new Dictionary<string, string> { ["INVALID_JSON"] = raw }), true, false);
        }
        if (mode != "agent" && (mode == "write" || !ToolExecutor.ReadOnlyTools.Contains(item.ToolName)))
        {
            item.State = ToolState.Denied;
            item.Output = L.F("{0} modunda bu araç kapalı.", AgentModes.Name(mode));
            return ($"The tool '{item.ToolName}' is not available in {mode} mode. Do not modify files or run commands; " +
                    (mode == "plan" ? "describe the change in your plan instead." : "answer in text instead."), true, false);
        }
        var (output, isError) = await ExecuteToolAsync(item, input, host, ct);
        return (output, isError, false);
    }

    private static void MarkAbandoned(IEnumerable<BlockAcc> blocks)
    {
        foreach (var b in blocks)
        {
            if (b.ThinkItem != null) b.ThinkItem.IsActive = false;
            if (b.ToolItem is { IsBusy: true } t) t.State = ToolState.Failed;
        }
    }

    private static void MarkAbandoned(IEnumerable<CallAcc> calls)
    {
        foreach (var c in calls) if (c.Item is { IsBusy: true } t) t.State = ToolState.Failed;
    }

    private static IReadOnlyDictionary<string, JsonElement>? TryParse(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        }
        catch (JsonException) { return null; }
    }

    // Kısmi JSON'dan "path"/"command"/"pattern" gibi alanları canlı göster
    private static readonly Regex StrField = new("\"(path|command|pattern|app|keys)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
    private static readonly Regex ContentStart = new("\"(content|new_string)\"\\s*:\\s*\"", RegexOptions.Compiled);

    private static void PreviewPartial(ToolChatItem item, string json)
    {
        var m = StrField.Match(json);
        if (m.Success)
        {
            try { item.Detail = JsonSerializer.Deserialize<string>("\"" + m.Groups[2].Value + "\"") ?? item.Detail; }
            catch { item.Detail = m.Groups[2].Value; }
        }
        var c = ContentStart.Match(json);
        if (c.Success && item.State == ToolState.Streaming)
        {
            int lines = 1;
            for (int i = c.Index + c.Length; i < json.Length - 1; i++)
                if (json[i] == '\\' && json[i + 1] == 'n') lines++;
            item.Verb = item.ToolName == "write_file" ? L.F("Yazıyor · {0} satır", lines) : L.F("Düzenliyor · {0} satır", lines);
        }
    }

    private async Task<(string output, bool isError)> ExecuteToolAsync(ToolChatItem item, IReadOnlyDictionary<string, JsonElement> input, IAgentHost host, CancellationToken ct)
    {
        try
        {
            string? rel = item.ToolName is "read_file" or "write_file" or "edit_file" or "delete_file"
                ? _tools.Rel(_tools.Resolve(ToolExecutor.Require(input, "path"))) : null;
            bool needsApproval = Approvals.Needed(host.Approval, item.ToolName, rel);

            // Onaydan önce diff'i göster ki kullanıcı neyi onayladığını görsün
            string? path = null, before = null, after = null;
            System.Text.Encoding? encoding = null;
            if (item.ToolName is "write_file" or "edit_file" or "delete_file")
            {
                path = _tools.Resolve(ToolExecutor.Require(input, "path"));
                item.FullPath = path;
                item.HadOriginal = File.Exists(path);
                if (item.HadOriginal) (before, encoding) = TextFile.Read(path);
                item.OriginalEncoding = encoding;
                item.OriginalContent = before;
                after = item.ToolName switch
                {
                    "write_file" => TextFile.MatchLineEndings(ToolExecutor.Require(input, "content"), before),
                    "edit_file" => _tools.PreviewEdit(before ?? throw new ToolException($"File not found: {Rel(path)}"),
                                     ToolExecutor.Require(input, "old_string"), ToolExecutor.Require(input, "new_string")),
                    _ => ""
                };
                var (lines, add, del) = DiffBuilder.Build(before, after);
                item.Diff = lines;
                item.Added = add;
                item.Removed = del;
                item.IsExpanded = _settings.AutoExpandEdits;
            }

            // Tek satırlık özet uzun komutu keser; neyi onayladığı eksiksiz görünsün
            var full = needsApproval ? item.ToolName switch
            {
                "run_command" => ToolExecutor.GetStr(input, "command"),
                "type_text" => ToolExecutor.GetStr(input, "text"),
                "press_keys" => ToolExecutor.GetStr(input, "keys"),
                "focus_window" => ToolExecutor.GetStr(input, "app"),
                "screenshot" => ToolExecutor.GetStr(input, "app") is { Length: > 0 } a ? a : L.T("tam ekran"),
                "mouse_click" or "scroll" => string.Join(", ", input.Select(p => $"{p.Key}: {p.Value}")),
                _ => null,
            } : null;
            if (full != null) { item.Output = full; item.IsExpanded = true; }

            if (needsApproval && !await item.RequestApprovalAsync(ct))
            {
                item.State = ToolState.Denied;
                return ("The user rejected this action. Ask them how to proceed or try another approach.", true);
            }

            if (full != null) { item.Output = ""; item.IsExpanded = false; }
            item.State = ToolState.Running;
            string result;
            switch (item.ToolName)
            {
                case "list_dir":
                    result = _tools.ListDir(ToolExecutor.GetStr(input, "path") ?? ".", ToolExecutor.GetInt(input, "depth") ?? 1);
                    break;
                case "read_file":
                    result = _tools.ReadFile(ToolExecutor.Require(input, "path"), ToolExecutor.GetInt(input, "start_line"), ToolExecutor.GetInt(input, "end_line"));
                    break;
                case "write_file":
                case "edit_file":
                    Directory.CreateDirectory(Path.GetDirectoryName(path!)!);
                    TextFile.Write(path!, after!, encoding);
                    result = $"{(item.ToolName == "write_file" ? (item.HadOriginal ? "Overwrote" : "Created") : "Edited")} {Rel(path!)} (+{item.Added} -{item.Removed} lines).";
                    host.OnFileChanged(path!);
                    break;
                case "delete_file":
                    if (!item.HadOriginal) throw new ToolException($"File not found: {Rel(path!)}");
                    File.Delete(path!);
                    result = $"Deleted {Rel(path!)}.";
                    host.OnFileChanged(path!);
                    break;
                case "search":
                    result = _tools.Search(ToolExecutor.Require(input, "pattern"), ToolExecutor.GetStr(input, "path"), ToolExecutor.GetStr(input, "file_glob"));
                    break;
                case "run_command":
                {
                    var cmd = ToolExecutor.Require(input, "command");
                    host.AppendTerminal($"> {cmd}");
                    var live = new StringBuilder();
                    result = await _tools.RunCommandAsync(cmd, ToolExecutor.GetInt(input, "timeout_seconds") ?? 120, line =>
                    {
                        host.AppendTerminal(line);
                        lock (live) { live.AppendLine(line); if (live.Length < 20_000) item.Output = live.ToString(); }
                    }, ct, _settings.Shell);
                    host.OnFileChanged(_tools.Root);
                    break;
                }
                case "screenshot":
                {
                    var app = ToolExecutor.GetStr(input, "app");
                    item.Detail = string.IsNullOrWhiteSpace(app) ? L.T("tam ekran") : app!;
                    var shot = await Task.Run(() => ComputerUse.Screenshot(app), ct);
                    item.ImagePng = shot.Jpeg;
                    item.Image = shot.Preview;
                    item.Verb = L.T("Ekran görüntüsü aldı");
                    result = shot.Description;
                    break;
                }
                case "list_windows":
                    result = await Task.Run(ComputerUse.ListWindows, ct);
                    break;
                case "notify_user":
                {
                    var msg = ToolExecutor.Require(input, "message").Trim();
                    item.Detail = msg;
                    host.AddItem(new AssistantChatItem { Text = msg, IsNote = true });
                    result = "Shown to the user. Continue with the task.";
                    break;
                }
                case "focus_window":
                {
                    var app = ToolExecutor.Require(input, "app");
                    item.Detail = app;
                    result = await Task.Run(() => ComputerUse.Focus(app), ct);
                    break;
                }
                case "mouse_click":
                {
                    int x = ToolExecutor.RequireInt(input, "x"), y = ToolExecutor.RequireInt(input, "y");
                    var btn = ToolExecutor.GetStr(input, "button") ?? "left";
                    bool dbl = ToolExecutor.GetBool(input, "double_click");
                    item.Detail = $"{x}, {y}" + (btn != "left" ? $" · {btn}" : "") + (dbl ? L.T(" · çift") : "");
                    result = await Task.Run(() => ComputerUse.Click(x, y, btn, dbl), ct);
                    break;
                }
                case "type_text":
                {
                    var text = ToolExecutor.Require(input, "text");
                    item.Detail = text.Length > 60 ? text[..60] + "…" : text;
                    result = await Task.Run(() => ComputerUse.Type(text), ct);
                    break;
                }
                case "press_keys":
                {
                    var keys = ToolExecutor.Require(input, "keys");
                    item.Detail = keys;
                    result = await Task.Run(() => ComputerUse.PressKeys(keys), ct);
                    break;
                }
                case "scroll":
                {
                    int x = ToolExecutor.RequireInt(input, "x"), y = ToolExecutor.RequireInt(input, "y");
                    var dir = ToolExecutor.Require(input, "direction");
                    int amount = ToolExecutor.GetInt(input, "amount") ?? 3;
                    item.Detail = $"{dir} · {x}, {y}";
                    result = await Task.Run(() => ComputerUse.Scroll(x, y, dir, amount), ct);
                    break;
                }
                default:
                    throw new ToolException($"Unknown tool: {item.ToolName}");
            }

            if (item.Kind != ToolKind.Edit && item.ToolName != "screenshot") item.Output = result;
            item.Verb = item.ToolName switch
            {
                "write_file" => item.HadOriginal ? L.T("Yeniden yazdı") : L.T("Oluşturdu"),
                "edit_file" => L.T("Düzenledi"),
                "delete_file" => L.T("Sildi"),
                "run_command" => L.T("Çalıştırdı"),
                _ => item.Verb
            };
            item.State = ToolState.Done;
            return (result, false);
        }
        catch (OperationCanceledException)
        {
            item.State = ToolState.Failed;
            item.Output = L.T("İptal edildi.");
            return ("Cancelled by user.", true);
        }
        catch (Exception ex) when (ex is ToolException or IOException or UnauthorizedAccessException)
        {
            item.State = ToolState.Failed;
            item.Output = ex.Message;
            item.Diff = null;
            return ("Error: " + ex.Message, true);
        }
    }

    private string Rel(string full) => _tools.Rel(full);

    private static ToolChatItem Describe(string id, string name) => name switch
    {
        "list_dir" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.List, Verb = L.T("Listeledi") },
        "read_file" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Read, Verb = L.T("Okudu") },
        "write_file" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Edit, Verb = L.T("Yazıyor") },
        "edit_file" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Edit, Verb = L.T("Düzenliyor") },
        "delete_file" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Edit, Verb = L.T("Siliyor") },
        "search" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Search, Verb = L.T("Aradı") },
        "run_command" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Command, Verb = L.T("Çalıştırıyor") },
        "screenshot" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Ekrana bakıyor") },
        "list_windows" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Pencereleri listeledi") },
        "focus_window" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Öne getirdi") },
        "mouse_click" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Tıkladı") },
        "type_text" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Yazdı") },
        "press_keys" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Tuşa bastı") },
        "scroll" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Screen, Verb = L.T("Kaydırdı") },
        "notify_user" => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Other, Verb = L.T("Bildirdi") },
        _ => new() { ToolUseId = id, ToolName = name, Kind = ToolKind.Other, Verb = name },
    };
}
