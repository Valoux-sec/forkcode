using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ForkCode.Services;

/// <summary>
/// Agent için bilgisayar kullanımı: ekran / pencere görüntüsü, fare, klavye, pencere listesi.
/// Koordinatlar her zaman SON ekran görüntüsünün piksel uzayındadır; gerçek ekrana burada çevrilir.
/// </summary>
public static class ComputerUse
{
    private const int MaxSide = 1568;

    // Son görüntünün ekrandaki yeri ve ölçeği (görüntü pikseli → ekran pikseli)
    private static int _originX, _originY;
    private static double _scale = 1;
    private static bool _hasShot;

    public sealed record Shot(byte[] Jpeg, BitmapSource Preview, int Width, int Height, string Description);

    // ======================================================================= Görüntü
    public static Shot Screenshot(string? app)
    {
        IntPtr hwnd = IntPtr.Zero;
        string what;
        int x, y, w, h;
        BitmapSource src;
        if (!string.IsNullOrWhiteSpace(app))
        {
            var win = FindWindow(app!) ?? throw new ToolException($"No visible window matches '{app}'. Call list_windows to see what is open.");
            hwnd = win.Handle;
            if (IsIconic(hwnd)) { ShowWindow(hwnd, 9); Thread.Sleep(250); }
            var r = WindowRect(hwnd);
            x = r.Left; y = r.Top; w = r.Right - r.Left; h = r.Bottom - r.Top;
            if (w < 2 || h < 2) throw new ToolException($"Window '{win.Title}' has no visible area.");
            var cap = CaptureWindow(hwnd, w, h);
            if (cap is null || IsBlank(cap))
            {
                // Bazı uygulamalar PrintWindow'a boş döner: öne getirip ekrandan al
                SendKeys([0x12], down: true); SendKeys([0x12], down: false);
                SetForegroundWindow(hwnd);
                Thread.Sleep(300);
                cap = CaptureScreen(x, y, w, h);
            }
            src = cap;
            what = $"window \"{win.Title}\" ({win.Process})";
        }
        else
        {
            x = GetSystemMetrics(76); y = GetSystemMetrics(77); w = GetSystemMetrics(78); h = GetSystemMetrics(79);
            src = CaptureScreen(x, y, w, h);
            what = "full screen";
        }

        double scale = Math.Min(1.0, (double)MaxSide / Math.Max(w, h));
        BitmapSource img = src;
        if (scale < 1) img = new TransformedBitmap(src, new ScaleTransform(scale, scale));
        img.Freeze();

        var enc = new JpegBitmapEncoder { QualityLevel = 82 };
        enc.Frames.Add(BitmapFrame.Create(img));
        using var ms = new MemoryStream();
        enc.Save(ms);

        _originX = x; _originY = y; _scale = scale; _hasShot = true;
        int iw = img.PixelWidth, ih = img.PixelHeight;
        var desc = $"Screenshot of {what}, {iw}x{ih} px. Use pixel coordinates in this image for mouse_click and scroll.";
        return new Shot(ms.ToArray(), img, iw, ih, desc);
    }

    private static BitmapSource CaptureScreen(int x, int y, int w, int h)
    {
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, h);
        try
        {
            var old = SelectObject(mem, bmp);
            BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020 | 0x40000000);
            SelectObject(mem, old);
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        finally { DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
    }

    private static BitmapSource? CaptureWindow(IntPtr hwnd, int w, int h)
    {
        // PrintWindow tüm pencere dikdörtgenini (görünmez kenarlar dahil) çizer; sonra DWM sınırına kırpılır.
        GetWindowRect(hwnd, out var full);
        var vis = WindowRect(hwnd);
        int fw = full.Right - full.Left, fh = full.Bottom - full.Top;
        if (fw < w || fh < h) { fw = w; fh = h; full = vis; }
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, fw, fh);
        try
        {
            var old = SelectObject(mem, bmp);
            bool ok = PrintWindow(hwnd, mem, 2); // PW_RENDERFULLCONTENT: GPU/WebView içerikleri de gelsin
            SelectObject(mem, old);
            if (!ok) return null;
            BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            int ox = Math.Max(0, vis.Left - full.Left), oy = Math.Max(0, vis.Top - full.Top);
            if (ox > 0 || oy > 0 || fw != w || fh != h)
                src = new CroppedBitmap(src, new Int32Rect(ox, oy, Math.Min(w, fw - ox), Math.Min(h, fh - oy)));
            src.Freeze();
            return src;
        }
        finally { DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
    }

