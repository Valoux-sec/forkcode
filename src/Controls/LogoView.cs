using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ForkCode.Controls;

/// <summary>
/// ForkCode logosu: yuvarlatılmış karo içinde iki daldan tek noktaya birleşen "çatal" işareti.
/// Tamamen kodla çizilir; dosya/emoji kullanılmaz.
/// </summary>
public sealed class LogoView : FrameworkElement
{
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(LogoView),
        new FrameworkPropertyMetadata(28.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>true: sadece işaret (karo yok), başlık çubuğu gibi küçük yerler için.</summary>
    public static readonly DependencyProperty MarkOnlyProperty = DependencyProperty.Register(
        nameof(MarkOnly), typeof(bool), typeof(LogoView),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public bool MarkOnly { get => (bool)GetValue(MarkOnlyProperty); set => SetValue(MarkOnlyProperty, value); }

    public LogoView()
    {
        Themes.ThemeManager.ThemeChanged += InvalidateVisual;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    protected override void OnRender(DrawingContext dc)
    {
        var res = Application.Current.Resources;
        Draw(dc, Size, MarkOnly,
            (res["Raised"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x2B, 0x2B, 0x33),
            (res["Surface"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x14, 0x14, 0x18),
            (res["BorderStrong"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x3A, 0x3A, 0x44),
            (res["Text"] as SolidColorBrush)?.Color ?? Colors.White,
            (res["Accent"] as SolidColorBrush)?.Color ?? Color.FromRgb(0x5B, 0x9B, 0xFF));
    }

    public static void Draw(DrawingContext dc, double size, bool markOnly, Color tileTop, Color tileBottom, Color border, Color mark, Color accent)
    {
        double k = size / 64.0;
        dc.PushTransform(new ScaleTransform(k, k));

        if (!markOnly)
        {
            var tile = new LinearGradientBrush(tileTop, tileBottom, 90);
            dc.DrawRoundedRectangle(tile, new Pen(new SolidColorBrush(border), 1.2), new Rect(2, 2, 60, 60), 15, 15);
        }

        double w = markOnly ? 6.5 : 4.6;
        double r = markOnly ? 6.5 : 4.6;
        var markBrush = new SolidColorBrush(mark);
        var pen = new Pen(markBrush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        // Koordinatlar: markOnly ise işareti tüm kareye yay
        double lx = markOnly ? 16 : 22, rx = markOnly ? 48 : 42, ty = markOnly ? 12 : 19, by = markOnly ? 52 : 46, cx = 32;
        var branches = Geometry.Parse(
            FormattableString.Invariant($"M{lx},{ty + r} C{lx},{ty + 15} {cx},{ty + 12} {cx},{by - r} M{rx},{ty + r} C{rx},{ty + 15} {cx},{ty + 12} {cx},{by - r}"));
        dc.DrawGeometry(null, pen, branches);

        var ring = new Pen(markBrush, w * 0.85);
        dc.DrawEllipse(null, ring, new Point(lx, ty), r - w * 0.42, r - w * 0.42);
        dc.DrawEllipse(null, ring, new Point(rx, ty), r - w * 0.42, r - w * 0.42);
        dc.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, by), r + 0.6, r + 0.6);

        dc.Pop();
    }

    /// <summary>`ForkCode.exe --export-icon dosya.ico`: logodan çok boyutlu .ico üretir (exe ikonu için).</summary>
    public static void ExportIco(string path)
    {
        int[] sizes = [16, 24, 32, 48, 64, 128, 256];
        var pngs = new List<byte[]>();
        foreach (var s in sizes)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
                Draw(dc, s, false, Color.FromRgb(0x2E, 0x2E, 0x36), Color.FromRgb(0x15, 0x15, 0x19), Color.FromRgb(0x44, 0x44, 0x4E),
                    Color.FromRgb(0xF2, 0xF2, 0xF4), Color.FromRgb(0x5B, 0x9B, 0xFF));
            var bmp = new RenderTargetBitmap(s, s, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            enc.Save(ms);
            pngs.Add(ms.ToArray());
        }

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length);
            w.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
    }
}
