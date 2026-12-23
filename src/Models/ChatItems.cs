using ForkCode.Services;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ForkCode.Models;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public abstract class ChatItem : ObservableObject { }

public sealed class UserChatItem : ChatItem
{
    public string Text { get; init; } = "";
    public string? ContextFile { get; init; }
    public bool HasContext => !string.IsNullOrEmpty(ContextFile);
    /// <summary>Router'ın bu mesaj için seçtiği model/effort etiketi.</summary>
    public string? Route { get; init; }
    public bool HasRoute => !string.IsNullOrEmpty(Route);
    /// <summary>Mesaja eklenen resim/dosyalar (balonda chip olarak görünür).</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = [];
    public bool HasAttachments => Attachments.Count > 0;
}

/// <summary>Composer'a eklenen resim ya da dosya.</summary>
public sealed class Attachment
{
    public string Name { get; init; } = "";
    public string? Path { get; init; }
    /// <summary>Resimse modele gidecek veri (PNG/JPEG).</summary>
    public byte[]? ImageData { get; init; }
    public string MediaType { get; init; } = "image/png";
    public System.Windows.Media.ImageSource? Thumb { get; init; }
    public bool IsImage => ImageData != null;
    public bool IsFile => ImageData == null;
}

/// <summary>Asistan metni; stream sırasında Text büyür, MarkdownView yeniden çizer.</summary>
public sealed class AssistantChatItem : ChatItem
{
    private string _text = "";
    public string Text { get => _text; set => Set(ref _text, value); }
    /// <summary>Agent'ın notify_user aracıyla iş ortasında bildirdiği önemli mesaj: her zaman çalışma listesinin dışında durur.</summary>
    public bool IsNote { get; init; }
}

public sealed class ThinkingChatItem : ChatItem
{
    private string _text = "";
    private bool _active = true;
    public string Text { get => _text; set => Set(ref _text, value); }
    public bool IsActive { get => _active; set { if (Set(ref _active, value)) Raise(nameof(Label)); } }
    public string Label => _active ? L.T("Düşünüyor…") : L.T("Düşündü");
}

public sealed class NoticeChatItem : ChatItem
{
    public string Text { get; init; } = "";
    public bool IsError { get; init; }
}

/// <summary>
/// Codex tarzı çalışma listesi: ardışık düşünce + araç adımları tek bir katlanır blokta toplanır.
/// Agent metin yazınca blok kapanır, sonraki adımlar yeni bir blok açar.
/// </summary>
public sealed class ActivityGroupChatItem : ChatItem
{
    private bool _active = true;
    private bool _expanded = true;
    private string _status = L.T("Düşünüyor…");
    private readonly DateTime _started = DateTime.Now;
    private TimeSpan _elapsed;

    public System.Collections.ObjectModel.ObservableCollection<ChatItem> Steps { get; } = [];