    private static bool IsBlank(BitmapSource src)
    {
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[4];
        int lit = 0, samples = 0;
        for (int yy = 0; yy < 12; yy++)
            for (int xx = 0; xx < 12; xx++)
            {
                conv.CopyPixels(new Int32Rect(Math.Min(w - 1, (xx * 2 + 1) * w / 24), Math.Min(h - 1, (yy * 2 + 1) * h / 24), 1, 1), px, 4, 0);
                samples++;
                if (px[0] + px[1] + px[2] > 24) lit++;
            }
        return lit < samples / 20;
    }

    // ======================================================================= Pencereler
    public sealed record WindowInfo(IntPtr Handle, string Title, string Process, int Width, int Height);

    public static List<WindowInfo> Windows()
    {
        var list = new List<WindowInfo>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            int len = GetWindowTextLength(h);
            if (len == 0) return true;
            var sb = new StringBuilder(len + 1);
            GetWindowText(h, sb, sb.Capacity);
            var r = WindowRect(h);
            int w = r.Right - r.Left, ht = r.Bottom - r.Top;
            if (w < 40 || ht < 40) return true;
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true; // gizli UWP pencereleri
            GetWindowThreadProcessId(h, out uint pid);
            string proc = "";
            try { proc = Process.GetProcessById((int)pid).ProcessName; } catch { }
            list.Add(new WindowInfo(h, sb.ToString(), proc, w, ht));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static string ListWindows()
    {
        var sb = new StringBuilder();
        foreach (var w in Windows()) sb.AppendLine($"{w.Process}  |  {w.Title}  ({w.Width}x{w.Height})");
        return sb.Length == 0 ? "(no visible windows)" : sb.ToString();
    }

    public static WindowInfo? FindWindow(string app)
    {
        var q = app.Trim();
        if (q.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) q = q[..^4];
        var all = Windows();
        return all.Where(w => w.Process.Equals(q, StringComparison.OrdinalIgnoreCase)).MaxBy(w => w.Width * w.Height)
            ?? all.Where(w => w.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).MaxBy(w => w.Width * w.Height)
            ?? all.Where(w => w.Process.Contains(q, StringComparison.OrdinalIgnoreCase)).MaxBy(w => w.Width * w.Height);
    }

    public static string Focus(string app)
    {
        var w = FindWindow(app) ?? throw new ToolException($"No visible window matches '{app}'.");
        if (IsIconic(w.Handle)) ShowWindow(w.Handle, 9);
        // Ön plana getirme kısıtını aşmak için Alt'a basıp bırak
        SendKeys([0x12], down: true); SendKeys([0x12], down: false);
        SetForegroundWindow(w.Handle);
        Thread.Sleep(200);
        return $"Focused \"{w.Title}\" ({w.Process}). Take a new screenshot before clicking.";
    }

    // ======================================================================= Fare
    private static (int X, int Y) ToScreen(int x, int y)
    {
        if (!_hasShot) throw new ToolException("Take a screenshot first; coordinates are relative to the last screenshot.");
        return (_originX + (int)Math.Round(x / _scale), _originY + (int)Math.Round(y / _scale));
    }

    public static string Click(int x, int y, string button, bool twice)
    {
        var (sx, sy) = ToScreen(x, y);
        SetCursorPos(sx, sy);
        Thread.Sleep(30);
        uint down, up;
        switch ((button ?? "left").ToLowerInvariant())
        {
            case "right": down = 0x0008; up = 0x0010; break;
            case "middle": down = 0x0020; up = 0x0040; break;
            default: down = 0x0002; up = 0x0004; break;
        }
        int n = twice ? 2 : 1;
        for (int i = 0; i < n; i++) { Mouse(down, 0); Mouse(up, 0); if (twice) Thread.Sleep(40); }
        Thread.Sleep(120);
        return $"{(twice ? "Double-clicked" : "Clicked")} {button ?? "left"} at ({x}, {y}).";
    }

    public static string Scroll(int x, int y, string direction, int amount)
    {
        var (sx, sy) = ToScreen(x, y);
        SetCursorPos(sx, sy);
        amount = Math.Clamp(amount, 1, 30);
        var d = (direction ?? "down").ToLowerInvariant();
        bool horizontal = d is "left" or "right";
        int delta = (d is "up" or "right" ? 120 : -120) * amount;
        Mouse(horizontal ? 0x01000u : 0x0800u, delta);
        Thread.Sleep(150);
        return $"Scrolled {d} by {amount} at ({x}, {y}).";
    }

    private static void Mouse(uint flags, int data)
    {
        var inp = new INPUT { type = 0, U = new InputUnion { mi = new MOUSEINPUT { dwFlags = flags, mouseData = unchecked((uint)data) } } };
        SendInput(1, [inp], Marshal.SizeOf<INPUT>());
    }

    // ======================================================================= Klavye
    public static string Type(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var ch in text.Replace("\r\n", "\n"))
        {
            if (ch == '\n') { inputs.Add(Key(0x0D, false)); inputs.Add(Key(0x0D, true)); continue; }
            if (ch == '\t') { inputs.Add(Key(0x09, false)); inputs.Add(Key(0x09, true)); continue; }
            inputs.Add(new INPUT { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 0x0004 } } });
            inputs.Add(new INPUT { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 0x0004 | 0x0002 } } });
        }
        // Parça parça gönder ki hedef uygulama yetişsin
        for (int i = 0; i < inputs.Count; i += 40)
        {
            var chunk = inputs.Skip(i).Take(40).ToArray();
            SendInput((uint)chunk.Length, chunk, Marshal.SizeOf<INPUT>());
            Thread.Sleep(15);
        }
        return $"Typed {text.Length} characters.";
    }

    private static readonly Dictionary<string, ushort> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12, ["win"] = 0x5B, ["windows"] = 0x5B, ["cmd"] = 0x5B, ["super"] = 0x5B,
        ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B, ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E,
        ["space"] = 0x20, ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27, ["home"] = 0x24, ["end"] = 0x23,
        ["pageup"] = 0x21, ["pagedown"] = 0x22, ["insert"] = 0x2D, ["capslock"] = 0x14, ["printscreen"] = 0x2C, ["menu"] = 0x5D,
    };

    public static string PressKeys(string combo)
    {
        var seqs = combo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var seq in seqs)
        {
            var vks = new List<ushort>();
            foreach (var part in seq.Split('+', StringSplitOptions.RemoveEmptyEntries))
            {
                if (Named.TryGetValue(part, out var vk)) vks.Add(vk);
                else if (part.Length > 1 && (part[0] is 'f' or 'F') && int.TryParse(part[1..], out var fn) && fn is >= 1 and <= 24) vks.Add((ushort)(0x6F + fn));
                else if (part.Length == 1)
                {
                    short scan = VkKeyScan(part[0]);
                    if (scan == -1) throw new ToolException($"Unknown key '{part}'.");
                    vks.Add((ushort)(scan & 0xFF));
                }
                else throw new ToolException($"Unknown key '{part}'. Use names like ctrl, shift, alt, win, enter, tab, esc, f5, a.");
            }
            SendKeys(vks, down: true);
            SendKeys(Enumerable.Reverse(vks).ToList(), down: false);
            Thread.Sleep(60);
        }
        Thread.Sleep(100);
        return $"Pressed {combo}.";
    }

    private static void SendKeys(IList<ushort> vks, bool down)
    {
        var arr = vks.Select(v => Key(v, !down)).ToArray();
        SendInput((uint)arr.Length, arr, Marshal.SizeOf<INPUT>());
    }

    private static INPUT Key(ushort vk, bool up)
    {
        uint flags = up ? 0x0002u : 0;
        if (vk is 0x25 or 0x26 or 0x27 or 0x28 or 0x2D or 0x2E or 0x24 or 0x23 or 0x21 or 0x22 or 0x5B) flags |= 0x0001; // extended
        return new INPUT { type = 1, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = flags } } };
    }

    // ======================================================================= Win32
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    private static RECT WindowRect(IntPtr h)
    {
        if (DwmGetWindowAttribute(h, 9, out RECT r, Marshal.SizeOf<RECT>()) == 0) return r; // gölgesiz gerçek sınır
        GetWindowRect(h, out r);
        return r;
    }

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScan(char ch);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
}
