using Aitasks.Core;
using static Aitasks.Tests.Make;

namespace Aitasks.Tests;

public class UsageMonitorTests
{
    private static readonly SelectedApp App = new("program:a.exe", "A");
    private readonly FakeClock _clock = new();
    private IReadOnlyList<ProcessSample> _samples = [];
    private readonly FakeAdapter _adapter = new();
    private readonly UsageMonitor _monitor;

    public UsageMonitorTests() =>
        _monitor = new UsageMonitor(() => _samples, () => new SystemMemory(8, 16), new FakePrograms(), _clock, [_adapter]);

    private void After(TimeSpan time, params ProcessSample[] samples)
    {
        _clock.Now += time;
        _samples = samples;
        _monitor.Sample();
    }

    private AppUsage Usage() => _monitor.Report([App]).Apps.Single();

    [Fact]
    public void Unused_time_counts_from_when_collection_began()
    {
        After(TimeSpan.Zero, Process(1, 0, "a.exe", cpuSeconds: 900));
        Assert.Equal(TimeSpan.Zero, Usage().Items.Single().UnusedFor);
        After(TimeSpan.FromMinutes(61), Process(1, 0, "a.exe", cpuSeconds: 900));
        Assert.Equal(TimeSpan.FromMinutes(61), Usage().Items.Single().UnusedFor);
        Assert.Equal(100, Usage().UnusedBytes);
    }

