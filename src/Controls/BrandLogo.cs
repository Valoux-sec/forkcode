using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ForkCode.Controls;

/// <summary>
/// Model üreticisi / sağlayıcı için küçük logo rozeti. Hepsi vektörle elle çizildi (resim dosyası yok);
/// tanınan markalar için sade bir işaret, diğerleri için renkli harf rozeti.
/// </summary>
public sealed class BrandLogo : FrameworkElement
{
    public static readonly DependencyProperty VendorProperty = DependencyProperty.Register(
        nameof(Vendor), typeof(string), typeof(BrandLogo), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(BrandLogo), new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Vendor { get => (string)GetValue(VendorProperty); set => SetValue(VendorProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public BrandLogo() { VerticalAlignment = VerticalAlignment.Center; SnapsToDevicePixels = false; }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    /// <summary>Sağlayıcı id'sini logo anahtarına çevir.</summary>
    public static string ForProvider(string provider) => provider switch { "gemini" => "google", _ => provider };

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

    private static readonly Dictionary<string, (string Bg, string Fg, string Letter)> Monograms = new()
    {
        ["deepseek"] = ("#4D6BFE", "#FFFFFF", "D"), ["qwen"] = ("#615CED", "#FFFFFF", "Q"), ["moonshot"] = ("#16191E", "#FFFFFF", "K"),
        ["zhipu"] = ("#3859FF", "#FFFFFF", "Z"), ["nvidia"] = ("#76B900", "#FFFFFF", "N"), ["cohere"] = ("#39594D", "#FFFFFF", "C"),
        ["ollama"] = ("#F2F2F2", "#111111", "O"), ["groq"] = ("#F55036", "#FFFFFF", "g"),
    };

    protected override void OnRender(DrawingContext dc)
    {
        double s = Size, c = s / 2;
        var v = (Vendor ?? "").ToLowerInvariant();
        var tile = new Rect(0, 0, s, s);
        double r = s * 0.26;
        var white = Brushes.White;

        switch (v)
        {
            case "anthropic":
            {
                dc.DrawRoundedRectangle(B("#D97757"), null, tile, r, r);
                // Yıldız patlaması: 12 ışın
                var pen = new Pen(white, s * 0.085) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6 + 0.13, len = (i % 2 == 0 ? 0.31 : 0.24) * s;
                    dc.DrawLine(pen, new Point(c + Math.Cos(a) * s * 0.06, c + Math.Sin(a) * s * 0.06), new Point(c + Math.Cos(a) * len, c + Math.Sin(a) * len));
                }
                break;
            }
            case "openai":
            {
                dc.DrawRoundedRectangle(B("#0D0D0F"), new Pen(B("#3A3A40"), Math.Max(0.6, s * 0.04)), tile, r, r);
                // Altı yapraklı düğüm
                var pen = new Pen(white, s * 0.07);
                for (int i = 0; i < 6; i++)
                {
                    dc.PushTransform(new RotateTransform(i * 60, c, c));
                    dc.DrawEllipse(null, pen, new Point(c, c - s * 0.13), s * 0.09, s * 0.19);
                    dc.Pop();
                }
                break;
            }
            case "google":
            {
                dc.DrawRoundedRectangle(B("#17181C"), null, tile, r, r);
                // Gemini: dört köşeli parıltı
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    double k = s * 0.36;
                    ctx.BeginFigure(new Point(c, c - k), true, true);
                    ctx.QuadraticBezierTo(new Point(c, c), new Point(c + k, c), true, false);
                    ctx.QuadraticBezierTo(new Point(c, c), new Point(c, c + k), true, false);
                    ctx.QuadraticBezierTo(new Point(c, c), new Point(c - k, c), true, false);
                    ctx.QuadraticBezierTo(new Point(c, c), new Point(c, c - k), true, false);
                }
                g.Freeze();
                var grad = new LinearGradientBrush(C("#4F8DF7"), C("#B16CEA"), new Point(0, 1), new Point(1, 0));
                dc.DrawGeometry(grad, null, g);
                break;
            }
            case "meta":
            {
                dc.DrawRoundedRectangle(B("#0866FF"), null, tile, r, r);
                var inf = (Geometry)Application.Current.FindResource("I.Infinity");
                double k = s / 24 * 0.78;
                dc.PushTransform(new TransformGroup { Children = { new ScaleTransform(k, k), new TranslateTransform(c - 12 * k, c - 12 * k) } });
                dc.DrawGeometry(null, new Pen(white, 2.3) { LineJoin = PenLineJoin.Round }, inf);
                dc.Pop();
                break;
            }
            case "mistral":
            {
                dc.DrawRoundedRectangle(B("#1A1A1A"), null, tile, r, r);
                // Basamaklı "M": renkli şeritler
                string[] rows = ["#FFD800", "#FFAF00", "#FF8205", "#FA500F", "#E10500"];
                double u = s * 0.12, x0 = c - 2.5 * u, y0 = c - 2.5 * u;
                int[][] cols = [[0, 4], [0, 1, 3, 4], [0, 2, 4], [0, 4], [0, 4]];
                for (int row = 0; row < 5; row++)
                    foreach (var col in cols[row])
                        dc.DrawRectangle(B(rows[row]), null, new Rect(x0 + col * u, y0 + row * u, u + 0.3, u + 0.3));
                break;
            }
            case "xai":
            {
                dc.DrawRoundedRectangle(B("#000000"), new Pen(B("#3A3A40"), Math.Max(0.6, s * 0.04)), tile, r, r);
                var pen = new Pen(white, s * 0.09) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(pen, new Point(s * 0.28, s * 0.26), new Point(s * 0.72, s * 0.74));
                dc.DrawLine(pen, new Point(s * 0.72, s * 0.26), new Point(s * 0.56, s * 0.43));
                dc.DrawLine(pen, new Point(s * 0.44, s * 0.57), new Point(s * 0.28, s * 0.74));
                break;
            }
            case "microsoft":
            {
                double g2 = s * 0.06, q = (s - g2) / 2 * 0.86, o = (s - (2 * q + g2)) / 2;
                dc.DrawRectangle(B("#F25022"), null, new Rect(o, o, q, q));
                dc.DrawRectangle(B("#7FBA00"), null, new Rect(o + q + g2, o, q, q));
                dc.DrawRectangle(B("#00A4EF"), null, new Rect(o, o + q + g2, q, q));
                dc.DrawRectangle(B("#FFB900"), null, new Rect(o + q + g2, o + q + g2, q, q));
                break;
            }
            case "openrouter":
            {
                dc.DrawRoundedRectangle(B("#6467F2"), null, tile, r, r);
                DrawIcon(dc, "I.Route", s, white);
                break;
            }
            case "custom":
            {
                dc.DrawRoundedRectangle(B("#3A3A42"), null, tile, r, r);
                DrawIcon(dc, "I.Plug", s, white);
                break;
            }
            case "deepseek":
            {
                dc.DrawRoundedRectangle(B("#4D6BFE"), null, tile, r, r);
                // Balina
                Shape(dc, s, "M5.6,13.1 C7,9 10.9,7.1 14.4,7.8 C17.9,8.5 20.3,11.2 19.8,13.9 C19.3,16.8 15.9,18.1 12.5,17.6 C9.6,17.1 7.4,15.7 6.2,14.5 L3,16.9 L4,13.7 L2.3,10.5 Z", white, null);
                Shape(dc, s, "M11,17.4 C11.6,15.6 13.2,14.6 15.2,14.6", null, new Pen(B("#4D6BFE"), 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
                dc.DrawEllipse(B("#4D6BFE"), null, new Point(s * 16.9 / 24, s * 11.6 / 24), s * 0.95 / 24, s * 0.95 / 24);
                break;
            }
            case "moonshot":
            {
                dc.DrawRoundedRectangle(B("#111317"), new Pen(B("#2E3138"), Math.Max(0.6, s * 0.04)), tile, r, r);
                double k = s / 24;
                var moon = new CombinedGeometry(GeometryCombineMode.Exclude,
                    new EllipseGeometry(new Point(11.2 * k, 12.8 * k), 6.6 * k, 6.6 * k),
                    new EllipseGeometry(new Point(14.6 * k, 10.2 * k), 5.6 * k, 5.6 * k));
                dc.DrawGeometry(white, null, moon);
                dc.DrawEllipse(B("#1783FF"), null, new Point(17.6 * k, 6.4 * k), 1.8 * k, 1.8 * k);
                break;
            }
            case "zhipu":
            {
                var g = new LinearGradientBrush(C("#2D4BFF"), C("#6A8DFF"), new Point(0, 1), new Point(1, 0)); g.Freeze();
                dc.DrawRoundedRectangle(g, null, tile, r, r);
                Shape(dc, s, "M7,7.4 L17,7.4 L7,16.6 L17,16.6", null, new Pen(white, 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
                dc.DrawEllipse(B("#B9C8FF"), null, new Point(s * 12 / 24, s * 12 / 24), s * 1.2 / 24, s * 1.2 / 24);
                break;
            }
            case "qwen":
            {
                var g = new LinearGradientBrush(C("#5B4FE6"), C("#A06BFF"), new Point(0, 1), new Point(1, 0)); g.Freeze();
                dc.DrawRoundedRectangle(g, null, tile, r, r);
                Shape(dc, s, "M12,5.4 L17.7,8.7 L17.7,15.3 L12,18.6 L6.3,15.3 L6.3,8.7 Z M15,15 L19,19", null,
                    new Pen(white, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
                break;
            }
            case "minimax":
            {
                var g = new LinearGradientBrush(C("#E2167E"), C("#FE603C"), new Point(0, 1), new Point(1, 0)); g.Freeze();
                dc.DrawRoundedRectangle(g, null, tile, r, r);
                Shape(dc, s, "M6.3,10 L6.3,14 M9.15,7.5 L9.15,16.5 M12,5.5 L12,18.5 M14.85,8.5 L14.85,15.5 M17.7,10.5 L17.7,13.5", null,
                    new Pen(white, 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
                break;
            }
            case "cohere":
            {
                dc.DrawRoundedRectangle(B("#F2EFE8"), null, tile, r, r);
                double k = s / 24;
                dc.DrawEllipse(B("#39594D"), null, new Point(10.6 * k, 9.4 * k), 6.2 * k, 4.3 * k);
                dc.DrawEllipse(B("#D18EE2"), null, new Point(16.4 * k, 15.6 * k), 3.3 * k, 3.3 * k);
                dc.DrawEllipse(B("#FF7759"), null, new Point(8.2 * k, 16.6 * k), 2.6 * k, 2.6 * k);
                break;
            }
            case "nvidia":
            {
                dc.DrawRoundedRectangle(B("#76B900"), null, tile, r, r);
                double k = s / 24;
                dc.DrawEllipse(null, new Pen(white, 1.9 * k), new Point(12 * k, 12 * k), 7.4 * k, 4.8 * k);
                dc.DrawEllipse(white, null, new Point(12 * k, 12 * k), 2.5 * k, 2.5 * k);
                break;
            }
            case "ollama":
            {
                dc.DrawRoundedRectangle(B("#FFFFFF"), null, tile, r, r);
                var pen = new Pen(B("#111111"), 1.5) { LineJoin = PenLineJoin.Round };
                Shape(dc, s, "M8.2,10 L8.2,5.8 C8.2,4.6 10.4,4.6 10.4,5.8 L10.4,9.2 M13.6,9.2 L13.6,5.8 C13.6,4.6 15.8,4.6 15.8,5.8 L15.8,10 M6.6,15.6 C6.6,11.6 8.9,9.3 12,9.3 C15.1,9.3 17.4,11.6 17.4,15.6 C17.4,18.4 15.3,19.6 12,19.6 C8.7,19.6 6.6,18.4 6.6,15.6 Z", null, pen);
                double k = s / 24;
                dc.DrawEllipse(B("#111111"), null, new Point(9.8 * k, 13.6 * k), 0.85 * k, 0.85 * k);
                dc.DrawEllipse(B("#111111"), null, new Point(14.2 * k, 13.6 * k), 0.85 * k, 0.85 * k);
                Shape(dc, s, "M10.4,16.6 C10.4,15.6 13.6,15.6 13.6,16.6 C13.6,17.7 10.4,17.7 10.4,16.6 Z", null, new Pen(B("#111111"), 1.1));
                break;
            }
            case "groq":
            {
                dc.DrawRoundedRectangle(B("#F55036"), null, tile, r, r);
                var pen = new Pen(white, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                Shape(dc, s, "M7.7,10.6 A4,4 0 1 0 15.7,10.6 A4,4 0 1 0 7.7,10.6 Z M15.7,10.6 L15.7,15.2 C15.7,18 13.9,19.4 11.7,19.4 C10.4,19.4 9.3,18.9 8.5,18.1", null, pen);
                break;
            }
            case "perplexity":
            {
                dc.DrawRoundedRectangle(B("#1F7A80"), null, tile, r, r);
                Shape(dc, s, "M12,4.5 L12,19.5 M6.5,8 L12,12 L17.5,8 M6.5,8 L6.5,15.5 L12,12 L17.5,15.5 L17.5,8", null,
                    new Pen(white, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
                break;
            }
            case "amazon":
            {
                dc.DrawRoundedRectangle(B("#232F3E"), null, tile, r, r);
                Shape(dc, s, "M5.5,12.5 C9.5,15.5 14.5,15.5 18.5,12.5 M15.8,12 L18.6,12.4 L18.2,15.2", null,
                    new Pen(B("#FF9900"), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
                break;
            }
            default:
            {
                // Tanınmayan üretici: isimden türeyen renkte, nötr bir parıltı işareti (harf yok)
                string[] palette = ["#5B6CF0", "#0EA5A4", "#D9488F", "#E07A2E", "#7C5CE6", "#2E9BD6", "#4C9A5A", "#B45AD1"];
                int hsh = 0;
                foreach (var ch in v) hsh = hsh * 31 + ch;
                dc.DrawRoundedRectangle(B(palette[Math.Abs(hsh) % palette.Length]), null, tile, r, r);
                DrawIcon(dc, "I.Sparkle", s, white);
                break;
            }
        }
    }

    /// <summary>24x24 tasarım uzayındaki yol verisini logo boyutuna ölçekleyip çizer.</summary>
    private static void Shape(DrawingContext dc, double s, string data, Brush? fill, Pen? pen)
    {
        var g = Geometry.Parse(data);
        double k = s / 24;
        dc.PushTransform(new ScaleTransform(k, k));
        dc.DrawGeometry(fill, pen, g);
        dc.Pop();
    }
    private static void DrawIcon(DrawingContext dc, string key, double s, Brush fg)
    {
        var g = (Geometry)Application.Current.FindResource(key);
        double k = s / 24 * 0.66;
        dc.PushTransform(new TransformGroup { Children = { new ScaleTransform(k, k), new TranslateTransform(s / 2 - 12 * k, s / 2 - 12 * k) } });
        dc.DrawGeometry(null, new Pen(fg, 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g);
        dc.Pop();
    }
}
