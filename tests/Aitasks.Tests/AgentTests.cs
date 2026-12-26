using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Aitasks.Core;

namespace Aitasks.Tests;

public class AgentTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);

    private static ItemUsage Item(int id, ItemKind kind, string[] names, long committed, double unusedMinutes, double? cpu = 0) =>
        new(new ProcessKey(id, id), kind, names, null, committed, committed / 2, cpu, TimeSpan.FromMinutes(unusedMinutes));

    private static JsonElement Json(params AppUsage[] apps) => JsonDocument.Parse(AgentReport.ToJson(
        new MonitorReport(Now, Now.AddHours(-9), new SystemMemory(8, 16), apps))).RootElement;

    [Fact]
    public void The_json_has_the_figures_the_panel_shows()
    {
        var session = Item(1, ItemKind.Session, ["분기 정리"], 200, 90.9, 0.0123) with { Folder = @"C:\work\billing" };
        var workbook = Item(2, ItemKind.Workbook, ["a.xlsx", "b.xlsx"], 300, 59.9, cpu: null) with { HasNoWindow = true };
        var app = new AppUsage("a", "A", [session, workbook], [Item(3, ItemKind.Process, ["node.exe"], 50, 200)]);
        var root = Json(new AppUsage("gone", "Gone", [], []), app);

        Assert.Equal(Now, root.GetProperty("time").GetDateTimeOffset());
        Assert.Equal(Now.AddHours(-9), root.GetProperty("countingSince").GetDateTimeOffset());
        Assert.Equal(60, root.GetProperty("unusedAfterMinutes").GetInt32());
        Assert.Equal(200, root.GetProperty("unusedBytes").GetInt64());
        Assert.Equal(["A", "Gone"], root.GetProperty("applications").EnumerateArray().Select(a => a.GetProperty("name").GetString()));

        var a = root.GetProperty("applications")[0];
        Assert.Equal(550, a.GetProperty("committedBytes").GetInt64());
        Assert.Equal("""{"kind":"workbook","names":["a.xlsx","b.xlsx"],"noVisibleWindow":true,"processId":2,"unused":false,"unusedMinutes":59,"committedBytes":300,"inRamBytes":150,"cpuPercent":null}""",
            a.GetProperty("items")[0].GetRawText());
        Assert.Equal("""{"kind":"session","names":["분기 정리"],"folder":"C:\\work\\billing","processId":1,"unused":true,"unusedMinutes":90,"committedBytes":200,"inRamBytes":100,"cpuPercent":1.2}""",
            a.GetProperty("items")[1].GetRawText());
        // The panel does not count these as unused either.
        Assert.False(a.GetProperty("startedPrograms")[0].GetProperty("unused").GetBoolean());
        Assert.False(root.GetProperty("applications")[1].GetProperty("running").GetBoolean());
    }

    [Fact]
    public void Applications_that_were_not_chosen_stay_out_of_the_json()
    {
        var page = Item(1, ItemKind.Process, ["Example page"], 200, 5) with { Role = ProcessRole.Renderer, NamesReadAt = Now };
        var json = Encoding.UTF8.GetString(AgentReport.ToJson(new MonitorReport(Now, Now, new SystemMemory(8, 16),
            [new AppUsage("a", "A", [page], [])], [new AppUsage("b", "Secret", [], [])])));
        Assert.DoesNotContain("Secret", json);
        Assert.Equal(Now, JsonDocument.Parse(json).RootElement.GetProperty("applications")[0].GetProperty("items")[0]
            .GetProperty("namesReadAt").GetDateTimeOffset());
    }

    private static string NewName() => "aitasks-test-" + Guid.NewGuid();

    [Fact]
    public async Task Requests_are_answered_until_stopped()
    {
        var name = NewName();
        using var stop = new CancellationTokenSource();
        // Larger than the pipe's buffer.
        var large = Encoding.UTF8.GetBytes(new string('가', 200_000));
        var answers = new Queue<byte[]?>([large, null, [1]]);
        var server = AgentPipe.ServeAsync(name, () => Task.FromResult(answers.Dequeue()), stop.Token);
        Assert.Equal(large, await AgentPipe.ReadAsync(name));
        Assert.Null(await AgentPipe.ReadAsync(name));
        Assert.Equal([1], await AgentPipe.ReadAsync(name));
        stop.Cancel();
        await server.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Requests_at_the_same_time_are_all_answered()
    {
        var name = NewName();
        using var stop = new CancellationTokenSource();
        var server = AgentPipe.ServeAsync(name, async () => { await Task.Delay(20); return [7]; }, stop.Token);
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => AgentPipe.ReadAsync(name))), a => Assert.Equal([7], a));
        stop.Cancel();
        await server.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_client_that_leaves_early_does_not_stop_the_server()
    {
        var name = NewName();
        using var stop = new CancellationTokenSource();
        var server = AgentPipe.ServeAsync(name, () => Task.FromResult<byte[]?>(new byte[500_000]), stop.Token);
        await using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
            await client.ConnectAsync(5000);
        Assert.Equal(500_000, (await AgentPipe.ReadAsync(name))!.Length);
        stop.Cancel();
        await server.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public Task No_answer_is_an_error() =>
        Assert.ThrowsAsync<TimeoutException>(() => AgentPipe.ReadAsync(NewName(), TimeSpan.FromMilliseconds(200)));
}
