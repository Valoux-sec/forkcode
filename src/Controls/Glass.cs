using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using ForkCode.Themes;

namespace ForkCode.Controls;

/// <summary>
/// Cam temasının duvar kağıdı. Bir kez çizilir; keskin hali pencerenin arkasında, bulanık hali cam panellerin içinde kullanılır.
/// Duvar kağıdı sabit olduğu için canlı blur gerekmez, yazarken ekstra maliyeti yoktur.
/// </summary>
public static class Wallpaper
{
    public const double W = 1500, H = 1000;
    // [0] renkli, [1] siyah
    private static readonly BitmapSource?[] SharpCache = new BitmapSource?[2], BlurredCache = new BitmapSource?[2];
    private static readonly string?[] UrlCache = new string?[2];
    private static int Now => ThemeManager.Current?.IsMono == true ? 1 : 0;

    public static BitmapSource Sharp => SharpFor(Now == 1);
    public static BitmapSource Blurred => BlurredCache[Now] ??= Blur(Sharp);
    public static BitmapSource SharpFor(bool mono) => mono ? SharpCache[1] ??= Darken(SharpFor(false)) : SharpCache[0] ??= Render();

    /// <summary>Renkli duvar kağıdından siyah-gri sürüm: dalgaların ışığı kalır, rengi gider.</summary>
    private static BitmapSource Darken(BitmapSource src)
    {
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);
        for (int i = 0; i < px.Length; i += 4)
        {
            double lum = (px[i] * 0.11 + px[i + 1] * 0.59 + px[i + 2] * 0.30) / 255;
            var v = (byte)(Math.Pow(lum, 1.35) * 190);
            px[i] = (byte)Math.Min(255, v + 3); px[i + 1] = v; px[i + 2] = v; px[i + 3] = 255;
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Bulanık hali, HTML editörün arka planı için.</summary>
    public static string BlurredDataUrl
    {
        get
        {
            if (UrlCache[Now] is { } cached) return cached;
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(Blurred));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return UrlCache[Now] = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
        }
    }

    /// <summary>Duvar kağıdının, verilen boyuttaki alanı tamamen kaplayacak şekilde oturduğu dikdörtgen (css cover gibi).</summary>
    public static Rect Cover(double w, double h)
    {
        double k = Math.Max(w / W, h / H);
        return new Rect((w - W * k) / 2, (h - H * k) / 2, W * k, H * k);
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static Brush Linear(double x1, double y1, double x2, double y2, params string[] cols)
    {
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(x1, y1), EndPoint = new Point(x2, y2) };
        for (int i = 0; i < cols.Length; i++) g.GradientStops.Add(new GradientStop(C(cols[i]), i / (double)(cols.Length - 1)));
        return g;
    }

    private static BitmapSource Render()
    {
        var root = new ContainerVisual();
        void Add(Action<DrawingContext> draw, double blur = 0)
        {
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) draw(dc);
            if (blur > 0) v.Effect = new BlurEffect { Radius = blur, RenderingBias = RenderingBias.Quality };
            root.Children.Add(v);
        }
        void Glow(double x, double y, double r, string col)
        {
            var c = C(col);
            var g = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
            Add(dc => dc.DrawEllipse(g, null, new Point(x, y), r, r));
        }
        void Wave(string path, Brush fill, double blur) => Add(dc => dc.DrawGeometry(fill, null, Geometry.Parse(path)), blur);

