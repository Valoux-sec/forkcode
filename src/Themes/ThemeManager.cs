using ForkCode.Services;
using System.Windows;
using System.Windows.Media;

namespace ForkCode.Themes;

/// <summary>
/// Temalar = renk token setleri (css değişkenleri gibi). Uygulanınca Application kaynaklarındaki fırçalar değişir,
/// DynamicResource kullanan her şey anında güncellenir.
/// </summary>
public static class ThemeManager
{
    public sealed record Theme(string Id, string Name, bool IsLight, Dictionary<string, string> Colors)
    {
        public bool IsGlass => Id.StartsWith("glass");
        /// <summary>Cam ama renksiz (siyah) duvar kağıdıyla.</summary>
        public bool IsMono => Id == "glassblack";
    }

    public static event Action? ThemeChanged;
    public static Theme Current { get; private set; } = null!;
    /// <summary>Cam temalardan biri mi (duvar kağıdı + cam paneller çizilir).</summary>
    public static bool IsGlass => Current?.IsGlass == true;

    private static Dictionary<string, string> Base(
        string bg, string panel, string editor, string surface, string raised, string hover, string border, string borderStrong,
        string text, string muted, string subtle, string accent, string primary, string onPrimary) => new()
    {
        ["Bg"] = bg, ["Panel"] = panel, ["EditorBg"] = editor, ["Surface"] = surface, ["Raised"] = raised, ["Hover"] = hover,
        ["Border"] = border, ["BorderStrong"] = borderStrong, ["Text"] = text, ["Muted"] = muted, ["Subtle"] = subtle,
        ["Accent"] = accent, ["Primary"] = primary, ["PrimaryHover"] = primary, ["OnPrimary"] = onPrimary,
    };

    private static Theme Dark(string id, string name, Dictionary<string, string> c, Dictionary<string, string>? syn = null)
    {
        var d = new Dictionary<string, string>(c)
        {
            ["Selection"] = "#40" + c["Accent"][1..],
            ["Success"] = "#5FD08A", ["Danger"] = "#F07A7A", ["Warn"] = "#E5B454",
            ["AddBg"] = "#2232C26A", ["AddFg"] = "#8BE3AE", ["DelBg"] = "#22F06A6A", ["DelFg"] = "#F19A9A",
            ["Editor.Text"] = "#D6D6DC", ["Editor.LineNo"] = "#4A4A54", ["Editor.LineNoActive"] = "#A0A0AA",
            ["Editor.LineHighlight"] = "#0BFFFFFF", ["Editor.Selection"] = "#4D" + c["Accent"][1..],
            ["Editor.Caret"] = c["Text"], ["Editor.Guide"] = "#16FFFFFF", ["Editor.GuideActive"] = "#30FFFFFF",
            ["Editor.Find"] = "#55E5B454", ["Editor.Bracket"] = "#60FFFFFF",
            ["Syn.Keyword"] = "#7AA2F7", ["Syn.Control"] = "#BB9AF7", ["Syn.Type"] = "#4FC1C9", ["Syn.Function"] = "#E0AF68",
            ["Syn.String"] = "#A9C98A", ["Syn.Number"] = "#FF9E64", ["Syn.Comment"] = "#6B7080", ["Syn.Preproc"] = "#F7768E",
            ["Syn.Punct"] = "#89DDFF", ["Syn.Tag"] = "#F7768E", ["Syn.Attr"] = "#E0AF68", ["Syn.Variable"] = "#C0CAF5",
        };
        if (syn != null) foreach (var kv in syn) d[kv.Key] = kv.Value;
        return new Theme(id, name, false, d);
    }

