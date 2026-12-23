using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ForkCode.Services;
using ForkCode.Themes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ForkCode.Controls;

public sealed record CursorInfo(string Id, int Line, int Col, int Selection, int Lines, string Language, string Eol);

/// <summary>
/// Kendi yazdığımız HTML/JS kod editörünü (Editor/editor.html) tek bir WebView2 içinde barındırır.
/// Tüm sekmeler aynı sayfada ayrı belge olarak yaşar; sekme geçişi anlıktır ve undo geçmişi korunur.
/// </summary>
public sealed class EditorHost : Grid
{
    private const string HostName = "editor.forkcode";
    private readonly WebView2 _web = new();
    private readonly List<string> _pending = new();
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly AppSettings _settings;
    private bool _isReady;
    private bool _initStarted;

    public event Action<string, bool>? DirtyChanged;
    public event Action<CursorInfo>? CursorChanged;
    public event Action<string>? GestureForwarded;
    public event Action<int>? ZoomRequested;
    public event Action<string>? EditorFocused;
    public event Action<string>? Failed;

    public string? InitError { get; private set; }

    public EditorHost(AppSettings settings)
    {
        _settings = settings;
        Children.Add(_web);
        _web.DefaultBackgroundColor = ToDrawing(ThemeManager.Brush("EditorBg"));
        Loaded += async (_, _) => await InitAsync();
        ThemeManager.ThemeChanged += () => { _web.DefaultBackgroundColor = ToDrawing(ThemeManager.Brush("EditorBg")); if (_isReady) PushTheme(); };
        LayoutUpdated += (_, _) => PushWall();
        _settings.PropertyChanged += Settings_PropertyChanged;
    }

    private static readonly HashSet<string> EditorProps =
    [
        nameof(AppSettings.EditorFont), nameof(AppSettings.EditorFontSize), nameof(AppSettings.LineHeight), nameof(AppSettings.TabSize),
        nameof(AppSettings.InsertSpaces), nameof(AppSettings.LineNumbers), nameof(AppSettings.HighlightCurrentLine), nameof(AppSettings.IndentGuides),
        nameof(AppSettings.BracketMatching), nameof(AppSettings.AutoCloseBrackets), nameof(AppSettings.SmoothScrolling), nameof(AppSettings.CaretBlink),
        nameof(AppSettings.Animations),
    ];