        Add(dc => dc.DrawRectangle(Linear(500, -30, 890, 980, "#070F46", "#1840BA", "#2EACFF", "#D1FAFF"), null, new Rect(-100, -100, 1700, 1200)));
        Glow(220, 80, 690, "#1471FF");
        Glow(1030, 490, 520, "#B89BFF");
        Wave("M-60 550 C310 75 525 692 866 284 S1340 -220 1640 -130 V1100 H-60 Z", Linear(470, 256, 690, 830, "#6462DF", "#B969FF", "#FD7D94", "#FF9244", "#FFDEB4"), 70);
        Wave("M340 1040 Q820 405 970 248 C1190 -20 1390 -54 1660 68 L1650 1050 Z", Linear(1080, 115, 1450, 645, "#FFB9BD", "#FF6D5D", "#FF492D", "#FFBA50"), 26);
        Glow(1415, 240, 340, "#FF9A68");
        Wave("M-100 337 C308 -22 447 712 946 362 S1390 74 1640 35 V1100 H-100 Z", Linear(560, 327, 403, 864, "#B1EEFF", "#38BCFF", "#166CFF", "#073DCB", "#030E54"), 4);
        Wave("M-100 343 C308 -6 447 731 946 373 S1390 85 1640 38 V1100 H-100 Z", Linear(650, 456, 716, 892, "#125AFF", "#062289", "#04073B", "#0928A0"), 30);
        Glow(180, 580, 430, "#0095FF");
        Wave("M-50 729 C301 412 448 840 917 480 S1425 149 1650 120 V1100 H-60 Z", Linear(782, 452, 944, 675, "#94FAFF", "#379AFF", "#0130E0", "#080859"), 6);
        Wave("M-50 729 C301 444 448 865 917 490 S1425 164 1650 122 V1100 H-60 Z", Linear(800, 502, 1080, 790, "#155FFD", "#2720A5", "#150A5C", "#0B1237"), 26);
        Glow(425, 997, 430, "#3D26FF");
        Glow(1340, 671, 590, "#6225E1");
        Wave("M313 1100 C918 1030 1043 281 1620 380 V1100 Z", Linear(1041, 527, 1333, 900, "#FFC6FB", "#A27BFF", "#453CE2", "#0622A4", "#020F53"), 4);
        Wave("M321 1100 C949 1040 1059 288 1620 386 V1100 Z", Linear(1012, 510, 1320, 960, "#8951FB", "#2825CC", "#071466", "#030A39"), 24);
        Glow(1540, 900, 450, "#1582FF");

        const double s = 1.28;
        var rt = new RenderTargetBitmap((int)(W * s), (int)(H * s), 96 * s, 96 * s, PixelFormats.Pbgra32);
        rt.Render(root);
        rt.Freeze();
        return rt;
    }

    /// <summary>Küçült + 3 tur kutu blur (gauss'a yakın) + doygunluk. Büyütülünce pürüzsüz buzlu cam görünür.</summary>
    private static BitmapSource Blur(BitmapSource src)
    {
        const int w = 300, h = 200, r = 7;
        // Doğrudan ölçeklemek örnekleme gürültüsü yapar, yüksek kalite ile küçült
        var dv = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
        using (var dc = dv.RenderOpen()) dc.DrawImage(src, new Rect(0, 0, w, h));
        var small = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        small.Render(dv);
        var px = new byte[w * h * 4];
        small.CopyPixels(px, w * 4, 0);

        var a = new double[w * h * 3];
        for (int i = 0; i < w * h; i++) for (int c = 0; c < 3; c++) a[i * 3 + c] = px[i * 4 + c];
        var b = new double[a.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            Box(a, b, w, h, 1, 0, r);
            Box(b, a, w, h, 0, 1, r);
        }
        for (int i = 0; i < w * h; i++)
        {
            double lum = a[i * 3] * 0.11 + a[i * 3 + 1] * 0.59 + a[i * 3 + 2] * 0.30;
            for (int c = 0; c < 3; c++) px[i * 4 + c] = (byte)Math.Clamp(lum + (a[i * 3 + c] - lum) * 1.25, 0, 255);
            px[i * 4 + 3] = 255;
        }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    private static void Box(double[] src, double[] dst, int w, int h, int dx, int dy, int r)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 3; c++)
                {
                    double sum = 0;
                    for (int k = -r; k <= r; k++)
                        sum += src[(Math.Clamp(y + dy * k, 0, h - 1) * w + Math.Clamp(x + dx * k, 0, w - 1)) * 3 + c];
                    dst[(y * w + x) * 3 + c] = sum / (2 * r + 1);
                }
    }
}

