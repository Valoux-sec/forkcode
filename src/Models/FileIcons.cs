using System.IO;
using System.Windows;
using System.Windows.Media;

namespace ForkCode.Models;

/// <summary>Dosya uzantısına göre çizgi ikon + renk (geometri ikon setinden).</summary>
public sealed record FileGlyph(Geometry Icon, Brush Color);

public static class FileIcons
{
    private static readonly Dictionary<string, Brush> Brushes = new();

    private static Brush B(string hex)
    {
        if (Brushes.TryGetValue(hex, out var b)) return b;
        b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return Brushes[hex] = b;
    }

    private static Geometry G(string key) => Application.Current.TryFindResource(key) as Geometry ?? Geometry.Empty;

    public static readonly Brush FolderBrush = B("#8C97A8");

    public static FileGlyph Folder(bool open) => new(G(open ? "I.FolderOpen" : "I.Folder"), FolderBrush);

    public static FileGlyph For(string path)
    {
        var name = Path.GetFileName(path).ToLowerInvariant();
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (name is ".gitignore" or ".gitattributes" or ".editorconfig") return new(G("I.Sliders"), B("#8C97A8"));
        return ext switch
        {
            ".cs" or ".csx" => new(G("I.FileCode"), B("#A884F3")),
            ".js" or ".mjs" or ".cjs" or ".jsx" => new(G("I.FileCode"), B("#E8C547")),
            ".ts" or ".tsx" => new(G("I.FileCode"), B("#4A90E2")),
            ".py" or ".pyw" => new(G("I.FileCode"), B("#5AA0D8")),
            ".go" => new(G("I.FileCode"), B("#4FC3D9")),
            ".rs" => new(G("I.FileCode"), B("#DE9C6B")),
            ".java" or ".kt" or ".kts" => new(G("I.FileCode"), B("#E07B39")),
            ".c" or ".h" or ".cpp" or ".cc" or ".hpp" or ".cxx" => new(G("I.FileCode"), B("#6C9BD2")),
            ".php" => new(G("I.FileCode"), B("#8892BF")),
            ".rb" => new(G("I.FileCode"), B("#D9534F")),
            ".swift" or ".dart" => new(G("I.FileCode"), B("#F0754B")),
            ".ps1" or ".psm1" or ".sh" or ".bat" or ".cmd" => new(G("I.Terminal"), B("#6FB3E8")),
            ".html" or ".htm" => new(G("I.FileCode"), B("#E8704A")),
            ".css" or ".scss" or ".less" => new(G("I.Braces"), B("#5AA6E8")),
            ".xaml" or ".xml" or ".axaml" => new(G("I.FileCode"), B("#E59A4C")),
            ".csproj" or ".sln" or ".props" or ".targets" or ".vbproj" or ".fsproj" => new(G("I.Hammer"), B("#A884F3")),
            ".json" or ".jsonc" => new(G("I.Braces"), B("#D9C45A")),
            ".yaml" or ".yml" or ".toml" or ".ini" or ".cfg" or ".config" or ".env" => new(G("I.Sliders"), B("#9AA5B5")),
            ".md" or ".mdx" => new(G("I.Book"), B("#5AA6E8")),
            ".txt" or ".log" => new(G("I.FileText"), B("#9AA5B5")),
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".svg" or ".ico" or ".bmp" or ".webp" => new(G("I.Image"), B("#C07AD8")),
            ".lock" => new(G("I.FileText"), B("#7C8594")),
            _ => new(G("I.File"), B("#8C97A8")),
        };
    }
}
