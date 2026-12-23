using System.Collections.ObjectModel;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Models;

namespace ForkCode.Services;

/// <param name="Ref">"sağlayıcı:model" (Anthropic için sadece model id)</param>
/// <param name="Vendor">Modeli yapan şirket (logo için): anthropic, openai, google, meta...</param>
/// <param name="Efforts">Modelin desteklediği düşünme seviyeleri (endpoint'ten); boş = ayarlanamaz.</param>
public sealed record ModelInfo(string Ref, string Id, string DisplayName, string Provider, string Vendor, string[]? Efforts = null)
{
    public override string ToString() => DisplayName;
    public string[] EffortLevels => Efforts ?? [];
}

/// <summary>
/// Tüm sağlayıcıların model listesi. Anthropic için Models API (SDK), diğerleri için OpenAI uyumlu GET /models.
/// Key'i olmayan sağlayıcılar atlanır; bağlanamayan sağlayıcının hatası Status'ta durur.
/// </summary>
public static class ModelCatalog
{
    public static readonly string[] AllEfforts = ["low", "medium", "high", "xhigh", "max"];
    private static readonly string[] BasicEfforts = ["low", "medium", "high"];

    private static readonly ModelInfo[] AnthropicDefaults =
    [
        new("claude-opus-5-5", "claude-opus-5-5", "Claude Opus 5.5", "anthropic", "anthropic", AllEfforts),
        new("claude-sonnet-5-5", "claude-sonnet-5-5", "Claude Sonnet 5.5", "anthropic", "anthropic", AllEfforts),
        new("claude-haiku-5-5", "claude-haiku-5-5", "Claude Haiku 5.5", "anthropic", "anthropic", AllEfforts),
        new("claude-fable-5-2", "claude-fable-5-2", "Claude Fable 5.2", "anthropic", "anthropic", AllEfforts),
    ];

    public static string EffortName(string e) => e switch
    {
        "low" => L.T("Düşük"), "medium" => L.T("Orta"), "high" => L.T("Yüksek"), "xhigh" => L.T("Çok yüksek"), "max" => L.T("Maksimum"), _ => e,
    };

    /// <summary>Modelin desteklediği seviyeler. Liste bilinmiyorsa (model kataloğda yok) sağlayıcıya göre tahmin.</summary>
    public static string[] EffortsFor(string modelRef)
    {
        if (Find(modelRef) is { } m) return m.EffortLevels;
        var r = ModelRef.Parse(modelRef);
        return GuessEfforts(r.Provider, r.Id, null);
    }

    /// <summary>İstenen seviye desteklenmiyorsa desteklenen en yakın (aşağı doğru) seviye; hiç yoksa "".</summary>
    public static string ClampEffort(string modelRef, string wanted)
    {
        var levels = EffortsFor(modelRef);
        if (levels.Length == 0) return "";
        if (levels.Contains(wanted)) return wanted;
        int w = Array.IndexOf(AllEfforts, wanted);
        return levels.Where(l => Array.IndexOf(AllEfforts, l) <= w).LastOrDefault() ?? levels[0];
    }