/// <summary>Pencerenin en arkasındaki duvar kağıdı. Cam olmayan temalarda hiçbir şey çizmez.</summary>
public sealed class GlassBackdrop : FrameworkElement
{
    public static GlassBackdrop? Current { get; private set; }

    public GlassBackdrop()
    {
        Current = this;
        IsHitTestVisible = false;
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        ThemeManager.ThemeChanged += InvalidateVisual;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!ThemeManager.IsGlass || ActualWidth < 1) return;
        dc.DrawImage(Wallpaper.Sharp, Wallpaper.Cover(ActualWidth, ActualHeight));
        dc.DrawRectangle(ThemeManager.Brush("Veil"), null, new Rect(RenderSize));
    }

    /// <summary>Duvar kağıdının, verilen elemanın kendi koordinatlarındaki yeri. Popup'larda da çalışır (ekran üzerinden hesaplar).</summary>
    public static Rect RectIn(Visual v)
    {
        var b = Current;
        if (b is null || b.ActualWidth < 1 || PresentationSource.FromVisual(b) is null || PresentationSource.FromVisual(v) is null) return Rect.Empty;
        var r = Wallpaper.Cover(b.ActualWidth, b.ActualHeight);
        try { return new Rect(v.PointFromScreen(b.PointToScreen(r.TopLeft)), v.PointFromScreen(b.PointToScreen(r.BottomRight))); }
        catch (InvalidOperationException) { return Rect.Empty; }
    }
}

/// <summary>
/// Cam panel: bulanık duvar kağıdı + renk tonu + parlak kenar. Cam olmayan temada sıradan Border gibi davranır.
/// </summary>
public class GlassBorder : Border
{
    /// <summary>false: arkasını yeniden çizmez, sadece ton ve parlak kenar (cam panelin içindeki kutular için).</summary>
    public bool Backdrop { get; set; } = true;
    /// <summary>İçeriği yuvarlak köşelere göre kırp.</summary>
    public bool ClipChild { get; set; }
    /// <summary>Üstteki hafif parlama. Editör panelinde kapalı: içindeki WebView2 ile ton farkı oluşmasın.</summary>
    public bool Gloss { get; set; } = true;
    /// <summary>Parlak kenar çizgisi. Tek parça pencerenin iç bölümlerinde kapalı.</summary>
    public bool Edge { get; set; } = true;

    private Rect _wall = Rect.Empty;

    private static readonly Brush Rim = MakeRim();
    private static readonly Brush Sheen = MakeSheen();

    public GlassBorder()
    {
        Loaded += (_, _) =>
        {
            ThemeManager.ThemeChanged -= InvalidateVisual;
            ThemeManager.ThemeChanged += InvalidateVisual;
            LayoutUpdated -= OnLayoutUpdated;
            LayoutUpdated += OnLayoutUpdated;
            InvalidateVisual();
        };
        Unloaded += (_, _) =>
        {
            ThemeManager.ThemeChanged -= InvalidateVisual;
            LayoutUpdated -= OnLayoutUpdated;
        };
    }