    private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != null && EditorProps.Contains(e.PropertyName) && _isReady) Dispatcher.BeginInvoke(PushOptions);
    }

    private async Task InitAsync()
    {
        if (_initStarted) return;
        _initStarted = true;
        try
        {
            var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ForkCode", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
            await _web.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            core.Settings.IsSwipeNavigationEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
#if !DEBUG
            core.Settings.AreDevToolsEnabled = false;
#endif
            core.SetVirtualHostNameToFolderMapping(HostName, Path.Combine(AppContext.BaseDirectory, "Editor"), CoreWebView2HostResourceAccessKind.DenyCors);
            core.WebMessageReceived += OnMessage;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith($"https://{HostName}/", StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
            core.ProcessFailed += (_, e) => Failed?.Invoke(L.T("Editör süreci çöktü: ") + e.ProcessFailedKind);
            core.Navigate($"https://{HostName}/editor.html?lang={L.Language}");
        }
        catch (Exception ex)
        {
            InitError = ex.Message;
            Failed?.Invoke(L.T("Editör başlatılamadı (WebView2): ") + ex.Message);
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        JsonElement r;
        try { r = JsonDocument.Parse(e.WebMessageAsJson).RootElement; } catch { return; }
        string S(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        int I(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

        switch (S("type"))
        {
            case "ready":
                _isReady = true;
                PushTheme();
                PushOptions();
                foreach (var js in _pending) _ = _web.ExecuteScriptAsync(js);
                _pending.Clear();
                _ready.TrySetResult();
                break;
            case "dirty":
                DirtyChanged?.Invoke(S("id"), r.TryGetProperty("dirty", out var d) && d.GetBoolean());
                break;
            case "cursor":
                CursorChanged?.Invoke(new CursorInfo(S("id"), I("line"), I("col"), I("sel"), I("lines"), S("lang"), S("eol")));
                break;
            case "key":
                GestureForwarded?.Invoke(S("gesture"));
                break;
            case "zoom":
                ZoomRequested?.Invoke(I("delta"));
                break;
            case "focus":
                EditorFocused?.Invoke(S("id"));
                break;
        }
    }

    // ------------------------------------------------------------------ JS çağrıları
    private static string J(object? o) => JsonSerializer.Serialize(o);

    private void Exec(string js)
    {
        if (_isReady) _ = _web.ExecuteScriptAsync(js);
        else _pending.Add(js);
    }

    private async Task<string?> Eval(string js)
    {
        await _ready.Task;
        var raw = await _web.ExecuteScriptAsync(js);
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.ValueKind == JsonValueKind.String ? doc.RootElement.GetString() : null;
        }
        catch { return null; }
    }

    public void Open(string id, string path, string text) => Exec($"fc.open({J(id)},{J(path)},{J(text)})");
    public void Show(string id) => Exec($"fc.show({J(id)})");
    public void HideAll() => Exec("fc.hideAll()");
    public void Close(string id) => Exec($"fc.close({J(id)})");
    public void Rename(string id, string path) => Exec($"fc.rename({J(id)},{J(path)})");
    public void SetText(string id, string text, bool markSaved) => Exec($"fc.setText({J(id)},{J(text)},{J(markSaved)})");
    public void MarkSaved(string id) => Exec($"fc.markSaved({J(id)})");
    public void Reveal(string id, int line, int col = 1, int length = 0) => Exec($"fc.reveal({J(id)},{line},{col},{length})");
    public void OpenFind(bool replace) => Exec($"fc.find({J(replace)})");

    public Task<string?> GetTextAsync(string id) => Eval($"fc.getText({J(id)})");

    public Task<string?> PrepareSaveAsync(string id) =>
        Eval($"fc.prepareSave({J(id)},{J(_settings.TrimTrailingWhitespace)},{J(_settings.InsertFinalNewline)})");

    /// <summary>Agent'a bağlam: imleç satırı ve seçili metin.</summary>
    public async Task<(int Line, string Selection)> GetContextAsync(string id)
    {
        await _ready.Task;
        var raw = await _web.ExecuteScriptAsync($"JSON.stringify(fc.context({J(id)}))");
        try
        {
            var json = JsonSerializer.Deserialize<string>(raw);
            if (json is null || json == "null") return (0, "");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            return (r.GetProperty("line").GetInt32(), r.GetProperty("selection").GetString() ?? "");
        }
        catch { return (0, ""); }
    }

    public void FocusEditor()
    {
        _web.Focus();
        Exec("fc.focus()");
    }

    // ------------------------------------------------------------------ tema / ayar aktarımı
    private static string Css(string key)
    {
        if (ThemeManager.Brush(key) is not SolidColorBrush b) return "transparent";
        var c = b.Color;
        // Türkçe kültürde ondalık ayırıcı virgül olur; CSS için invariant şart.
        return c.A == 255
            ? $"#{c.R:X2}{c.G:X2}{c.B:X2}"
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"rgba({c.R},{c.G},{c.B},{c.A / 255.0:0.###})");
    }

    private static System.Drawing.Color ToDrawing(Brush b) =>
        b is SolidColorBrush s ? System.Drawing.Color.FromArgb(255, s.Color.R, s.Color.G, s.Color.B) : System.Drawing.Color.Black;

    private void PushTheme()
    {
        var map = new Dictionary<string, string>
        {
            ["--bg"] = Css("EditorBg"), ["--text"] = Css("Editor.Text"), ["--ln"] = Css("Editor.LineNo"), ["--lnA"] = Css("Editor.LineNoActive"),
            ["--cur"] = Css("Editor.LineHighlight"), ["--sel"] = Css("Editor.Selection"), ["--caret"] = Css("Editor.Caret"),
            ["--guide"] = Css("Editor.Guide"), ["--guideA"] = Css("Editor.GuideActive"), ["--find"] = Css("Editor.Find"),
            ["--findCur"] = Css("Editor.Find"), ["--bracket"] = Css("Editor.Bracket"),
            ["--panel"] = Css("Panel"), ["--raised"] = Css("Float"), ["--border"] = Css("BorderStrong"), ["--muted"] = Css("Muted"),
            ["--accent"] = Css("Accent"), ["--hover"] = Css("Hover"), ["--ui"] = Css("Text"),
            ["--k"] = Css("Syn.Keyword"), ["--c"] = Css("Syn.Control"), ["--t"] = Css("Syn.Type"), ["--f"] = Css("Syn.Function"),
            ["--s"] = Css("Syn.String"), ["--n"] = Css("Syn.Number"), ["--m"] = Css("Syn.Comment"), ["--p"] = Css("Syn.Preproc"),
            ["--u"] = Css("Syn.Punct"), ["--g"] = Css("Syn.Tag"), ["--a"] = Css("Syn.Attr"), ["--v"] = Css("Syn.Variable"),
            ["--scheme"] = ThemeManager.Current?.IsLight == true ? "light" : "dark",
        };
        map["--wall"] = ThemeManager.IsGlass ? $"url({Wallpaper.BlurredDataUrl})" : "none";
        _ = _web.ExecuteScriptAsync($"fc.setTheme({J(map)})");
        _wall = Rect.Empty;
        PushWall();
    }

    private Rect _wall = Rect.Empty;

    /// <summary>
    /// WebView2 ayrı bir pencere olduğu için arkasını göremez; aynı bulanık duvar kağıdını sayfanın içine,
    /// panelin geri kalanıyla birebir hizalı çizer. Konum değişmedikçe hiçbir şey göndermez.
    /// </summary>
    private void PushWall()
    {
        if (!_isReady || !ThemeManager.IsGlass || !IsVisible || GlassBackdrop.Current is not { } back) return;
        if (PresentationSource.FromVisual(back) is null || Window.GetWindow(this) != Window.GetWindow(back)) return;
        var at = TranslatePoint(new Point(0, 0), back);
        var r = Wallpaper.Cover(back.ActualWidth, back.ActualHeight);
        r.Offset(-at.X, -at.Y);
        if (!_wall.IsEmpty && Math.Abs(r.X - _wall.X) < 0.5 && Math.Abs(r.Y - _wall.Y) < 0.5 && Math.Abs(r.Width - _wall.Width) < 0.5) return;
        _wall = r;
        string Px(double d) => d.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "px";
        var map = new Dictionary<string, string> { ["--wx"] = Px(r.X), ["--wy"] = Px(r.Y), ["--ww"] = Px(r.Width), ["--wh"] = Px(r.Height) };
        _ = _web.ExecuteScriptAsync($"fc.setTheme({J(map)})");
    }

    private void PushOptions()
    {
        var s = _settings;
        var o = new Dictionary<string, object>
        {
            ["font"] = s.EditorFont, ["size"] = s.EditorFontSize, ["lineHeight"] = s.LineHeight, ["tabSize"] = s.TabSize,
            ["insertSpaces"] = s.InsertSpaces, ["lineNumbers"] = s.LineNumbers, ["currentLine"] = s.HighlightCurrentLine,
            ["guides"] = s.IndentGuides, ["brackets"] = s.BracketMatching, ["autoClose"] = s.AutoCloseBrackets,
            ["smooth"] = s.SmoothScrolling, ["caretBlink"] = s.CaretBlink, ["animations"] = s.Animations,
        };
        _ = _web.ExecuteScriptAsync($"fc.setOptions({J(o)})");
    }
}
