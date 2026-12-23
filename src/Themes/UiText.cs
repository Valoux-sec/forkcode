using System.Windows;
using System.Windows.Media;
using ForkCode.Services;

namespace ForkCode.Themes;

/// <summary>Arayüz yazı tipi ve yazı netliği ayarlarını uygular (ana pencere + açılır kartlar).</summary>
public static class UiText
{
    public static event Action? Changed;

    public static void ApplyFont(AppSettings s)
    {
        Application.Current.Resources["UiFont"] = new FontFamily($"{s.UiFont}, Segoe UI");
        Changed?.Invoke();
    }

    /// <summary>Bir pencere ya da popup kökü için yazı netliğini ayarlar.</summary>
    public static void ApplyRendering(DependencyObject target, AppSettings s)
    {
        bool sharp = s.UiTextStyle != "smooth";
        TextOptions.SetTextFormattingMode(target, sharp ? TextFormattingMode.Display : TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(target, sharp ? TextRenderingMode.ClearType : TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(target, sharp ? TextHintingMode.Fixed : TextHintingMode.Auto);
        // Animasyon/opaklık olan yerlerde de ClearType kapanmasın
        RenderOptions.SetClearTypeHint(target, sharp ? ClearTypeHint.Enabled : ClearTypeHint.Auto);
    }

    private static readonly string[] Preferred =
        ["Segoe UI", "Segoe UI Variable Text", "Inter", "Geist", "SF Pro Text", "Roboto", "Open Sans", "Noto Sans", "IBM Plex Sans", "Bahnschrift", "Calibri", "Verdana", "Tahoma", "Arial"];

    private static List<string>? _cache;

    /// <summary>Kurulu, sembol olmayan fontlar; iyi arayüz fontları başta.</summary>
    public static List<string> InstalledFonts()
    {
        if (_cache != null) return _cache;
        var list = new List<string>();
        foreach (var f in Fonts.SystemFontFamilies)
        {
            try
            {
                var tf = new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                if (!tf.TryGetGlyphTypeface(out var g) || g.Symbol) continue;
                if (!g.CharacterToGlyphMap.ContainsKey('ş') || !g.CharacterToGlyphMap.ContainsKey('ğ')) continue; // Türkçe karakter yoksa ele
                list.Add(f.Source);
            }
            catch { }
        }
        _cache = list.Distinct()
            .Where(n => !n.Contains("Emoji") && !n.Contains("MDL2") && !n.Contains("Fluent Icons"))
            .OrderBy(n => Array.IndexOf(Preferred, n) is var i && i >= 0 ? i : 100)
            .ThenBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return _cache;
    }
}