    private static Brush MakeRim()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x42, 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x26, 255, 255, 255), 0.3));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x1E, 255, 255, 255), 0.7));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x2C, 255, 255, 255), 1));
        g.Freeze();
        return g;
    }

    private static Brush MakeSheen()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.75, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x1C, 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.3));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.85));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0x0E, 255, 255, 255), 1));
        g.Freeze();
        return g;
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        // Panel kaydıysa ya da pencere boyutlandıysa arkadaki görüntü de kaymalı
        if (!Backdrop || !ThemeManager.IsGlass || !IsVisible) return;
        var r = GlassBackdrop.RectIn(this);
        if (r.IsEmpty) return;
        if (_wall.IsEmpty || Math.Abs(r.X - _wall.X) > 0.5 || Math.Abs(r.Y - _wall.Y) > 0.5 || Math.Abs(r.Width - _wall.Width) > 0.5 || Math.Abs(r.Height - _wall.Height) > 0.5)
            InvalidateVisual();
    }

    protected override Size ArrangeOverride(Size size)
    {
        var s = base.ArrangeOverride(size);
        if (ClipChild && Child is { } c)
        {
            double r = Math.Max(0, CornerRadius.TopLeft - BorderThickness.Left);
            c.Clip = new RectangleGeometry(new Rect(c.RenderSize), r, r);
        }
        return s;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 3 || h < 3) return;
        if (!ThemeManager.IsGlass) { base.OnRender(dc); return; }

        double rad = Math.Min(CornerRadius.TopLeft, Math.Min(w, h) / 2);
        var rect = new Rect(0, 0, w, h);
        if (Backdrop)
        {
            _wall = GlassBackdrop.RectIn(this);
            dc.DrawRoundedRectangle(ThemeManager.Brush("GlassBase"), null, rect, rad, rad);
            if (!_wall.IsEmpty)
            {
                var img = new ImageBrush(Wallpaper.Blurred) { ViewportUnits = BrushMappingMode.Absolute, Viewport = _wall, Stretch = Stretch.Fill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                img.Freeze();
                dc.DrawRoundedRectangle(img, null, rect, rad, rad);
            }
        }
        dc.DrawRoundedRectangle(Background, null, rect, rad, rad);
        if (Gloss) dc.DrawRoundedRectangle(Sheen, null, rect, rad, rad);
        if (Edge) dc.DrawRoundedRectangle(null, new Pen(Rim, 1), new Rect(0.5, 0.5, w - 1, h - 1), Math.Max(0, rad - 0.5), Math.Max(0, rad - 0.5));
    }
}

/// <summary>Basınca hafif küçülüp bırakınca yaylanan, isteğe bağlı üstüne gelince büyüyen etkileşim (iOS hissi).</summary>
public static class Bounce
{
    public static readonly DependencyProperty PressProperty =
        DependencyProperty.RegisterAttached("Press", typeof(double), typeof(Bounce), new PropertyMetadata(1.0, OnChanged));
    public static readonly DependencyProperty HoverProperty =
        DependencyProperty.RegisterAttached("Hover", typeof(double), typeof(Bounce), new PropertyMetadata(1.0));
    private static readonly DependencyProperty HookedProperty =
        DependencyProperty.RegisterAttached("Hooked", typeof(bool), typeof(Bounce), new PropertyMetadata(false));

    public static double GetPress(DependencyObject d) => (double)d.GetValue(PressProperty);
    public static void SetPress(DependencyObject d, double v) => d.SetValue(PressProperty, v);
    public static double GetHover(DependencyObject d) => (double)d.GetValue(HoverProperty);
    public static void SetHover(DependencyObject d, double v) => d.SetValue(HoverProperty, v);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el || (bool)el.GetValue(HookedProperty)) return;
        el.SetValue(HookedProperty, true);
        el.PreviewMouseLeftButtonDown += (_, _) => Anim.Scale(el, GetPress(el), 160, false);
        el.PreviewMouseLeftButtonUp += (_, _) => Release(el);
        el.LostMouseCapture += (_, _) => Release(el);
        el.MouseEnter += (_, _) => { if (GetHover(el) != 1) Anim.Scale(el, GetHover(el), 420, true); };
        el.MouseLeave += (_, _) => { if (!el.IsMouseCaptured) Anim.Scale(el, 1, 420, true); };
    }

    private static void Release(FrameworkElement el) => Anim.Scale(el, el.IsMouseOver ? GetHover(el) : 1, 520, true);
}