    private static string[] GuessEfforts(string provider, string id, System.Text.Json.JsonElement? entry)
    {
        var low = id.ToLowerInvariant();
        // Endpoint seviyeleri açıkça veriyorsa (NanoGPT vb: "reasoning_efforts": ["low",...,"max"]) onu kullan
        if (entry is { } d)
        {
            foreach (var key in new[] { "reasoning_efforts", "supported_reasoning_efforts", "reasoning_effort_levels" })
                if (d.TryGetProperty(key, out var re) && re.ValueKind == JsonValueKind.Array)
                {
                    var got = re.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null).ToHashSet();
                    var lv = AllEfforts.Where(got.Contains).ToArray();
                    if (lv.Length > 0) return lv;
                }
            if (d.TryGetProperty("capabilities", out var cap) && cap.ValueKind == JsonValueKind.Object
                && cap.TryGetProperty("reasoning", out var r) && r.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return r.ValueKind == JsonValueKind.True ? BasicEfforts : [];
            if (d.TryGetProperty("supported_parameters", out var sp0) && sp0.ValueKind == JsonValueKind.Array
                && sp0.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() is "reasoning" or "reasoning_effort"))
                return BasicEfforts;
        }
        switch (provider)
        {
            case "anthropic": return AllEfforts;
            case "openrouter":
                if (entry is { } e && e.TryGetProperty("supported_parameters", out var sp) && sp.ValueKind == JsonValueKind.Array)
                    return sp.EnumerateArray().Any(x => x.GetString() is "reasoning" or "reasoning_effort") ? BasicEfforts : [];
                return [];
            case "openai":
                return System.Text.RegularExpressions.Regex.IsMatch(low, @"^(o\d|gpt-5)") ? BasicEfforts : [];
            case "gemini":
                return low.Contains("gemini-2.5") || low.Contains("gemini-3") ? BasicEfforts : [];
            case "xai":
                return low.Contains("mini") ? ["low", "high"] : [];
            default:
                // Bilgi yoksa isimden: "...:thinking", "reasoner", "-r1", "qwq" gibi düşünen modeller
                return System.Text.RegularExpressions.Regex.IsMatch(low, @"think|reason|(^|[-/_])r1($|[-_:])|qwq|gpt-oss|magistral") ? BasicEfforts : [];
        }
    }

    public static ObservableCollection<ModelInfo> Models { get; } = new(AnthropicDefaults);

    /// <summary>Sağlayıcı id → durum metni ("42 model" / "Bağlanamadı: ...").</summary>
    public static Dictionary<string, string> Status { get; } = new();
    public static HashSet<string> Loaded { get; } = new();
    public static bool LoadedFromApi => Loaded.Contains("anthropic");
    public static string? LastError => Status.TryGetValue("anthropic", out var s) && s.StartsWith(L.T("Bağlanamadı")) ? s : null;
    public static event Action? Changed;

    internal static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static AnthropicClient CreateClient(AppSettings s) =>
        string.IsNullOrWhiteSpace(s.ApiKey) ? new AnthropicClient() : new AnthropicClient { ApiKey = s.ApiKey.Trim() };

    /// <summary>Ayarlanmış tüm sağlayıcıları paralel yenile.</summary>
    public static async Task RefreshAsync(AppSettings settings)
    {
        var tasks = Providers.All.Where(p => Providers.IsConfigured(settings, p)).Select(p => RefreshProviderAsync(settings, p, raise: false));
        await Task.WhenAll(tasks);
        Changed?.Invoke();
    }

    public static async Task RefreshProviderAsync(AppSettings settings, ProviderDef p, bool raise = true)
    {
        try
        {
            var list = p.IsAnthropic ? await FetchAnthropic(settings) : await FetchOpenAi(settings, p);
            Replace(p.Id, list);
            Loaded.Add(p.Id);
            Status[p.Id] = $"{list.Count} model";
        }
        catch (Exception ex)
        {
            Status[p.Id] = L.T("Bağlanamadı") + ": " + ex.Message;
            if (!p.IsAnthropic) Replace(p.Id, []);
        }
        if (raise) Changed?.Invoke();
    }

    /// <summary>Sağlayıcı kapatılınca/key silinince modellerini listeden çıkar.</summary>
    public static void Remove(string providerId)
    {
        if (providerId == "anthropic") return;
        Replace(providerId, []);
        Loaded.Remove(providerId);
        Status.Remove(providerId);
        Changed?.Invoke();
    }

    private static void Replace(string provider, List<ModelInfo> list)
    {
        void Do()
        {
            foreach (var m in Models.Where(m => m.Provider == provider).ToList()) Models.Remove(m);
            foreach (var m in list) Models.Add(m);
        }
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) Do(); else d.Invoke(Do);
    }

    private static async Task<List<ModelInfo>> FetchAnthropic(AppSettings s)
    {
        var page = await CreateClient(s).Models.List(new ModelListParams { Limit = 100 });
        var list = page.Items.Select(m => new ModelInfo(m.ID, m.ID, string.IsNullOrWhiteSpace(m.DisplayName) ? m.ID : m.DisplayName, "anthropic", "anthropic", AnthropicEfforts(m))).ToList();
        return list.Count > 0 ? list : [.. AnthropicDefaults];
    }

    /// <summary>Models API'nin capabilities.effort ağacından desteklenen seviyeler.</summary>
    private static string[] AnthropicEfforts(Anthropic.Models.Models.ModelInfo m)
    {
        try
        {
            var e = m.Capabilities?.Effort;
            if (e is null) return AllEfforts;
            if (!e.Supported) return [];
            var list = new List<string>();
            if (e.Low?.Supported == true) list.Add("low");
            if (e.Medium?.Supported == true) list.Add("medium");
            if (e.High?.Supported == true) list.Add("high");
            if (e.Xhigh?.Supported == true) list.Add("xhigh");
            if (e.Max?.Supported == true) list.Add("max");
            return list.ToArray();
        }
        catch { return AllEfforts; }
    }

    // Sohbet modeli olmayanları (embedding, ses, görsel üretimi...) ele
    private static readonly string[] NonChat = ["embed", "tts", "whisper", "dall-e", "moderation", "transcribe", "image-", "-image", "audio", "realtime", "rerank", "imagen", "veo", "speech", "babbage", "davinci", "sora", "aqa"];

    private static async Task<List<ModelInfo>> FetchOpenAi(AppSettings s, ProviderDef p)
    {
        var baseUrl = Providers.BaseUrl(s, p);
        if (baseUrl.Length == 0) throw new InvalidOperationException(L.T("Base URL boş."));
        var key = Providers.Key(s, p);
        async Task<(bool ok, int code, string body)> Get(string url)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (key.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var res = await Http.SendAsync(req);
            return (res.IsSuccessStatusCode, (int)res.StatusCode, await res.Content.ReadAsStringAsync());
        }
        // Bazı OpenAI uyumlu servisler (NanoGPT vb.) ?detailed=true ile düşünme seviyelerini de verir; desteklemeyen sunucu yok sayar ya da hata verir → düz istek
        (bool ok, int code, string body) r = (false, 0, "");
        if (!p.IsAnthropic && p.Id != "openrouter")
            try { r = await Get(baseUrl + "/models?detailed=true"); } catch { }
        if (!r.ok) r = await Get(baseUrl + "/models");
        var body = r.body;
        if (!r.ok) throw new HttpRequestException($"{r.code} {Short(body)}");

        using var doc = JsonDocument.Parse(body);
        var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement
                : doc.RootElement.TryGetProperty("data", out var d) ? d
                : doc.RootElement.TryGetProperty("models", out var m) ? m : default;
        var list = new List<ModelInfo>();
        if (arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in arr.EnumerateArray())
        {
            var id = e.TryGetProperty("id", out var i) ? i.GetString() : e.TryGetProperty("name", out var n2) ? n2.GetString() : null;
            if (string.IsNullOrEmpty(id)) continue;
            if (id.StartsWith("models/")) id = id[7..];
            var low = id.ToLowerInvariant();
            if (NonChat.Any(low.Contains)) continue;
            // OpenRouter araç çağırmayı desteklemeyen modelleri bildirir; agent için gerekli
            if (p.Id == "openrouter" && e.TryGetProperty("supported_parameters", out var sp) && sp.ValueKind == JsonValueKind.Array
                && !sp.EnumerateArray().Any(x => x.GetString() == "tools")) continue;
            var name = e.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String && p.Id == "openrouter" ? nm.GetString()! : Pretty(id);
            list.Add(new ModelInfo(p.Id + ":" + id, id, name, p.Id, VendorOf(id, p.Id), GuessEfforts(p.Id, id, e)));
        }
        return list.OrderBy(x => x.Vendor).ThenBy(x => x.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Short(string s) => s.Length > 160 ? s[..160] + "…" : s;

    /// <summary>"gpt-5-mini" → "GPT 5 Mini", "openai/gpt-5" → "GPT 5".</summary>
    private static string Pretty(string id)
    {
        var tail = id.Contains('/') ? id[(id.LastIndexOf('/') + 1)..] : id;
        var parts = tail.Split('-', '_', ':').Where(x => x.Length > 0).Select(w =>
            w.ToLowerInvariant() switch
            {
                "gpt" => "GPT", "glm" => "GLM", "ai" => "AI", "o1" or "o3" or "o4" => w.ToLowerInvariant(),
                _ => char.ToUpperInvariant(w[0]) + w[1..]
            });
        return string.Join(' ', parts);
    }

    public static string VendorOf(string id, string provider)
    {
        var s = id.ToLowerInvariant();
        if (s.Contains("claude") || s.StartsWith("anthropic/")) return "anthropic";
        if (s.StartsWith("openai/") || s.StartsWith("gpt") || s.Contains("/gpt") || s.StartsWith("chatgpt") || System.Text.RegularExpressions.Regex.IsMatch(s, @"(^|/)o\d")) return "openai";
        if (s.Contains("gemini") || s.Contains("gemma") || s.StartsWith("google/")) return "google";
        if (s.Contains("llama") || s.StartsWith("meta")) return "meta";
        if (s.Contains("mistral") || s.Contains("mixtral") || s.Contains("codestral") || s.Contains("devstral") || s.Contains("magistral") || s.Contains("pixtral") || s.Contains("ministral")) return "mistral";
        if (s.Contains("deepseek")) return "deepseek";
        if (s.Contains("grok") || s.StartsWith("x-ai/")) return "xai";
        if (s.Contains("qwen") || s.Contains("qwq")) return "qwen";
        if (s.Contains("kimi") || s.Contains("moonshot")) return "moonshot";
        if (s.Contains("glm") || s.StartsWith("z-ai/") || s.StartsWith("thudm/")) return "zhipu";
        if (s.Contains("phi-") || s.StartsWith("microsoft/")) return "microsoft";
        if (s.Contains("nemotron") || s.StartsWith("nvidia/")) return "nvidia";
        if (s.Contains("command") || s.StartsWith("cohere/")) return "cohere";
        if (s.Contains("orca") || s.Contains("wizardlm")) return "microsoft";
        if (s.Contains("minimax") || s.Contains("abab")) return "minimax";
        if (s.Contains("sonar") || s.StartsWith("perplexity/")) return "perplexity";
        if (s.Contains("nova-") || s.StartsWith("amazon/")) return "amazon";
        if (s.StartsWith("moonshotai/")) return "moonshot";
        if (s.StartsWith("x-ai/")) return "xai";
        if (s.StartsWith("meta-llama/")) return "meta";
        if (s.StartsWith("mistralai/")) return "mistral";
        if (s.StartsWith("ollama")) return "ollama";
        if (s.Contains('/')) return s[..s.IndexOf('/')];
        return provider switch { "openai" => "openai", "gemini" => "google", "xai" => "xai", "mistral" => "mistral", "deepseek" => "deepseek", _ => provider };
    }

    public static readonly Dictionary<string, string> VendorNames = new()
    {
        ["anthropic"] = "Anthropic", ["openai"] = "OpenAI", ["google"] = "Google", ["meta"] = "Meta", ["mistral"] = "Mistral",
        ["deepseek"] = "DeepSeek", ["xai"] = "xAI", ["qwen"] = "Qwen", ["moonshot"] = "Moonshot", ["zhipu"] = "Zhipu (GLM)",
        ["microsoft"] = "Microsoft", ["nvidia"] = "NVIDIA", ["cohere"] = "Cohere", ["ollama"] = "Ollama", ["openrouter"] = "OpenRouter",
        ["groq"] = "Groq", ["custom"] = L.T("Özel"), ["minimax"] = "MiniMax", ["perplexity"] = "Perplexity", ["amazon"] = "Amazon",
    };

    public static string VendorName(string v) => VendorNames.TryGetValue(v, out var n) ? n : char.ToUpperInvariant(v[0]) + v[1..];

    public static ModelInfo? Find(string modelRef)
    {
        var r = ModelRef.Parse(modelRef);
        return Models.FirstOrDefault(m => m.Provider == r.Provider && m.Id == r.Id);
    }

    public static string Display(string modelRef)
    {
        if (Find(modelRef) is { } m) return m.DisplayName;
        var r = ModelRef.Parse(modelRef);
        return r.Provider == "anthropic" ? r.Id : Pretty(r.Id);
    }

    public static string VendorOfRef(string modelRef)
    {
        if (Find(modelRef) is { } m) return m.Vendor;
        var r = ModelRef.Parse(modelRef);
        return VendorOf(r.Id, r.Provider);
    }
}
