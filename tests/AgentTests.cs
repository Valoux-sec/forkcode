using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using ForkCode.Models;
using ForkCode.Services;
using Xunit;

namespace ForkCode.Tests;

/// <summary>A model server that answers with prepared streams, on this computer only.</summary>
public sealed class FakeModel : IDisposable
{
    private readonly HttpListener _http = new();
    private readonly Queue<(int Status, string Body)> _answers = new();
    public List<JsonNode> Requests { get; } = [];
    public string Url { get; }

    public FakeModel()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://localhost:{port}/v1";
        _http.Prefixes.Add($"http://localhost:{port}/");
        _http.Start();
        _ = Task.Run(Serve);
    }

    private async Task Serve()
    {
        try
        {
            while (_http.IsListening)
            {
                var c = await _http.GetContextAsync();
                using var r = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                Requests.Add(JsonNode.Parse(await r.ReadToEndAsync())!);
                var (status, body) = _answers.Dequeue();
                c.Response.StatusCode = status;
                await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
                c.Response.Close();
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
    }

    private static string Event(JsonNode n) => "data: " + n.ToJsonString() + "\n\n";
    private static string Usage(int input) => Event(new JsonObject { ["choices"] = new JsonArray(), ["usage"] = new JsonObject { ["prompt_tokens"] = input, ["completion_tokens"] = 5 } });

    public FakeModel Says(string text)
    {
        _answers.Enqueue((200, Event(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["content"] = text }, ["finish_reason"] = "stop" }) }) + Usage(100) + "data: [DONE]\n\n"));
        return this;
    }

    public FakeModel Calls(string tool, JsonObject args)
    {
        var call = new JsonObject { ["index"] = 0, ["id"] = "c1", ["function"] = new JsonObject { ["name"] = tool, ["arguments"] = args.ToJsonString() } };
        _answers.Enqueue((200, Event(new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["delta"] = new JsonObject { ["tool_calls"] = new JsonArray(call) }, ["finish_reason"] = "tool_calls" }) }) + Usage(50) + "data: [DONE]\n\n"));
        return this;
    }

    public FakeModel Fails(int status, string message)
    {
        _answers.Enqueue((status, new JsonObject { ["error"] = new JsonObject { ["message"] = message } }.ToJsonString()));
        return this;
    }

    public void Dispose() => _http.Close();
}

public sealed class Host(string approval, bool answer) : IAgentHost
{
    public List<ChatItem> Items { get; } = [];
    public List<string> Asked { get; } = [];
    public UsageMeter Usage { get; } = new();
    public string Approval => approval;
    public void AddItem(ChatItem item)
    {
        Items.Add(item);
        if (item is not ToolChatItem t) return;
        t.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ToolChatItem.NeedsApproval) || !t.NeedsApproval) return;
            Asked.Add(t.Output);
            Task.Run(() => t.Resolve(answer));
        };
    }
    public void OnFileChanged(string fullPath) { }
    public void AppendTerminal(string line) { }
    public void OnUsage(TokenUsage usage) => Usage.Add(usage);
}

public class AgentTests
{
    private static async Task Run(FakeModel model, TempDir dir, Host host, string mode = "agent")
    {
        var settings = new AppSettings();
        settings.Providers["custom"] = new ProviderConfig { BaseUrl = model.Url };
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await new AgentService(dir.Path, settings).RunAsync("go", new RouteDecision("model", "custom:test", "", false), mode, host, limit.Token);
        Assert.DoesNotContain(host.Items.OfType<NoticeChatItem>(), n => n.IsError);
    }

    private static JsonObject Command() => new() { ["command"] = "Set-Content made.txt hello" };

    [Fact]
    public async Task A_command_runs_only_after_a_yes()
    {
        using var dir = new TempDir();
        using var model = new FakeModel().Calls("run_command", Command()).Says("done");
        var host = new Host("edits", answer: true);
        await Run(model, dir, host);
        Assert.Equal(["Set-Content made.txt hello"], host.Asked); // the whole command was on screen
        Assert.True(File.Exists(dir["made.txt"]));
        Assert.Equal(150, host.Usage.Input);
    }

    [Fact]
    public async Task After_a_no_nothing_ran_and_the_model_is_told()
    {
        using var dir = new TempDir();
        using var model = new FakeModel().Calls("run_command", Command()).Says("ok");
        await Run(model, dir, new Host("edits", answer: false));
        Assert.False(File.Exists(dir["made.txt"]));
        Assert.Contains("rejected", model.Requests[1]["messages"]!.AsArray()[^1]!["content"]!.ToString());
    }

    [Theory]
    [InlineData("type_text", """{"text":"calc"}""")]
    [InlineData("press_keys", """{"keys":"win+r"}""")]
    [InlineData("mouse_click", """{"x":1,"y":1}""")]
    [InlineData("screenshot", "{}")]
    public async Task Mouse_keyboard_and_screen_are_asked_too(string tool, string args)
    {
        using var dir = new TempDir();
        using var model = new FakeModel().Calls(tool, JsonNode.Parse(args)!.AsObject()).Says("ok");
        var host = new Host("edits", answer: false);
        await Run(model, dir, host);
        Assert.Single(host.Asked);
        Assert.Equal(ToolState.Denied, host.Items.OfType<ToolChatItem>().Single().State);
    }

    [Fact]
    public async Task Full_auto_asks_nothing()
    {
        using var dir = new TempDir();
        using var model = new FakeModel().Calls("run_command", Command()).Says("done");
        var host = new Host("full", answer: false);
        await Run(model, dir, host);
        Assert.Empty(host.Asked);
        Assert.True(File.Exists(dir["made.txt"]));
    }

    [Fact]
    public async Task Plan_mode_writes_nothing_even_in_full_auto()
    {
        using var dir = new TempDir();
        using var model = new FakeModel().Calls("write_file", new() { ["path"] = "a.txt", ["content"] = "x" }).Says("plan");
        await Run(model, dir, new Host("full", answer: true), "plan");
        Assert.False(File.Exists(dir["a.txt"]));
    }

    [Fact]
    public async Task An_edit_keeps_the_encoding_of_the_file()
    {
        using var dir = new TempDir();
        File.WriteAllBytes(dir["a.txt"], [0xEF, 0xBB, 0xBF, (byte)'a', 13, 10, (byte)'b', 13, 10]);
        using var model = new FakeModel().Calls("edit_file", new() { ["path"] = "a.txt", ["old_string"] = "b", ["new_string"] = "c\nd" }).Says("done");
        await Run(model, dir, new Host("edits", answer: false));
        Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'a', 13, 10, (byte)'c', 13, 10, (byte)'d', 13, 10], File.ReadAllBytes(dir["a.txt"]));
    }

    [Fact]
    public async Task A_server_without_stream_options_still_works()
    {
        using var dir = new TempDir();
        using var model = new FakeModel().Fails(400, "unknown field stream_options").Says("hi");
        await Run(model, dir, new Host("edits", answer: false));
        Assert.NotNull(model.Requests[0]["stream_options"]);
        Assert.Null(model.Requests[1]["stream_options"]);
    }
}
