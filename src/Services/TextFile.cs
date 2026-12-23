using System.IO;
using System.Text;

namespace ForkCode.Services;

/// <summary>Reads and writes text files without changing their encoding, byte order mark or line endings.</summary>
public static class TextFile
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false), Utf8Bom = new UTF8Encoding(true);

    static TextFile() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static (string Text, Encoding Encoding) Read(string path) => Decode(File.ReadAllBytes(path));

    public static (string Text, Encoding Encoding) Decode(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return (Utf8Bom.GetString(b, 3, b.Length - 3), Utf8Bom);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (Encoding.Unicode.GetString(b, 2, b.Length - 2), Encoding.Unicode);
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return (Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2), Encoding.BigEndianUnicode);
        try { return (new UTF8Encoding(false, true).GetString(b), Utf8); }
        catch (DecoderFallbackException)
        {
            var ansi = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
            return (ansi.GetString(b), ansi);
        }
    }

    public static void Write(string path, string text, Encoding? encoding = null)
    {
        encoding ??= Utf8;
        // A character the old code page does not have would be lost as "?": such a file becomes UTF-8.
        if (encoding.IsSingleByte && encoding.GetString(encoding.GetBytes(text)) != text) encoding = Utf8;
        File.WriteAllText(path, text, encoding);
    }

    /// <summary>Gives new text the line endings of the file it goes into.</summary>
    public static string MatchLineEndings(string text, string? existing) =>
        existing != null && existing.Contains("\r\n") && text.Contains('\n') && !text.Contains("\r\n") ? text.Replace("\n", "\r\n") : text;
}
