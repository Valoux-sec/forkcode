using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ForkCode.Services;

namespace ForkCode.Controls;

/// <summary>
/// Model seçici: arama, favoriler (markaya göre) ve sağlayıcılara göre katlanır model listesi (logolu).
/// OpenRouter gibi yüzlerce modeli olan sağlayıcılarda modeller ayrıca üreticiye göre gruplanır ve kapalı gelir.
/// </summary>
public static class ModelPicker
{
    private static Geometry Icon(string k) => (Geometry)Application.Current.Resources[k];

    /// <param name="router">true: composer modu (router kademeleri + effort da gösterilir)</param>
    /// <param name="current">seçili model ref'i (işaretlemek ve ilgili grubu açık getirmek için)</param>
    public static Popup Open(FrameworkElement target, AppSettings s, PlacementMode placement, bool router, string? current,
                             Action<string> onPick, Action? manageProviders)
    {
        Popup? popup = null;
        var root = new StackPanel();

        // Arama kutusu
        var search = new TextBox { Tag = L.T("Model ara"), FontSize = 12.5, Margin = new Thickness(4, 2, 4, 6), Padding = new Thickness(8, 6, 8, 6) };
        root.Children.Add(search);

        var list = new StackPanel();
        var scroll = new ScrollViewer
        {
            Content = list, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        root.Children.Add(scroll);

        void Pick(string modelRef) { popup!.IsOpen = false; onPick(modelRef); }

        // Grupların açık/kapalı durumu: liste yenilense de (favori ekleme, modeller yüklenince) korunur
        var open = new Dictionary<string, bool>();
        bool IsOpen(string key, bool def) => open.TryGetValue(key, out var v) ? v : def;
        Action<bool> Track(string key) => o => open[key] = o;

        // Aynı model hem favorilerde hem sağlayıcı listesinde olabilir: yıldızların hepsi birlikte boyanır
        var repaint = new Dictionary<string, List<Action>>();
        var favHost = new StackPanel();

        // Model satırı + sağda favori yıldızı (fare üstündeyken ya da favoriyse görünür)
        FrameworkElement ModelRow(ModelInfo m, bool showProvider)
        {
            var sub = showProvider ? Providers.Name(m.Provider) + " · " + m.Id : (m.DisplayName == m.Id ? null : m.Id);
            var row = FloatMenu.Row(new BrandLogo { Vendor = m.Vendor, Size = 18 }, m.DisplayName, sub, null, m.Ref == current, () => Pick(m.Ref));
            row.Padding = new Thickness(8, 6, 34, 6);

            var star = new System.Windows.Shapes.Path
            {
                Data = Icon("I.Star"), Stretch = Stretch.Uniform, Width = 13, Height = 13, StrokeThickness = 1.4,
                StrokeLineJoin = PenLineJoin.Round,
            };
            var btn = new Button
            {
                Content = star, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
            };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "Btn.Icon");
            var grid = new Grid();
            void Paint()
            {
                bool fav = s.IsFavorite(m.Ref);
                star.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, fav ? "Warn" : "Subtle");
                if (fav) star.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Warn"); else star.Fill = Brushes.Transparent;
                btn.ToolTip = fav ? L.T("Favorilerden çıkar") : L.T("Favorilere ekle");
                btn.Opacity = fav || grid.IsMouseOver ? 1 : 0;
            }
            Paint();
            if (!repaint.TryGetValue(m.Ref, out var ps)) repaint[m.Ref] = ps = [];
            ps.Add(Paint);

            btn.Click += (_, e) =>
            {
                e.Handled = true;
                s.ToggleFavorite(m.Ref);
                foreach (var p in repaint[m.Ref]) p();
                // Sadece favoriler bölümü yenilenir (sağlayıcı grupları açık kalır). Tıklama bitince yapılır:
                // tıklanan buton fareyi tutarken ağaçtan silinirse popup (StaysOpen=false) kapanıyordu.
                if (search.Text.Trim().Length == 0)
                    btn.Dispatcher.BeginInvoke(() =>
                    {
                        var off = scroll.VerticalOffset;
                        BuildFavs();
                        scroll.UpdateLayout();
                        scroll.ScrollToVerticalOffset(off);
                        if (popup is { IsOpen: true }) Keyboard.Focus(search);
                    }, DispatcherPriority.Background);
            };
            grid.Children.Add(row);
            grid.Children.Add(btn);
            grid.MouseEnter += (_, _) => btn.Opacity = 1;
            grid.MouseLeave += (_, _) => btn.Opacity = s.IsFavorite(m.Ref) ? 1 : 0;
            return grid;
        }

        List<ModelInfo> Favs() => s.FavoriteModels
            .Select(r => ModelCatalog.Find(r) ?? new ModelInfo(r, ModelRef.Parse(r).Id, ModelCatalog.Display(r), ModelRef.Parse(r).Provider, ModelCatalog.VendorOfRef(r), ModelCatalog.EffortsFor(r)))
            .ToList();

        // Favoriler: markaya göre gruplu, açınca modeller
        void BuildFavs()
        {
            favHost.Children.Clear();
            var favs = Favs();
            if (favs.Count == 0) return;
            favHost.Children.Add(FloatMenu.Header(L.T("FAVORİLER")));
            foreach (var g in favs.GroupBy(m => m.Vendor).OrderBy(g => ModelCatalog.VendorName(g.Key)))
            {
                var items = g.ToList();
                var key = "fav:" + g.Key;
                favHost.Children.Add(FloatMenu.Group(new BrandLogo { Vendor = g.Key, Size = 18 }, ModelCatalog.VendorName(g.Key), items.Count.ToString(),
                    IsOpen(key, items.Any(m => m.Ref == current)), () =>
                    {
                        var sp = new StackPanel { Margin = new Thickness(10, 0, 0, 2) };
                        foreach (var m in items) sp.Children.Add(ModelRow(m, true));
                        return sp;
                    }, onToggle: Track(key)));
            }
            favHost.Children.Add(FloatMenu.Header(L.T("TÜM MODELLER"), new Thickness(8, 10, 8, 4)));
        }