    private static Dictionary<string, string> GlassExtra(string veil, string floating) => new()
    {
        ["Veil"] = veil, ["GlassBase"] = "#FF0B1232", ["Float"] = floating,
        ["Editor.Text"] = "#E4E8F7", ["Editor.LineNo"] = "#6C78A6", ["Editor.LineNoActive"] = "#DCE3FF", ["Editor.LineHighlight"] = "#14FFFFFF",
        ["Syn.Comment"] = "#8E98BF", ["Syn.Keyword"] = "#8DB6FF", ["Syn.Control"] = "#CBB0FF", ["Syn.String"] = "#B8E09A",
        ["AddFg"] = "#9DF0BF", ["DelFg"] = "#FFB0B0", ["Danger"] = "#FF8A8A", ["Success"] = "#32D568",
    };

    public static readonly List<Theme> All =
    [
        // Yarı saydam tonlar: altlarında bulanık duvar kağıdı durur (bkz. Controls/Glass.cs)
        Dark("glassblack", L.T("Cam Siyah"), Base("#80000000", "#A6060607", "#CC050506", "#14FFFFFF", "#24FFFFFF", "#1CFFFFFF", "#18FFFFFF", "#33FFFFFF",
            "#F4F4F6", "#B4B4BC", "#85858F", "#5EA8FF", "#F7F7F9", "#0A0A0B"),
            new()
            {
                ["Veil"] = "#66000000", ["GlassBase"] = "#FF070708", ["Float"] = "#B80C0C0E",
                ["Editor.Text"] = "#E2E2E8", ["Editor.LineNo"] = "#62626C", ["Editor.LineNoActive"] = "#D2D2DA", ["Editor.LineHighlight"] = "#10FFFFFF",
                ["Syn.Comment"] = "#85858F", ["Success"] = "#32D568",
            }),

        Dark("glass", L.T("Cam Renkli"),Base("#6B060A22", "#8A0A1136", "#B00A1030", "#1CFFFFFF", "#2EFFFFFF", "#26FFFFFF", "#20FFFFFF", "#40FFFFFF",
            "#F5F7FF", "#C3CBE8", "#97A2CB", "#6FB0FF", "#F7FAFF", "#101A3A"), GlassExtra("#4D050A20", "#A80D1538")),

        Dark("glassdark", L.T("Cam Gece"), Base("#80030616", "#C4060A1E", "#DB060919", "#16FFFFFF", "#26FFFFFF", "#20FFFFFF", "#1AFFFFFF", "#36FFFFFF",
            "#F2F4FC", "#B3BBD8", "#848EB5", "#6FB0FF", "#F7FAFF", "#0B1230"), GlassExtra("#80030616", "#CC070B20")),

        Dark("dark", L.T("ForkCode Koyu"), Base("#111113", "#161618", "#19191B", "#1E1E21", "#242428", "#27272B", "#27272A", "#36363B",
            "#E7E7EA", "#8B8B94", "#5C5C64", "#5B9BFF", "#EDEDEF", "#111113")),

        Dark("oled", L.T("Gece Siyahı"), Base("#000000", "#08080A", "#0A0A0C", "#111114", "#18181C", "#1C1C21", "#1C1C20", "#2A2A30",
            "#ECECEF", "#85858F", "#55555E", "#7C8CFF", "#F2F2F4", "#000000"),
            new() { ["Editor.LineHighlight"] = "#0EFFFFFF" }),

        Dark("navy", L.T("Gece Mavisi"), Base("#0B1017", "#0F151D", "#111821", "#151D27", "#1B2430", "#1E2833", "#1C2530", "#2A3644",
            "#E2E8F0", "#8494A7", "#556476", "#58A6FF", "#E2E8F0", "#0B1017"),
            new()
            {
                ["Editor.Text"] = "#CDD6E3", ["Editor.LineNo"] = "#3A4756", ["Syn.Keyword"] = "#79B8FF", ["Syn.Control"] = "#F97583",
                ["Syn.Type"] = "#B392F0", ["Syn.Function"] = "#B392F0", ["Syn.String"] = "#9ECBFF", ["Syn.Number"] = "#79B8FF",
                ["Syn.Comment"] = "#6A7686", ["Syn.Preproc"] = "#F97583", ["Syn.Punct"] = "#C8D3E0", ["Syn.Tag"] = "#85E89D", ["Syn.Attr"] = "#B392F0",
            }),

        Dark("mocha", "Mocha", Base("#15120F", "#1A1613", "#1D1915", "#231E1A", "#2A2420", "#2D2722", "#2B2520", "#3A322B",
            "#EDE5DC", "#9C9086", "#665C53", "#E5A55D", "#EDE5DC", "#15120F"),
            new()
            {
                ["Editor.Text"] = "#E2D8CC", ["Editor.LineNo"] = "#4E453D", ["Syn.Keyword"] = "#E5A55D", ["Syn.Control"] = "#D98C8C",
                ["Syn.Type"] = "#8FBCBB", ["Syn.Function"] = "#EBCB8B", ["Syn.String"] = "#B5C48A", ["Syn.Number"] = "#D8A0DF",
                ["Syn.Comment"] = "#7A6E64", ["Syn.Preproc"] = "#D98C8C", ["Syn.Punct"] = "#BFB3A6", ["Syn.Tag"] = "#D98C8C", ["Syn.Attr"] = "#EBCB8B",
            }),

        new Theme("light", L.T("Açık"), true, new Dictionary<string, string>
        {
            ["Bg"] = "#EEEEF0", ["Panel"] = "#F6F6F7", ["EditorBg"] = "#FFFFFF", ["Surface"] = "#FFFFFF", ["Raised"] = "#ECECEF",
            ["Hover"] = "#E6E6EA", ["Border"] = "#E0E0E5", ["BorderStrong"] = "#CDCDD4", ["Text"] = "#1D1D21", ["Muted"] = "#62626C",
            ["Subtle"] = "#9A9AA4", ["Accent"] = "#2563EB", ["Primary"] = "#1D1D21", ["PrimaryHover"] = "#000000", ["OnPrimary"] = "#FFFFFF",
            ["Selection"] = "#332563EB", ["Success"] = "#16A34A", ["Danger"] = "#DC2626", ["Warn"] = "#B7791F",
            ["AddBg"] = "#2616A34A", ["AddFg"] = "#15803D", ["DelBg"] = "#22DC2626", ["DelFg"] = "#B91C1C",
            ["Editor.Text"] = "#24292F", ["Editor.LineNo"] = "#B8B8C0", ["Editor.LineNoActive"] = "#4A4A52",
            ["Editor.LineHighlight"] = "#08000000", ["Editor.Selection"] = "#402563EB", ["Editor.Caret"] = "#1D1D21",
            ["Editor.Guide"] = "#14000000", ["Editor.GuideActive"] = "#30000000", ["Editor.Find"] = "#66FACC15", ["Editor.Bracket"] = "#50000000",
            ["Syn.Keyword"] = "#0550AE", ["Syn.Control"] = "#8250DF", ["Syn.Type"] = "#0E7490", ["Syn.Function"] = "#8A4B08",
            ["Syn.String"] = "#0A3069", ["Syn.Number"] = "#C2410C", ["Syn.Comment"] = "#8C959F", ["Syn.Preproc"] = "#CF222E",
            ["Syn.Punct"] = "#57606A", ["Syn.Tag"] = "#116329", ["Syn.Attr"] = "#953800", ["Syn.Variable"] = "#24292F",
        }),
    ];

    public static Theme Find(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    public static void Apply(string id)
    {
        Current = Find(id);
        var res = Application.Current.Resources;
        foreach (var (key, hex) in Current.Colors)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            res[key] = brush;
        }
        // Açılır kartların zemini: cam temada ayrı, diğerlerinde Raised ile aynı
        if (!Current.Colors.ContainsKey("Float")) res["Float"] = res["Raised"];
        ThemeChanged?.Invoke();
    }

    public static Brush Brush(string key) =>
        Application.Current.Resources[key] as Brush ?? Brushes.Magenta;
}