    public bool IsActive
    {
        get => _active;
        set { if (Set(ref _active, value)) { if (!value) _elapsed = DateTime.Now - _started; Refresh(); } }
    }
    public bool IsExpanded { get => _expanded; set => Set(ref _expanded, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }

    public void Add(ChatItem step)
    {
        Steps.Add(step);
        if (step is INotifyPropertyChanged n) n.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private static string Short(string path)
    {
        var p = path.Replace('\\', '/').TrimEnd('/');
        int i = p.LastIndexOf('/');
        return i >= 0 ? p[(i + 1)..] : p;
    }

    /// <summary>Canlı durum satırı (çalışırken) ya da özet (bitince).</summary>
    public void Refresh()
    {
        if (_active)
        {
            var last = Steps.LastOrDefault();
            Status = last switch
            {
                ThinkingChatItem { IsActive: true } => L.T("Düşünüyor…"),
                ToolChatItem { IsBusy: true } t => t.Kind switch
                {
                    ToolKind.Edit when t.ToolName == "delete_file" => L.F("{0} siliniyor…", Short(t.Detail)),
                    ToolKind.Edit when t.ToolName == "write_file" => t.Detail.Length > 0 ? L.F("{0} yazılıyor…", Short(t.Detail)) : L.T("Dosya yazılıyor…"),
                    ToolKind.Edit => t.Detail.Length > 0 ? L.F("{0} düzenleniyor…", Short(t.Detail)) : L.T("Düzenleniyor…"),
                    ToolKind.Read => L.F("{0} okunuyor…", Short(t.Detail)),
                    ToolKind.List => L.T("Klasör listeleniyor…"),
                    ToolKind.Search => L.T("Aranıyor…"),
                    ToolKind.Command => L.T("Komut çalışıyor…"),
                    ToolKind.Screen => t.ToolName == "screenshot" ? L.T("Ekran görüntüsü alınıyor…") : L.T("Bilgisayar kullanılıyor…"),
                    _ => L.T("Çalışıyor…"),
                },
                ToolChatItem { NeedsApproval: true } => L.T("Onayını bekliyor"),
                _ => L.T("Düşünüyor…"),
            };
            return;
        }
        var tools = Steps.OfType<ToolChatItem>().ToList();
        var parts = new List<string>();
        int edits = tools.Count(t => t.Kind == ToolKind.Edit && t.State is ToolState.Done or ToolState.Reverted);
        int cmds = tools.Count(t => t.Kind == ToolKind.Command);
        int reads = tools.Count(t => t.Kind is ToolKind.Read);
        int looks = tools.Count(t => t.Kind is ToolKind.Search or ToolKind.List);
        int screens = tools.Count(t => t.Kind == ToolKind.Screen);
        if (edits > 0) parts.Add(L.F("{0} dosya düzenledi", edits));
        if (cmds > 0) parts.Add(L.F("{0} komut çalıştırdı", cmds));
        if (reads > 0) parts.Add(L.F("{0} dosya okudu", reads));
        if (looks > 0) parts.Add(L.F("{0} kez aradı", looks));
        if (screens > 0) parts.Add(L.F("{0} ekran işlemi", screens));
        if (parts.Count == 0) parts.Add(L.T("Düşündü"));
        var secs = (int)Math.Max(1, _elapsed.TotalSeconds);
        Status = string.Join(", ", parts) + " · " + (secs >= 60 ? L.F("{0}dk {1}sn", secs / 60, secs % 60) : L.F("{0}sn", secs));
    }
}

public enum ToolState { Streaming, WaitingApproval, Running, Done, Failed, Denied, Reverted }
public enum ToolKind { Read, List, Search, Edit, Delete, Command, Screen, Other }

public enum DiffKind { Context, Add, Del, Gap }

public sealed record DiffLine(DiffKind Kind, string Text, string OldNo, string NewNo);

public sealed class ToolChatItem : ChatItem
{
    private ToolState _state = ToolState.Streaming;
    private string _output = "";
    private string _detail = "";
    private bool _expanded;
    private IReadOnlyList<DiffLine>? _diff;
    private int _added, _removed;
    private TaskCompletionSource<bool>? _approval;

    public string ToolUseId { get; init; } = "";
    public string ToolName { get; init; } = "";
    public ToolKind Kind { get; init; }
    private string _verb = "";
    public string Verb { get => _verb; set => Set(ref _verb, value); }

    /// <summary>Tek satırlık özet (yol, komut, desen). Çok satırlı komutlar tek satıra indirilir.</summary>
    public string Detail { get => _detail; set => Set(ref _detail, (value ?? "").Replace("\r\n", "  ").Replace('\n', ' ').Trim()); }

    public ToolState State
    {
        get => _state;
        set
        {
            if (!Set(ref _state, value)) return;
            Raise(nameof(StatusText));
            Raise(nameof(NeedsApproval));
            Raise(nameof(IsBusy));
            Raise(nameof(CanUndo));
        }
    }

    public bool IsBusy => _state is ToolState.Streaming or ToolState.Running;
    public bool NeedsApproval => _state == ToolState.WaitingApproval;

    public string Output { get => _output; set { if (Set(ref _output, value)) Raise(nameof(HasOutput)); } }
    public bool HasOutput => !string.IsNullOrEmpty(_output);
    public bool IsExpanded { get => _expanded; set => Set(ref _expanded, value); }

    public IReadOnlyList<DiffLine>? Diff
    {
        get => _diff;
        set { if (Set(ref _diff, value)) { Raise(nameof(HasDiff)); Raise(nameof(CanUndo)); } }
    }
    public bool HasDiff => _diff is { Count: > 0 };
    public int Added { get => _added; set { if (Set(ref _added, value)) Raise(nameof(Stats)); } }
    public int Removed { get => _removed; set { if (Set(ref _removed, value)) Raise(nameof(Stats)); } }
    public string Stats => $"+{_added} −{_removed}";

    /// <summary>Düzenlemeyi geri almak için orijinal içerik (null = dosya yoktu).</summary>
    public string? OriginalContent { get; set; }
    public System.Text.Encoding? OriginalEncoding { get; set; }

    /// <summary>Ekran görüntüsü aracı: modele giden PNG ve UI önizlemesi.</summary>
    private System.Windows.Media.ImageSource? _image;
    public byte[]? ImagePng { get; set; }
    public System.Windows.Media.ImageSource? Image { get => _image; set { if (Set(ref _image, value)) Raise(nameof(HasImage)); } }
    public bool HasImage => _image != null;
    public string? FullPath { get; set; }
    public bool HadOriginal { get; set; }
    public bool CanUndo => _state == ToolState.Done && FullPath != null && (Kind == ToolKind.Edit || Kind == ToolKind.Delete);

    public string StatusText => _state switch
    {
        ToolState.Streaming => L.T("yazıyor…"),
        ToolState.WaitingApproval => L.T("onay bekliyor"),
        ToolState.Running => L.T("çalışıyor…"),
        ToolState.Failed => L.T("hata"),
        ToolState.Denied => L.T("reddedildi"),
        ToolState.Reverted => L.T("geri alındı"),
        _ => ""
    };

    public Task<bool> RequestApprovalAsync(CancellationToken ct)
    {
        _approval = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ct.Register(() => _approval.TrySetResult(false));
        State = ToolState.WaitingApproval;
        return _approval.Task;
    }

    public void Resolve(bool allowed) => _approval?.TrySetResult(allowed);
}
