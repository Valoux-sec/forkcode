namespace ForkCode.Services;

/// <summary>Decides which tool calls wait for the user. Unknown tools always wait.</summary>
public static class Approvals
{
    public const string Ask = "ask", Edits = "edits", Full = "full";

    public static (string Id, string Name, string Icon, string Description)[] All =>
    [
        (Ask, L.T("Her şeyi sor"), "I.Shield", L.T("Düzenleme, komut ve ekran için onay ister")),
        (Edits, L.T("Düzenlemeler serbest"), "I.Pencil", L.T("Dosyaları düzenler; komut ve ekran için sorar")),
        (Full, L.T("Tam otomatik"), "I.Bolt", L.T("Hiçbir şey sormaz. Sadece güvendiğin işte kullan")),
    ];

    public static string Normalize(string? mode) => mode is Ask or Full ? mode : Edits;

    /// <param name="path">For file tools: the path relative to the workspace.</param>
    public static bool Needed(string mode, string tool, string? path = null)
    {
        mode = Normalize(mode);
        if (mode == Full) return false;
        return tool switch
        {
            "list_dir" or "search" or "notify_user" => false,
            "read_file" => IsSecret(path),
            "write_file" or "edit_file" => mode == Ask || RunsCode(path) || IsSecret(path),
            // Commands and deletions; also the screen: a screenshot goes to the provider,
            // and mouse and keyboard can open a shell, which would get around the question for run_command.
            _ => true,
        };
    }

    private static string[] Parts(string? path) => (path ?? "").Replace('\\', '/').ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Files that other programs run on their own, so that editing one is as good as running a command.</summary>
    public static bool RunsCode(string? path)
    {
        var p = Parts(path);
        if (p.Any(x => x is ".git" or ".husky")) return true;
        return p.Contains(".vscode") && (p[^1] is "tasks.json" or "settings.json");
    }

    /// <summary>Files that usually hold passwords or keys: reading one sends it to the model's provider.</summary>
    public static bool IsSecret(string? path)
    {
        var p = Parts(path);
        if (p.Length == 0) return false;
        var name = p[^1].TrimEnd('.', ' ');
        if (name is ".env.example" or ".env.sample" or ".env.template") return false;
        return name == ".env" || name.StartsWith(".env.")
            || name is ".npmrc" or ".pypirc" or ".netrc" or "credentials" or "credentials.json" or "secrets.json" or ".git-credentials"
            || name.StartsWith("id_rsa") || name.StartsWith("id_ed25519") || name.StartsWith("id_ecdsa")
            || name.EndsWith(".pem") || name.EndsWith(".pfx") || name.EndsWith(".p12") || name.EndsWith(".key") || name.EndsWith(".kdbx");
    }
}
