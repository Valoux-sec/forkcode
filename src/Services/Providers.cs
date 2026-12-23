namespace ForkCode.Services;

/// <summary>Bir model sağlayıcısı (router). "anthropic" kendi SDK'sıyla, diğerleri OpenAI uyumlu /chat/completions ile konuşur.</summary>
public sealed record ProviderDef(string Id, string Name, bool IsAnthropic, string DefaultBaseUrl, string EnvVar, bool NeedsKey, string Hint);

/// <summary>Kullanıcının bir sağlayıcı için girdiği ayarlar.</summary>
public sealed class ProviderConfig
{
    [System.Text.Json.Serialization.JsonConverter(typeof(SecretConverter))]
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

/// <summary>"sağlayıcı:model" biçiminde model referansı. Öneki olmayan id'ler Anthropic sayılır.</summary>
public readonly record struct ModelRef(string Provider, string Id)
{
    public override string ToString() => Provider == "anthropic" ? Id : Provider + ":" + Id;

    public static ModelRef Parse(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return new("anthropic", "claude-opus-5-5");
        int i = s.IndexOf(':');
        if (i > 0 && Providers.Find(s[..i]) is { } p) return new(p.Id, s[(i + 1)..]);
        return new("anthropic", s);
    }
}

public static class Providers
{
    public static readonly ProviderDef[] All =
    [
        new("anthropic", "Anthropic", true, "", "ANTHROPIC_API_KEY", true, L.T("Boşsa ANTHROPIC_API_KEY ya da `ant auth login` oturumu kullanılır.")),
        new("openrouter", "OpenRouter", false, "https://openrouter.ai/api/v1", "OPENROUTER_API_KEY", true, L.T("Tek key ile yüzlerce model (OpenAI, Google, Meta, Mistral, DeepSeek...).")),
        new("openai", "OpenAI", false, "https://api.openai.com/v1", "OPENAI_API_KEY", true, L.T("GPT ve o serisi modeller.")),
        new("gemini", "Google Gemini", false, "https://generativelanguage.googleapis.com/v1beta/openai", "GEMINI_API_KEY", true, L.T("Gemini modelleri (OpenAI uyumlu uç nokta).")),
        new("deepseek", "DeepSeek", false, "https://api.deepseek.com/v1", "DEEPSEEK_API_KEY", true, L.T("DeepSeek Chat ve Reasoner.")),
        new("xai", "xAI", false, "https://api.x.ai/v1", "XAI_API_KEY", true, L.T("Grok modelleri.")),
        new("groq", "Groq", false, "https://api.groq.com/openai/v1", "GROQ_API_KEY", true, L.T("Çok hızlı açık modeller (Llama, Qwen...).")),
        new("mistral", "Mistral", false, "https://api.mistral.ai/v1", "MISTRAL_API_KEY", true, "Mistral, Codestral, Devstral."),
        new("ollama", L.T("Ollama (yerel)"), false, "http://localhost:11434/v1", "", false, L.T("Bilgisayarında çalışan yerel modeller. Key gerekmez.")),
        new("custom", L.T("Özel (OpenAI uyumlu)"), false, "", "CUSTOM_API_KEY", false, L.T("LM Studio, vLLM, LiteLLM gibi herhangi bir OpenAI uyumlu sunucu.")),
    ];

    public static ProviderDef? Find(string id) => All.FirstOrDefault(p => p.Id == id);
    public static string Name(string id) => Find(id)?.Name ?? id;

    public static ProviderConfig Config(AppSettings s, string id)
    {
        s.Providers.TryGetValue(id, out var c);
        c ??= new ProviderConfig();
        if (id == "anthropic") c.ApiKey = s.ApiKey;
        return c;
    }

    public static string Key(AppSettings s, ProviderDef p)
    {
        var k = Config(s, p.Id).ApiKey.Trim();
        if (k.Length == 0 && p.EnvVar.Length > 0) k = Environment.GetEnvironmentVariable(p.EnvVar) ?? "";
        return k;
    }

    public static string BaseUrl(AppSettings s, ProviderDef p)
    {
        var u = Config(s, p.Id).BaseUrl.Trim();
        return (u.Length > 0 ? u : p.DefaultBaseUrl).TrimEnd('/');
    }

    /// <summary>Model listesi çekilmeye değer mi (key var / yerel sunucu açık olabilir).</summary>
    public static bool IsConfigured(AppSettings s, ProviderDef p)
    {
        var c = Config(s, p.Id);
        if (!c.Enabled) return false;
        if (p.IsAnthropic) return true;
        if (p.Id == "ollama") return s.Providers.ContainsKey("ollama");
        if (p.Id == "custom") return BaseUrl(s, p).Length > 0;
        return Key(s, p).Length > 0;
    }

    /// <summary>
    /// Model seçicide gösterilsin mi. Anthropic'in key'i yoksa (ve `ant auth login` gibi bir girişle
    /// liste de çekilemediyse) varsayılan Claude modelleri gösterilmez.
    /// </summary>
    public static bool IsUsable(AppSettings s, ProviderDef p)
    {
        if (!IsConfigured(s, p)) return false;
        if (!p.IsAnthropic) return true;
        return Key(s, p).Length > 0 || ModelCatalog.Loaded.Contains("anthropic");
    }

    public static bool IsUsable(AppSettings s, string providerId) => Find(providerId) is { } p && IsUsable(s, p);
}
