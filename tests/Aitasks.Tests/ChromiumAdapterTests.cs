using System.Text.Json;
using Aitasks.Core;
using static Aitasks.Tests.Make;

namespace Aitasks.Tests;

public class ChromiumAdapterTests
{
    [Fact]
    public void Roles_leave_processes_and_activity_separate_without_exposing_arguments()
    {
        var clock = new FakeClock();
        ProcessSample[] samples =
        [
            Process(1, 0, "chrome.exe", 200),
            Process(2, 1, "chrome.exe", 700),
            Process(3, 1, "chrome.exe", 30),
            Process(4, 1, "chrome.exe", 25),
            Process(5, 1, "other.exe", 50),
        ];
        var adapter = new ChromiumAdapter(key => key.Id switch
        {
            1 => ["--private=example"],
            2 => ["--type=renderer", "--private=example"],
            3 => ["--type=renderer", "--extension-process"],
            4 => null,
            _ => throw new InvalidOperationException("Unrelated executable"),
        });
        var monitor = new UsageMonitor(() => samples, () => new SystemMemory(8, 16), new FakePrograms(), clock, [adapter]);
        monitor.Sample();
        clock.Now += TimeSpan.FromHours(1);
        samples[1] = samples[1] with { Cpu = TimeSpan.FromMinutes(1) };
        monitor.Sample();
        var report = monitor.Report([new("program:chrome.exe", "Chrome")]);
        var app = report.Apps.Single();
        Assert.Equal(1005, app.CommittedBytes);
        Assert.Equal(255, app.UnusedBytes);
        Assert.Equal(5, app.Started.Single().Key.Id);
        var items = app.Items.ToDictionary(i => i.Key.Id);
        Assert.Equal(ProcessRole.Main, items[1].Role);
        Assert.Equal(ProcessRole.Renderer, items[2].Role);
        Assert.Equal(ProcessRole.Extension, items[3].Role);
        Assert.Null(items[4].Role);
        Assert.All(items.Values, item => Assert.Equal("chrome.exe", item.Names.Single()));
        using var document = JsonDocument.Parse(AgentReport.ToJson(report));
        var json = document.RootElement.GetProperty("applications")[0].GetProperty("items");
        Assert.Equal("renderer", json[0].GetProperty("role").GetString());
        Assert.False(json[3].TryGetProperty("role", out _));
        Assert.DoesNotContain("--private", json.GetRawText());
    }

    [Fact]
    public void Failed_reads_retry_and_cached_roles_do_not_follow_reused_ids()
    {
        var reads = 0;
        var adapter = new ChromiumAdapter(_ => ++reads switch
        {
            1 => null,
            2 => ["--type=gpu-process"],
            _ => ["--type=utility", "--utility-sub-type=network.mojom.NetworkService"],
        });
        var first = Process(1, 0, "CHROME.EXE");
        Assert.Empty(adapter.Read([first]).Items);
        Assert.Equal(ProcessRole.Gpu, adapter.Read([first]).Items[first.Key].Role);
        Assert.Equal(ProcessRole.Gpu, adapter.Read([first]).Items[first.Key].Role);
        var next = Process(1, 0, "chrome.exe", start: 9);
        Assert.Equal(ProcessRole.Network, adapter.Read([next]).Items[next.Key].Role);
        Assert.Equal(3, reads);
    }

    [Fact]
    public void T3_uses_its_packaged_server_entry_point()
    {
        const string script = @"C:\Example\resources\server.asar\apps\server\dist\bin.mjs";
        var adapter = new ChromiumAdapter(key => key.Id == 1 ? [script, "--bootstrap-fd=3"] : [script]);
        var server = Process(1, 0, "T3 Code (Beta).exe");
        var helper = Process(2, 1, "T3 Code (Beta).exe");
        var items = adapter.Read([server, helper]).Items;
        Assert.Equal(ProcessRole.Server, items[server.Key].Role);
        Assert.Equal(ProcessRole.ServerHelper, items[helper.Key].Role);
    }

    [Fact]
    public void Unrecognized_arguments_are_never_used_as_labels()
    {
        var adapter = new ChromiumAdapter(key => key.Id switch
        {
            1 => ["--type=example"],
            2 => ["--", "--type=renderer"],
            3 => [@"C:\example\server\dist\example.mjs"],
            _ => ["--title=example --type=renderer"],
        });
        Assert.Empty(adapter.Read([.. Enumerable.Range(1, 4).Select(i => Process(i, 0, "T3 Code (Beta).exe"))]).Items);
    }
}
