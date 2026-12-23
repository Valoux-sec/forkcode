using ForkCode.Services;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ForkCode.Controls;

/// <summary>
/// Hafif markdown görüntüleyici: başlık, paragraf, liste, alıntı, tablo, kod bloğu (kopyala butonu),
/// satır içi **kalın**, *italik*, `kod`, [link](url).
/// Hepsi TEK bir belgeye çizilir; böylece paragraflar, listeler ve kod arasında fareyle sürükleyip seçilebilir.
/// Stream sırasında metin daktilo gibi akıcı açılır; değişmeyen bloklar yeniden kurulmaz.
/// </summary>
public sealed class MarkdownView : ContentControl
{
    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
        nameof(Markdown), typeof(string), typeof(MarkdownView),
        new PropertyMetadata("", (d, _) => ((MarkdownView)d).OnMarkdownChanged()));

    public string Markdown
    {
        get => (string)GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    private readonly DispatcherTimer _timer;
    private readonly SelectableText _view = new() { FontSize = 13, LineHeight = 20 };
    private string _rendered = "";
    private int _shown;
    private bool _instant = true;

    // Blok önbelleği: aynı kaynak metinli blok bir sonraki çizimde aynen kullanılır
    private List<string> _keys = [];
    private List<Block> _blocks = [];
    private readonly Dictionary<Block, Thickness> _baseMargins = [];

    public MarkdownView()
    {
        _view.SetResourceReference(Control.ForegroundProperty, "Text");
        _view.Blocks.Clear();
        _view.ContextMenu = new ContextMenu
        {
            Items =
            {
                new MenuItem { Command = ApplicationCommands.Copy, Header = L.T("Kopyala"), CommandTarget = _view },
                new MenuItem { Header = L.T("Tümünü seç"), Command = ApplicationCommands.SelectAll, CommandTarget = _view },
            }
        };
        var md = new MenuItem { Header = L.T("Markdown olarak kopyala") };
        md.Click += (_, _) => { try { Clipboard.SetText(Markdown ?? ""); } catch { } };
        _view.ContextMenu.Items.Add(md);
        Content = _view;

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(22) };
        _timer.Tick += (_, _) => Step();
        Loaded += (_, _) =>
        {
            if (_instant) { _shown = (Markdown ?? "").Length; Render(Markdown ?? ""); }
            _instant = false;
            if (_shown < (Markdown ?? "").Length) _timer.Start();
            Themes.ThemeManager.ThemeChanged += OnTheme;
        };
        Unloaded += (_, _) => { Themes.ThemeManager.ThemeChanged -= OnTheme; _timer.Stop(); };
    }

    private void OnTheme()
    {
        _keys.Clear(); _blocks.Clear(); _baseMargins.Clear(); _view.Blocks.Clear();
        var md = Markdown ?? "";
        _rendered = "\0";
        Render(md[..Math.Min(_shown, md.Length)]);
    }

    private void OnMarkdownChanged()
    {
        if (_instant || !Anim.Enabled)
        {
            _shown = (Markdown ?? "").Length;
            if (IsLoaded) Render(Markdown ?? "");
            return;
        }
        if (!_timer.IsEnabled) _timer.Start();
    }

    /// <summary>Daktilo adımı: geride kaldıkça hızlanır, kelime sonuna kadar açar.</summary>
    private void Step()
    {
        var target = Markdown ?? "";
        if (_shown > target.Length || !target.StartsWith(_rendered, StringComparison.Ordinal))
        {
            int common = 0, max = Math.Min(Math.Min(_shown, target.Length), _rendered.Length);
            while (common < max && target[common] == _rendered[common]) common++;
            _shown = common;
        }
        int remaining = target.Length - _shown;
        if (remaining <= 0) { _timer.Stop(); if (_rendered != target) Render(target); return; }
        int end = Math.Min(target.Length, _shown + Math.Max(2, remaining / 7));
        int guard = 0;
        while (end < target.Length && char.IsLetterOrDigit(target[end]) && guard++ < 14) end++;
        _shown = end;
        Render(target[.._shown]);
    }

    private static Brush Res(string key) => (Brush)Application.Current.Resources[key];
    private static FontFamily Mono => (FontFamily)Application.Current.Resources["MonoFont"];

    private void Render(string md)
    {
        if (md == _rendered) return;
        _rendered = md;

        var newKeys = new List<string>();
        var newBlocks = new List<Block>();
        void Emit(string key, Func<Block> make)
        {
            int idx = newKeys.Count;
            var b = idx < _keys.Count && _keys[idx] == key ? _blocks[idx] : make();
            if (!_baseMargins.ContainsKey(b)) _baseMargins[b] = b.Margin;
            newKeys.Add(key);
            newBlocks.Add(b);
        }

        var lines = md.Replace("\r\n", "\n").Split('\n');
        var para = new List<string>();

        void FlushPara()
        {
            if (para.Count == 0) return;
            var text = string.Join(" ", para.Select(p => p.Trim()));
            Emit("p\u0001" + text, () =>
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
                AddInlines(p.Inlines, text);
                return p;
            });
            para.Clear();
        }

        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();

            // Kod bloğu
            if (trimmed.StartsWith("```"))
            {
                FlushPara();
                var lang = trimmed[3..].Trim();
                var code = new List<string>();
                i++;
                while (i < lines.Length && !lines[i].TrimStart().StartsWith("```")) code.Add(lines[i++]);
                var body = string.Join("\n", code);
                Emit("c\u0001" + lang + "\u0001" + body, () => CodeBlock(lang, body));
                continue;
            }

            if (string.IsNullOrWhiteSpace(line)) { FlushPara(); continue; }

            // Başlık
            var h = Regex.Match(trimmed, @"^(#{1,6})\s+(.*)$");
            if (h.Success)
            {
                FlushPara();
                Emit("h\u0001" + trimmed, () =>
                {
                    int level = h.Groups[1].Length;
                    var p = new Paragraph
                    {
                        FontWeight = FontWeights.SemiBold,
                        FontSize = level switch { 1 => 17, 2 => 15, _ => 13.5 },
                        Margin = new Thickness(0, 6, 0, 6),
                    };
                    AddInlines(p.Inlines, h.Groups[2].Value);
                    return p;
                });
                continue;
            }

            // Yatay çizgi
            if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,}|_{3,})$"))
            {
                FlushPara();
                Emit("hr", () => new Paragraph
                {
                    BorderBrush = Res("Border"), BorderThickness = new Thickness(0, 0, 0, 1),
                    Margin = new Thickness(0, 2, 0, 10), FontSize = 2, LineHeight = 2,
                });
                continue;
            }

            // Liste: asılı girintili paragraf
            var li = Regex.Match(line, @"^(\s*)([-*+]|\d+[.)])\s+(.*)$");
            if (li.Success)
            {
                FlushPara();
                bool gapAfter = i + 1 < lines.Length && string.IsNullOrWhiteSpace(lines[i + 1]) && !(i + 2 < lines.Length && Regex.IsMatch(lines[i + 2], @"^\s*([-*+]|\d+[.)])\s"));
                Emit("l\u0001" + line + "\u0001" + gapAfter, () =>
                {
                    int indent = li.Groups[1].Value.Replace("\t", "    ").Length / 2;
                    var marker = li.Groups[2].Value;
                    bool ordered = char.IsDigit(marker[0]);
                    double hang = ordered ? 20 : 14;
                    var p = new Paragraph
                    {
                        Margin = new Thickness(4 + indent * 16 + hang, 0, 0, gapAfter ? 8 : 4),
                        TextIndent = -hang,
                    };
                    p.Inlines.Add(new Run(ordered ? marker + " " : "•  ") { Foreground = Res("Muted") });
                    AddInlines(p.Inlines, li.Groups[3].Value);
                    return p;
                });
                continue;
            }

            // Alıntı
            if (trimmed.StartsWith(">"))
            {
                FlushPara();
                Emit("q\u0001" + trimmed, () =>
                {
                    var p = new Paragraph
                    {
                        Foreground = Res("Muted"), BorderBrush = Res("BorderStrong"), BorderThickness = new Thickness(2, 0, 0, 0),
                        Padding = new Thickness(10, 2, 0, 2), Margin = new Thickness(0, 0, 0, 8),
                    };
                    AddInlines(p.Inlines, trimmed.TrimStart('>').Trim());
                    return p;
                });
                continue;
            }

            // Tablo
            if (trimmed.StartsWith("|"))
            {
                FlushPara();
                var rows = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith("|")) rows.Add(lines[i++].Trim());
                i--;
                Emit("t\u0001" + string.Join("\n", rows), () => TableBlock(rows));
                continue;
            }

            para.Add(line);
        }
        FlushPara();

        // Belgeyi en az değişiklikle güncelle
        var doc = _view.Blocks;
        var current = doc.ToList();
        for (int k = 0; k < newBlocks.Count; k++)
        {
            if (k < current.Count)
            {
                if (ReferenceEquals(current[k], newBlocks[k])) continue;
                doc.InsertBefore(current[k], newBlocks[k]);
                doc.Remove(current[k]);
                current[k] = newBlocks[k];
            }
            else { doc.Add(newBlocks[k]); current.Add(newBlocks[k]); }
        }
        for (int k = current.Count - 1; k >= newBlocks.Count; k--) doc.Remove(current[k]);

        foreach (var gone in _blocks.Except(newBlocks)) _baseMargins.Remove(gone);
        _keys = newKeys;
        _blocks = newBlocks;

        // Son bloğun alt boşluğu sıfır
        for (int k = 0; k < newBlocks.Count; k++)
            if (_baseMargins.TryGetValue(newBlocks[k], out var m))
                newBlocks[k].Margin = k == newBlocks.Count - 1 ? new Thickness(m.Left, m.Top, m.Right, 0) : m;
    }

    private static readonly Regex InlineRx = new(
        @"(`[^`]+`)|(\*\*[^*]+\*\*)|(__[^_]+__)|(\*[^*\s][^*]*\*)|(\[[^\]]+\]\([^)]+\))",
        RegexOptions.Compiled);

    private static void AddInlines(InlineCollection inlines, string text)
    {
        int pos = 0;
        foreach (Match m in InlineRx.Matches(text))
        {
            if (m.Index > pos) inlines.Add(new Run(text[pos..m.Index]));
            var v = m.Value;
            if (v.StartsWith('`'))
            {
                inlines.Add(new Run(" " + v[1..^1] + " ")
                {
                    FontFamily = Mono, FontSize = 12, Background = Res("Raised"), Foreground = Res("Syn.Function")
                });
            }
            else if (v.StartsWith("**") || v.StartsWith("__"))
                inlines.Add(new Run(v[2..^2]) { FontWeight = FontWeights.SemiBold });
            else if (v.StartsWith('*'))
                inlines.Add(new Run(v[1..^1]) { FontStyle = FontStyles.Italic });
            else
            {
                var lm = Regex.Match(v, @"^\[([^\]]+)\]\(([^)]+)\)$");
                inlines.Add(new Run(lm.Groups[1].Value) { Foreground = Res("Accent"), ToolTip = lm.Groups[2].Value });
            }
            pos = m.Index + m.Length;
        }
        if (pos < text.Length) inlines.Add(new Run(text[pos..]));
    }

    /// <summary>Kod bloğu: başlık (dil + kopyala) ve seçilebilir mono metin; belgenin parçası olduğu için seçime dahil.</summary>
    private static Block CodeBlock(string lang, string code)
    {
        Geometry G(string k) => (Geometry)Application.Current.Resources[k];
        var copy = new Button
        {
            Content = new IconView { Data = G("I.Copy"), Size = 13 },
            Style = (Style)Application.Current.Resources["Btn.Icon"],
            Width = 24, Height = 24, ToolTip = L.T("Kopyala"), Cursor = Cursors.Hand,
        };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(code); copy.Content = new IconView { Data = G("I.Check"), Size = 13, Foreground = Res("Success") }; } catch { }
        };
        var header = new DockPanel();
        DockPanel.SetDock(copy, Dock.Right);
        header.Children.Add(copy);
        header.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(lang) ? "code" : lang, FontSize = 11, Foreground = Res("Subtle"),
            VerticalAlignment = VerticalAlignment.Center, FontFamily = (FontFamily)Application.Current.Resources["UiFont"],
        });

        var body = new Paragraph(new Run(code))
        {
            FontFamily = Mono, FontSize = 12, LineHeight = 18, Foreground = Res("Editor.Text"),
            Margin = new Thickness(0, 2, 0, 0),
        };
        return new Section
        {
            Background = Res("Bg"), BorderBrush = Res("Border"), BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 2, 6, 10), Margin = new Thickness(0, 2, 0, 10),
            Blocks = { new BlockUIContainer(header) { Margin = new Thickness(0) }, body },
        };
    }

    private static Block TableBlock(List<string> rows)
    {
        var cells = rows
            .Where(r => !Regex.IsMatch(r, @"^\|?[\s:\-|]+\|?$"))
            .Select(r => r.Trim('|').Split('|').Select(c => c.Trim()).ToArray())
            .ToList();
        int cols = cells.Count == 0 ? 0 : cells.Max(c => c.Length);
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 2, 0, 10) };
        for (int c = 0; c < cols; c++) table.Columns.Add(new TableColumn());
        var group = new TableRowGroup();
        table.RowGroups.Add(group);
        for (int r = 0; r < cells.Count; r++)
        {
            var row = new TableRow();
            for (int c = 0; c < cols; c++)
            {
                var p = new Paragraph { Margin = new Thickness(0), FontSize = 12.5 };
                AddInlines(p.Inlines, c < cells[r].Length ? cells[r][c] : "");
                if (r == 0) p.FontWeight = FontWeights.SemiBold; else p.Foreground = Res("Muted");
                row.Cells.Add(new TableCell(p) { Padding = new Thickness(8, 5, 12, 5), BorderBrush = Res("Border"), BorderThickness = new Thickness(0, 0, 0, 1) });
            }
            group.Rows.Add(row);
        }
        return table;
    }
}
