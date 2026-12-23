using System.Collections.ObjectModel;
using System.IO;

namespace ForkCode.Models;

public sealed class FileNode : ObservableObject
{
    public static readonly HashSet<string> IgnoredDirs = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", "bin", "obj", "node_modules", "__pycache__", ".venv", "venv", "dist", "build", ".next"
    };

    private static readonly FileNode Dummy = new("", false);
    private bool _expanded;
    private bool _loaded;
    private FileGlyph? _glyph;

    public FileNode(string path, bool isDir)
    {
        FullPath = path;
        IsDirectory = isDir;
        Name = Path.GetFileName(path);
        if (isDir) Children.Add(Dummy);
    }

    public string FullPath { get; }
    public string Name { get; }
    public bool IsDirectory { get; }
    public ObservableCollection<FileNode> Children { get; } = new();

    public FileGlyph Glyph => IsDirectory ? FileIcons.Folder(_expanded) : _glyph ??= FileIcons.For(FullPath);

    public bool IsExpanded
    {
        get => _expanded;
        set
        {
            if (!Set(ref _expanded, value)) return;
            Raise(nameof(Glyph));
            if (value && !_loaded) Load();
        }
    }

    public void Load()
    {
        _loaded = true;
        Children.Clear();
        if (!IsDirectory) return;
        try
        {
            foreach (var d in Directory.GetDirectories(FullPath).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (IgnoredDirs.Contains(Path.GetFileName(d))) continue;
                Children.Add(new FileNode(d, true));
            }
            foreach (var f in Directory.GetFiles(FullPath).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                Children.Add(new FileNode(f, false));
        }
        catch { /* izin yoksa geç */ }
    }
}
