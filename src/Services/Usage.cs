using System.Globalization;
using System.Text.Json.Nodes;
using ForkCode.Models;

namespace ForkCode.Services;

/// <summary>Tokens of one model call. Input is everything sent, cached or not.</summary>
public sealed record TokenUsage(long Input, long Cached, long Output, double? Cost = null)
{
    /// <summary>The "usage" object of an OpenAI-compatible answer; null when there is none.</summary>
    public static TokenUsage? FromOpenAi(JsonNode? usage)
    {
        if (usage is not JsonObject u) return null;
        long N(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? (long)d : 0;
        double? cost = u["cost"] is JsonValue c && c.TryGetValue<double>(out var x) ? x : null; // OpenRouter reports what it charged
        long cached = N(u["prompt_tokens_details"]?["cached_tokens"]);
        if (cached == 0) cached = N(u["prompt_cache_hit_tokens"]); // DeepSeek
        return new(N(u["prompt_tokens"]), cached, N(u["completion_tokens"]), cost);
    }
}

/// <summary>Adds up the tokens of a chat. A cost is shown only when the provider itself reports one.</summary>
public sealed class UsageMeter : ObservableObject
{
    public long Input { get; private set; }
    public long Cached { get; private set; }
    public long Output { get; private set; }
    public long Context { get; private set; }
    public double? Cost { get; private set; }

    public bool HasAny => Input > 0;
    public string Label => !HasAny ? "" : L.F("bağlam {0}", Short(Context)) + (Cost is { } c ? " · " + Money(c) : "");
    public string Details => !HasAny ? "" :
        L.F("Son istek: {0} token bağlam", Short(Context)) + "\n" +
        L.F("Bu sohbette: {0} girdi ({1} önbellekten), {2} çıktı", Short(Input), Short(Cached), Short(Output)) +
        (Cost is { } c ? "\n" + L.F("Maliyet: {0}", Money(c)) : "");

    public void Add(TokenUsage u)
    {
        Input += u.Input; Cached += u.Cached; Output += u.Output;
        Context = u.Input + u.Output;
        if (u.Cost is { } c) Cost = (Cost ?? 0) + c;
        Changed();
    }

    public void Reset() { Input = Cached = Output = Context = 0; Cost = null; Changed(); }

    private void Changed() { Raise(nameof(HasAny)); Raise(nameof(Label)); Raise(nameof(Details)); }

    public static string Short(long n) => n switch
    {
        < 1000 => n.ToString(CultureInfo.InvariantCulture),
        < 999_950 => (n / 1000d).ToString(n < 9_950 ? "0.#" : "0", CultureInfo.InvariantCulture) + "k",
        _ => (n / 1_000_000d).ToString("0.##", CultureInfo.InvariantCulture) + "M",
    };

    private static string Money(double c) => "$" + c.ToString(c < 0.01 ? "0.####" : "0.00", CultureInfo.InvariantCulture);
}