    [Fact]
    public void Small_wakeups_are_not_use_but_steady_work_is()
    {
        double idle = 0, busy = 0;
        for (var i = 0; i <= 120; i++)
        {
            After(TimeSpan.FromSeconds(5), Process(1, 0, "a.exe", cpuSeconds: idle), Process(2, 0, "a.exe", cpuSeconds: busy));
            idle += 0.02;
            busy += 0.10;
        }
        var items = Usage().Items.ToDictionary(i => i.Key.Id);
        Assert.Equal(TimeSpan.FromMinutes(10), items[1].UnusedFor);
        Assert.True(items[2].UnusedFor < TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Cpu_is_unknown_until_there_are_two_samples()
    {
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        Assert.Null(Usage().Items.Single().CpuShare);
        After(TimeSpan.FromSeconds(10), Process(1, 0, "a.exe", cpuSeconds: 10));
        Assert.Equal(1.0 / Environment.ProcessorCount, Usage().Items.Single().CpuShare!.Value, 6);
    }

    [Fact]
    public void Cpu_of_a_process_that_started_since_the_last_sample_is_known()
    {
        _adapter.Items[Key(1)] = new ItemDetails(ItemKind.Session, ["Session"], null, ReportedState.Idle, _clock.Now - TimeSpan.FromHours(3));
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        After(TimeSpan.FromSeconds(10), Process(1, 0, "a.exe", cpuSeconds: 1), Process(2, 1, "a.exe", cpuSeconds: 4));
        Assert.Equal(0.5 / Environment.ProcessorCount, Usage().Items.Single().CpuShare!.Value, 6);
        Assert.Equal(TimeSpan.Zero, Usage().Items.Single().UnusedFor);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-2)]
    public void Moving_the_clock_does_not_change_unused_time(int hours)
    {
        _adapter.Items[Key(2)] = new ItemDetails(ItemKind.Session, ["Session"], null, ReportedState.Unknown, null);
        ProcessSample[] samples = [Process(1, 0, "a.exe"), Process(2, 0, "a.exe")];
        After(TimeSpan.Zero, samples);
        _clock.Moved = TimeSpan.FromHours(hours);
        After(TimeSpan.FromMinutes(10), samples);
        Assert.All(Usage().Items, i => Assert.Equal(TimeSpan.FromMinutes(10), i.UnusedFor));
        var report = _monitor.Report([App]);
        Assert.Equal(TimeSpan.FromMinutes(10), report.Time - report.Since);

        // Times an application reports use the clock as it is now.
        _adapter.Items[Key(2)] = _adapter.Items[Key(2)] with { State = ReportedState.Idle, IdleSince = _clock.GetUtcNow() - TimeSpan.FromMinutes(5) };
        After(TimeSpan.Zero, samples);
        Assert.Equal(TimeSpan.FromMinutes(5), Usage().Items.Single(i => i.Kind == ItemKind.Session).UnusedFor);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-2)]
    public void Moving_the_clock_does_not_change_how_long_an_idle_session_has_been_idle(int hours)
    {
        _adapter.Items[Key(1)] = new ItemDetails(ItemKind.Session, ["Session"], null, ReportedState.Idle, _clock.Now - TimeSpan.FromMinutes(10));
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        _clock.Moved = TimeSpan.FromHours(hours);
        for (var minutes = 11; minutes <= 12; minutes++)
        {
            After(TimeSpan.FromMinutes(1), Process(1, 0, "a.exe"));
            Assert.Equal(TimeSpan.FromMinutes(minutes), Usage().Items.Single().UnusedFor);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(80, true)]
    public void Small_wakeups_across_a_long_gap_are_not_use(double cpuSeconds, bool used)
    {
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        After(TimeSpan.FromHours(2), Process(1, 0, "a.exe", cpuSeconds: cpuSeconds));
        Assert.Equal(used ? TimeSpan.Zero : TimeSpan.FromHours(2), Usage().Items.Single().UnusedFor);
    }

    [Fact]
    public async Task Figures_can_be_read_while_an_adapter_is_slow()
    {
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _adapter.OnRead = () => { reading.Set(); release.Wait(TimeSpan.FromSeconds(10)); };
        var sample = Task.Run(_monitor.Sample);
        Assert.True(reading.Wait(TimeSpan.FromSeconds(10)));
        var report = Task.Run(Usage);
        var finished = await Task.WhenAny(report, Task.Delay(TimeSpan.FromSeconds(5)));
        release.Set();
        await sample;
        Assert.Same(report, finished);
    }

    [Fact]
    public void Started_programs_count_in_the_total_but_not_as_unused()
    {
        ProcessSample[] samples = [Process(1, 0, "a.exe", 100), Process(2, 1, "helper.exe", 40)];
        After(TimeSpan.Zero, samples);
        After(TimeSpan.FromHours(2), samples);
        Assert.Equal(140, Usage().CommittedBytes);
        Assert.Equal(100, Usage().UnusedBytes);
        Assert.Equal(1, _monitor.Report([App]).UnusedCount);
    }

    [Fact]
    public void A_new_process_with_a_reused_id_starts_afresh()
    {
        After(TimeSpan.Zero, Process(1, 0, "a.exe", start: 10));
        After(TimeSpan.FromHours(2), Process(1, 0, "a.exe", start: 20));
        Assert.Equal(TimeSpan.Zero, Usage().Items.Single().UnusedFor);
    }

    [Fact]
    public void An_application_that_is_not_running_is_still_reported()
    {
        After(TimeSpan.Zero);
        Assert.False(Usage().IsRunning);
        Assert.Equal("A", Usage().Name);
    }

    [Fact]
    public void Running_applications_report_what_choosing_them_would_show()
    {
        After(TimeSpan.Zero, Process(1, 0, "a.exe", 100), Process(2, 1, "a.exe", 50), Process(3, 1, "helper.exe", 40));
        var app = _monitor.RunningApps().Single(a => a.Id == App.Id);
        Assert.Equal(Usage().CommittedBytes, app.CommittedBytes);
        Assert.Equal("a", app.Name);
    }

    private static ProcessKey Key(int id) => new(id, id);

    [Fact]
    public void Named_items_take_in_their_own_children_and_the_rest_is_one_item()
    {
        _adapter.Items[Key(2)] = new ItemDetails(ItemKind.Session, ["Session"], @"C:\work", ReportedState.Idle, _clock.Now - TimeSpan.FromHours(3));
        After(TimeSpan.Zero, Process(1, 0, "a.exe", 500), Process(2, 1, "a.exe", 100), Process(3, 2, "a.exe", 10),
            Process(4, 1, "a.exe", 50), Process(5, 3, "helper.exe", 7));
        var usage = Usage();
        Assert.Equal([(ItemKind.Session, "Session", 110L), (ItemKind.Rest, "A", 550L)],
            usage.Items.Select(i => (i.Kind, i.Names[0], i.CommittedBytes)));
        Assert.Equal(7, usage.Started.Single().CommittedBytes);
        Assert.Equal(667, usage.CommittedBytes);
        // The application reported this itself, so it holds from before collection began.
        Assert.Equal(TimeSpan.FromHours(3), usage.Items[0].UnusedFor);
    }

    [Fact]
    public void A_session_started_by_another_application_is_one_item_with_what_it_runs()
    {
        _adapter.Items[Key(2)] = new ItemDetails(ItemKind.Session, ["Session"], @"C:\work", ReportedState.Idle, _clock.Now - TimeSpan.FromHours(3));
        After(TimeSpan.Zero, Process(1, 0, "a.exe", 500), Process(2, 1, "claude.exe", 100), Process(3, 2, "bash.exe", 10),
            Process(4, 3, "python.exe", 70), Process(5, 1, "helper.exe", 7));
        var usage = Usage();
        Assert.Equal((ItemKind.Process, 500L), (usage.Items.Single().Kind, usage.Items.Single().CommittedBytes));
        Assert.Equal([("Session", 180L), ("helper.exe", 7L)], usage.Started.Select(i => (i.Names[0], i.CommittedBytes)));
        Assert.Equal(687, usage.CommittedBytes);
        // Still a started program, however long it has been idle.
        Assert.Equal(TimeSpan.FromHours(3), usage.Started[0].UnusedFor);
        Assert.Equal(0, usage.UnusedBytes);
    }

    [Fact]
    public void Every_process_is_either_under_a_chosen_application_or_one_of_the_others()
    {
        ProcessSample[] samples = [Process(1, 0, "a.exe", 100), Process(2, 1, "helper.exe", 40), Process(3, 0, "helper.exe", 30),
            Process(4, 3, "b.exe", 20), Process(5, 4, "b.exe", 5)];
        After(TimeSpan.Zero, samples);
        Assert.Null(_monitor.Report([App]).Others);
        var report = _monitor.Report([App], includeOthers: true);
        Assert.Equal(140, report.Apps.Single().CommittedBytes);
        Assert.Equal([("b", 25L), ("helper", 30L)], report.Others!.OrderBy(a => a.Name).Select(a => (a.Name, a.CommittedBytes)));
        Assert.Equal(samples.Sum(s => s.CommittedBytes), report.Apps.Concat(report.Others!).Sum(a => a.CommittedBytes));
    }

    [Fact]
    public void A_busy_item_is_in_use_even_without_cpu()
    {
        _adapter.Items[Key(1)] = new ItemDetails(ItemKind.Session, ["Session"], null, ReportedState.Busy, null);
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        After(TimeSpan.FromHours(2), Process(1, 0, "a.exe"));
        Assert.Equal(TimeSpan.Zero, Usage().Items.Single().UnusedFor);
    }

    [Fact]
    public void An_idle_item_whose_started_program_is_working_is_not_unused()
    {
        _adapter.Items[Key(1)] = new ItemDetails(ItemKind.Session, ["Session"], null, ReportedState.Idle, _clock.Now - TimeSpan.FromHours(3));
        After(TimeSpan.Zero, Process(1, 0, "a.exe"), Process(2, 1, "build.exe"));
        After(TimeSpan.FromSeconds(15), Process(1, 0, "a.exe"), Process(2, 1, "build.exe", cpuSeconds: 10));
        Assert.Equal(TimeSpan.Zero, Usage().Items.Single().UnusedFor);
    }

    [Fact]
    public void An_unfamiliar_state_falls_back_to_cpu_use()
    {
        _adapter.Items[Key(1)] = new ItemDetails(ItemKind.Session, [], null, ReportedState.Unknown, null);
        After(TimeSpan.Zero, Process(1, 0, "a.exe"));
        After(TimeSpan.FromMinutes(90), Process(1, 0, "a.exe"));
        Assert.Equal(TimeSpan.FromMinutes(90), Usage().Items.Single().UnusedFor);
        Assert.Empty(Usage().Items.Single().Names);
    }

    [Fact]
    public void A_failing_adapter_leaves_the_basic_figures()
    {
        _adapter.Error = new InvalidOperationException();
        After(TimeSpan.Zero, Process(1, 0, "a.exe", 100), Process(2, 1, "a.exe", 50));
        Assert.True(Usage().NamesUnavailable);
        Assert.Equal(150, Usage().CommittedBytes);
        Assert.All(Usage().Items, i => Assert.Equal(ItemKind.Process, i.Kind));
    }

    [Fact]
    public void This_computer_can_be_read()
    {
        var monitor = UsageMonitor.ForThisComputer();
        monitor.Sample();
        var self = ProcessSnapshot.Take().Single(p => p.Key.Id == Environment.ProcessId);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        Assert.Equal(process.StartTime.ToFileTimeUtc(), self.Key.StartFileTime);
        Assert.InRange(self.CommittedBytes, process.PrivateMemorySize64 / 2, process.PrivateMemorySize64 * 2);
        Assert.InRange(self.InRamBytes, 1, process.WorkingSet64 * 2);
        Assert.Equal(process.MainModule!.ModuleName, self.ImageName, ignoreCase: true);
        process.Refresh();
        Assert.InRange(self.Cpu, TimeSpan.FromTicks(1), process.TotalProcessorTime);
        Assert.NotEmpty(monitor.RunningApps());
    }

    [Fact]
    public void A_child_process_reports_its_parent_and_path()
    {
        // With its input held open, the command waits until it is closed.
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true,
        })!;
        try
        {
            var sample = ProcessSnapshot.Take().Single(p => p.Key.Id == child.Id);
            Assert.Equal(Environment.ProcessId, sample.ParentId);
            Assert.EndsWith(@"\cmd.exe", new ProgramInfo().PathOf(sample.Key), StringComparison.OrdinalIgnoreCase);
            // The same ID with another start time is another process.
            Assert.Null(new ProgramInfo().PathOf(sample.Key with { StartFileTime = sample.Key.StartFileTime - 1 }));
        }
        finally
        {
            child.StandardInput.Close();
            child.WaitForExit(5000);
        }
    }
}
