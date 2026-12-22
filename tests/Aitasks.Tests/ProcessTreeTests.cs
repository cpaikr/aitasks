using Aitasks.Core;
using static Aitasks.Tests.Make;

namespace Aitasks.Tests;

public class ProcessTreeTests
{
    private const string Claude = "package:claude_abc123";

    private static Dictionary<int, (string App, Belonging Belonging)> Assign(
        FakePrograms programs, string[] selected, params ProcessSample[] samples) =>
        new ProcessTree(samples, programs).Assign(selected.ToHashSet())
            .SelectMany(g => g.Select(p => (p.Process.Key.Id, g.Key, p.Belonging)))
            .ToDictionary(p => p.Id, p => (p.Key, p.Belonging));

    [Fact]
    public void Store_identity_survives_a_version_change()
    {
        Assert.Equal(Claude, AppIdentity.For("claude.exe", ClaudePackage));
        Assert.Equal(Claude, AppIdentity.For("claude.exe", ClaudePackage.Replace("1.2.3.0", "2.0.0.0")));
    }

    [Fact]
    public void Ordinary_identity_ignores_folder_and_case()
    {
        Assert.Equal("program:excel.exe", AppIdentity.For("EXCEL.EXE", @"C:\Office\EXCEL.EXE"));
        Assert.Equal("program:excel.exe", AppIdentity.For("excel.exe", null));
    }

    [Fact]
    public void Session_program_outside_the_package_is_the_apps_own_and_other_children_are_started()
    {
        var programs = new FakePrograms { Paths = { [1] = ClaudePackage, [2] = @"C:\Users\someone\claude.exe" } };
        var result = Assign(programs, [Claude],
            Process(1, 99, "claude.exe"), Process(2, 1, "claude.exe"), Process(3, 2, "bash.exe"), Process(4, 3, "cl.exe"));
        Assert.Equal((Claude, Belonging.Own), result[2]);
        Assert.Equal((Claude, Belonging.Started), result[3]);
        Assert.Equal((Claude, Belonging.Started), result[4]);
    }

    [Fact]
    public void Each_process_counts_once_towards_the_nearest_selected_application()
    {
        var result = Assign(new FakePrograms(), ["program:a.exe", "program:b.exe"],
            Process(1, 0, "a.exe"), Process(2, 1, "b.exe"), Process(3, 2, "c.exe"));
        Assert.Equal(("program:b.exe", Belonging.Own), result[2]);
        Assert.Equal(("program:b.exe", Belonging.Started), result[3]);
    }

    [Fact]
    public void A_reused_parent_id_does_not_make_a_parent()
    {
        var result = Assign(new FakePrograms(), ["program:a.exe"],
            Process(1, 0, "a.exe", start: 500), Process(2, 1, "b.exe", start: 100));
        Assert.False(result.ContainsKey(2));
    }

    [Fact]
    public void Selecting_the_Windows_shell_does_not_claim_everything_it_launched()
    {
        var result = Assign(new FakePrograms(), ["program:explorer.exe"],
            Process(1, 0, "explorer.exe"), Process(2, 1, "excel.exe"));
        Assert.Equal([1], result.Keys);
    }

    [Fact]
    public void Processes_that_name_each_other_as_parent_do_not_loop()
    {
        var result = Assign(new FakePrograms(), ["program:x.exe"],
            Process(1, 2, "a.exe", start: 7), Process(2, 1, "a.exe", start: 7));
        Assert.Empty(result);
    }
}
