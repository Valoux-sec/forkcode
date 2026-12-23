using System.IO;
using System.Text.Json;
using ForkCode.Models;

namespace ForkCode.Services;

/// <summary>Sohbetteki bir öğenin diske yazılan hali.</summary>
public sealed class StoredItem
{
    public string Kind { get; set; } = "";   // user | assistant | thinking | notice | tool
    public string Text { get; set; } = "";
    public string? Extra { get; set; }        // user: bağlam dosyası
    public string? Route { get; set; }
    public bool IsError { get; set; }
    public ToolKind ToolKind { get; set; }
    public string? ToolName { get; set; }
    public string? Verb { get; set; }
    public string? Detail { get; set; }
    public string? Output { get; set; }
    public ToolState State { get; set; }
    public int Added { get; set; }
    public int Removed { get; set; }
    public string? FullPath { get; set; }
    public List<DiffLine>? Diff { get; set; }
}

public sealed class Conversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = L.T("Yeni sohbet");
    public string Folder { get; set; } = "";
    public string? Model { get; set; }
    public string Mode { get; set; } = "agent";
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Updated { get; set; } = DateTime.Now;
    public List<StoredItem> Items { get; set; } = new();
    /// <summary>Modelin devam edebilmesi için düz metin döküm: [rol, metin].</summary>
    public List<string[]> Transcript { get; set; } = new();
}

/// <summary>Sohbet geçmişi: %APPDATA%\ForkCode\history\{id}.json</summary>
public static class ChatHistory
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ForkCode", "history");
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    public static void Save(Conversation c)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, c.Id + ".json"), JsonSerializer.Serialize(c, Opts));
        }
        catch { }
    }

    public static Conversation? Load(string id)
    {
        try { return JsonSerializer.Deserialize<Conversation>(File.ReadAllText(Path.Combine(Dir, id + ".json")), Opts); }
        catch { return null; }
    }

    public static void Delete(string id)
    {
        try { File.Delete(Path.Combine(Dir, id + ".json")); } catch { }
    }

    /// <summary>En yeni önce; içerik okunmadan önce dosya tarihine göre sıralanır.</summary>
    public static List<Conversation> List(int max = 200)
    {
        var list = new List<Conversation>();
        if (!Directory.Exists(Dir)) return list;
        foreach (var f in new DirectoryInfo(Dir).GetFiles("*.json").OrderByDescending(f => f.LastWriteTime).Take(max))
        {
            try { if (JsonSerializer.Deserialize<Conversation>(File.ReadAllText(f.FullName), Opts) is { } c) list.Add(c); }
            catch { }
        }
        return list.OrderByDescending(c => c.Updated).ToList();
    }

    public static StoredItem? Store(ChatItem item) => item switch
    {
        UserChatItem u => new() { Kind = "user", Text = u.Text, Extra = u.ContextFile, Route = u.Route },
        AssistantChatItem a => new() { Kind = a.IsNote ? "note" : "assistant", Text = a.Text },
        ThinkingChatItem t => new() { Kind = "thinking", Text = t.Text },
        NoticeChatItem n => new() { Kind = "notice", Text = n.Text, IsError = n.IsError },
        ToolChatItem t => new()
        {
            Kind = "tool", ToolKind = t.Kind, ToolName = t.ToolName, Verb = t.Verb, Detail = t.Detail,
            Output = t.Output.Length > 4000 ? t.Output[..4000] + "\n…" : t.Output,
            State = t.State is ToolState.Streaming or ToolState.Running or ToolState.WaitingApproval ? ToolState.Failed : t.State,
            Added = t.Added, Removed = t.Removed, FullPath = t.FullPath,
            Diff = t.Diff is { Count: > 0 and < 600 } d ? d.ToList() : null,
        },
        _ => null,
    };

    public static ChatItem Restore(StoredItem s) => s.Kind switch
    {
        "user" => new UserChatItem { Text = s.Text, ContextFile = s.Extra, Route = s.Route },
        "assistant" => new AssistantChatItem { Text = s.Text },
        "note" => new AssistantChatItem { Text = s.Text, IsNote = true },
        "thinking" => new ThinkingChatItem { Text = s.Text, IsActive = false },
        "tool" => new ToolChatItem
        {
            Kind = s.ToolKind, ToolName = s.ToolName ?? "", Verb = s.Verb ?? "", Detail = s.Detail ?? "", Output = s.Output ?? "",
            // Geri alma eski içeriği bilmediğimiz için kapalı: Reverted/Failed gibi davranmasın diye Done yerine durumu koru ama FullPath'i bırakma
            State = s.State == ToolState.Done ? ToolState.Done : s.State, Added = s.Added, Removed = s.Removed, Diff = s.Diff,
        },
        _ => new NoticeChatItem { Text = s.Text, IsError = s.IsError },
    };
}