        void BuildGrouped()
        {
            list.Children.Clear();
            repaint.Clear();
            var cur = current is null ? (ModelRef?)null : ModelRef.Parse(current);
            list.Children.Add(favHost);
            BuildFavs();
            bool curIsFav = current != null && s.IsFavorite(current);

            foreach (var p in Providers.All)
            {
                var models = ModelCatalog.Models.Where(m => m.Provider == p.Id).ToList();
                // Key'i olmayan / kapalı sağlayıcıyı (örn. key'siz Anthropic) hiç gösterme
                if (!Providers.IsUsable(s, p)) continue;
                bool containsCurrent = cur is { } c && c.Provider == p.Id;
                var status = ModelCatalog.Status.TryGetValue(p.Id, out var st) ? st : null;
                var pkey = "p:" + p.Id;

                list.Children.Add(FloatMenu.Group(new BrandLogo { Vendor = BrandLogo.ForProvider(p.Id), Size = 18 }, p.Name,
                    models.Count > 0 ? models.Count.ToString() : null, IsOpen(pkey, (containsCurrent && !curIsFav) || (!router && p.IsAnthropic && cur is null)), () =>
                {
                    var body = new StackPanel { Margin = new Thickness(10, 0, 0, 4) };
                    if (models.Count == 0)
                    {
                        var t = new TextBlock { Text = status ?? L.T("Model yok. Ayarlardan bağlan."), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4, 10, 6) };
                        t.SetResourceReference(TextBlock.ForegroundProperty, status?.StartsWith(L.T("Bağlanamadı")) == true ? "DelFg" : "Muted");
                        body.Children.Add(t);
                        return body;
                    }
                    var vendors = models.GroupBy(m => m.Vendor).ToList();
                    if (models.Count > 14 && vendors.Count > 1)
                    {
                        // Çok modelli router: üreticiye göre alt gruplar (kapalı)
                        foreach (var g in vendors.OrderByDescending(g => g.Count()))
                        {
                            var items = g.ToList();
                            var vkey = pkey + "/" + g.Key;
                            body.Children.Add(FloatMenu.Group(new BrandLogo { Vendor = g.Key, Size = 16 }, ModelCatalog.VendorName(g.Key), items.Count.ToString(),
                                IsOpen(vkey, items.Any(m => m.Ref == current)), () =>
                            {
                                var sp = new StackPanel { Margin = new Thickness(12, 0, 0, 2) };
                                foreach (var m in items) sp.Children.Add(ModelRow(m, false));
                                return sp;
                            }, onToggle: Track(vkey)));
                        }
                    }
                    else foreach (var m in models) body.Children.Add(ModelRow(m, false));
                    return body;
                }, onToggle: Track(pkey)));
            }
            if (list.Children.Count == 1 && favHost.Children.Count == 0)
            {
                var t = new TextBlock { Text = L.T("Hiç model yok."), FontSize = 12, Margin = new Thickness(10, 6, 10, 6) };
                t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                list.Children.Add(t);
            }
        }

        void BuildSearch(string q)
        {
            list.Children.Clear();
            var hits = ModelCatalog.Models
                .Where(m => Providers.IsUsable(s, m.Provider))
                .Where(m => m.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || m.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
                         || Providers.Name(m.Provider).Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(m => m.DisplayName.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(m => m.DisplayName)
                .Take(150).ToList();
            foreach (var m in hits) list.Children.Add(ModelRow(m, true));
            if (hits.Count == 0)
            {
                var t = new TextBlock { Text = L.T("Eşleşen model yok."), FontSize = 12, Margin = new Thickness(10, 6, 10, 6) };
                t.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
                list.Children.Add(t);
            }
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var q = search.Text.Trim();
            if (q.Length == 0) BuildGrouped(); else BuildSearch(q);
            Anim.FadeIn(list, 3, 120);
        };
        search.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };
        search.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { popup!.IsOpen = false; e.Handled = true; } };
        BuildGrouped();

        if (manageProviders != null)
        {
            root.Children.Add(FloatMenu.Divider());
            var plug = new IconView { Data = Icon("I.Plug"), Size = 15 };
            plug.SetResourceReference(IconView.ForegroundProperty, "Muted");
            root.Children.Add(FloatMenu.Row(plug, L.T("Sağlayıcıları yönet"), "OpenRouter, OpenAI, Gemini, Ollama...", null, false, () => { popup!.IsOpen = false; manageProviders(); }));
        }

        popup = FloatMenu.Show(target, root, placement, 360);
        // Liste açıkken sağlayıcı modelleri yüklenirse yenile (isimler, sayılar)
        void OnCatalog() => target.Dispatcher.BeginInvoke(() =>
        {
            var q = search.Text.Trim();
            var off = scroll.VerticalOffset;
            if (q.Length == 0) BuildGrouped(); else BuildSearch(q);
            scroll.ScrollToVerticalOffset(off);
        });
        ModelCatalog.Changed += OnCatalog;
        popup.Closed += (_, _) => ModelCatalog.Changed -= OnCatalog;
        popup.Opened += (_, _) => target.Dispatcher.BeginInvoke(() => Keyboard.Focus(search), DispatcherPriority.Input);
        target.Dispatcher.BeginInvoke(() => Keyboard.Focus(search), DispatcherPriority.Input);
        return popup;
    }
}
