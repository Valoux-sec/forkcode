namespace ForkCode.Services;

public sealed record RouteTier(string Id, string Name, string Description);

/// <summary>Bir tur için seçilen model + effort.</summary>
public sealed record RouteDecision(string Tier, string Model, string Effort, bool Auto)
{
    public string Label => (Auto ? L.T("Otomatik · ") : "") + ModelCatalog.Display(Model) + (Effort.Length > 0 ? " · " + ModelCatalog.EffortName(Effort) : "");
}

/// <summary>
/// Model router. Manuel modda seçilen kademenin modeli kullanılır.
/// Otomatik modda istek metnine bakılır (ek LLM çağrısı yok):
///  - Model sohbetin ilk mesajında seçilir ve sohbet boyunca sabit kalır (önbellek ve düşünce blokları korunur);
///    sadece daha zor bir istek gelirse bir üst kademeye çıkar, asla düşmez.
///  - Sohbet içinde her tur effort ayarlanır.
/// </summary>
public static class Router
{
    public static readonly RouteTier[] Tiers =
    [
        new("auto", L.T("Otomatik"), L.T("İsteğe göre model ve effort seçer")),
        new("fast", L.T("Hızlı"), L.T("Kısa sorular, küçük düzenlemeler")),
        new("balanced", L.T("Dengeli"), L.T("Günlük kodlama işleri")),
        new("power", L.T("Güçlü"), L.T("Zor hatalar, büyük değişiklikler")),
        new("max", L.T("Maksimum"), L.T("En yetenekli model, en yüksek maliyet")),
    ];

    private static readonly string[] Order = ["fast", "balanced", "power", "max"];

    public static string ModelFor(AppSettings s, string tier) => tier switch
    {
        "fast" => s.FastModel,
        "balanced" => s.BalancedModel,
        "max" => s.MaxModel,
        _ => s.PowerModel,
    };

    public static string TierName(string id) => id == "model" ? "Model" : Tiers.FirstOrDefault(t => t.Id == id)?.Name ?? id;

    private static readonly string[] HardWords =
    [
        "refactor", "yeniden yaz", "baştan", "mimari", "architecture", "tasarla", "design", "implement", "uygula", "entegre",
        "neden çalışmıyor", "çalışmıyor", "debug", "crash", "çöküyor", "bug", "hata", "error", "exception", "memory leak",
        "performans", "optimize", "thread", "async", "race", "güvenlik", "security", "migrate", "taşı", "tüm proje", "bütün proje",
        "whole project", "test yaz", "write tests", "sıfırdan", "from scratch", "feature", "özellik ekle", "sistem",
    ];

    private static readonly string[] EasyWords =
    [
        "nedir", "ne yapar", "ne yapıyor", "açıkla", "explain", "what is", "what does", "özetle", "summarize", "rename", "yeniden adlandır",
        "typo", "yazım", "yorum ekle", "add comment", "format", "girinti", "indent", "çevir", "translate", "kısaca", "hangi dosya", "where is", "nerede",
    ];

    /// <summary>0 = kolay, 1 = orta, 2 = zor</summary>
    public static int Difficulty(string text)
    {
        var t = text.ToLowerInvariant();
        int hard = HardWords.Count(w => t.Contains(w));
        int easy = EasyWords.Count(w => t.Contains(w));
        int score = 1;
        if (t.Length > 600 || t.Contains("```")) score++;
        if (hard >= 2 || (hard >= 1 && t.Length > 160)) score++;
        if (easy > 0 && hard == 0 && t.Length < 220) score--;
        if (t.Length < 60 && hard == 0) score--;
        return Math.Clamp(score, 0, 2);
    }

    /// <param name="conversationModel">Bu sohbette daha önce kullanılan model (otomatik modda sabitlemek için).</param>
    /// <param name="overrideTier">Composer'dan bu tur için elle seçilen kademe (null = ayar).</param>
    public static RouteDecision Pick(AppSettings s, string text, string? conversationModel, string? overrideTier = null)
    {
        // Kademeler kaldırıldı: her zaman seçili model, effort modelin desteklediği seviyeye oturtulur.
        var mode = overrideTier ?? "model";
        if (mode == "model") return new RouteDecision("model", s.SelectedModel, ModelCatalog.ClampEffort(s.SelectedModel, s.Effort), false);
        if (mode != "auto")
        {
            var tier = Order.Contains(mode) ? mode : "power";
            return new RouteDecision(tier, ModelFor(s, tier), s.Effort, false);
        }

        int d = Difficulty(text);
        var wantTier = d switch { 0 => "fast", 1 => "balanced", _ => "power" };
        var effort = d switch { 0 => "low", 1 => "medium", _ => s.Effort is "xhigh" or "max" ? s.Effort : "high" };

        var model = ModelFor(s, wantTier);
        var tierUsed = wantTier;
        if (conversationModel != null)
        {
            // Sohbetteki modeli koru; istenen kademe daha yüksekse yükselt.
            int cur = Array.FindIndex(Order, o => ModelFor(s, o) == conversationModel);
            int want = Array.IndexOf(Order, wantTier);
            if (cur >= want || cur < 0)
            {
                model = conversationModel;
                tierUsed = cur >= 0 ? Order[cur] : wantTier;
            }
        }
        return new RouteDecision(tierUsed, model, effort, true);
    }
}
