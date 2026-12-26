using System.Globalization;
using Aitasks.Core;
using Aitasks.Panel;

namespace Aitasks.Tests;

public class PanelModelTests
{
    private const long Megabyte = 1048576;
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    private Settings _saved = new() { Language = LanguageChoice.English };

    private PanelModel Model(params RunningApp[] running) => new(_saved, s => _saved = s, () => running);

    private static ItemUsage Item(int id, long megabytes, double unusedHours, string? name = null) =>
        new(new ProcessKey(id, id), ItemKind.Process, [name ?? $"p{id}.exe"], null, megabytes * Megabyte, megabytes * Megabyte / 2, null, TimeSpan.FromHours(unusedHours));

    private static AppUsage App(string id, params ItemUsage[] items) => new(id, id, items, []);

    private static MonitorReport Report(double hours, params AppUsage[] apps) =>
        new(Now, Now - TimeSpan.FromHours(hours), new SystemMemory(8L << 30, 16L << 30), apps);

    [Fact]
    public void Headline_adds_up_what_the_rows_show()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 200, 2), Item(2, 300, 0.5)), App("b", Item(3, 100, 3))), reorder: true);
        Assert.Equal("300 MB unused", model.Headline);
        Assert.Equal("2 items unused for over an hour", model.HeadlineTip);
        Assert.Equal("", model.Summary);
        Assert.Equal(["200 MB", "100 MB"], model.Apps.Select(a => a.Amount));
        Assert.Equal("a" + Environment.NewLine + "200 MB of 500 MB unused", model.Apps[0].Tip);
        Assert.Equal("RAM 50%", model.ComputerRam);
        Assert.Equal(0.5, model.RamBar);
        Assert.Equal("8.0 of 16.0 GB", model.ComputerRamTip);
        model.ShowUnavailable();
        Assert.Equal(0, model.RamBar);
    }

    [Fact]
    public void Bars_compare_unused_memory_between_applications()
    {
        var model = Model();
        // b is wholly unused, but a holds more.
        model.Show(Report(5, App("a", Item(1, 400, 2), Item(2, 4000, 0)), App("b", Item(3, 100, 2)), App("c", Item(4, 900, 0))), reorder: true);
        Assert.Equal([("a", 1.0, true), ("b", 0.25, true), ("c", 0.0, false)], model.Apps.Select(a => (a.Id, a.Bar, a.HasUnused)));
    }

    [Fact]
    public void Items_are_listed_by_memory_and_the_rest_adds_up()
    {
        var model = Model();
        var app = App("a", Item(1, 100, 9), Item(2, 300, 2), Item(3, 50, 0)) with { Started = [Item(4, 25, 0)] };
        model.Show(Report(10, app), reorder: true);
        var row = model.Apps[0];
        Assert.Equal(["300 MB", "100 MB"], row.Unused.Select(i => i.Amount));
        Assert.Equal("75 MB", row.Rest.Amount);
        Assert.Equal("25 MB", row.Rest.Inner!.Amount);
        Assert.Equal([300d / 475, 100d / 475], row.Unused.Select(i => i.Bar));
        Assert.Equal(75d / 475, row.Rest.Bar);
        Assert.Equal(50d / 475, row.Rest.Items.Single().Bar);
        Assert.Equal(25d / 475, row.Started.Bar);
        Assert.Equal(25d / 475, row.Started.Items.Single().Bar);

        model.Show(Report(10, App("a", Item(3, 50, 0))), reorder: false);
        Assert.Equal(1, row.Rest.Items.Single().Bar);
        model.Show(Report(10, App("a", Item(3, 0, 0))), reorder: false);
        Assert.Equal(0, row.Rest.Bar);
        Assert.Equal(0, row.Rest.Items.Single().Bar);
    }

    [Fact]
    public void Opening_an_application_with_nothing_unused_lists_what_it_has()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 100, 0)), App("b", Item(2, 100, 2), Item(3, 100, 0))), reorder: true);
        foreach (var app in model.Apps) app.IsOpen = true;
        Assert.True(model.Apps.Single(a => a.Id == "a").Rest.IsOpen);
        Assert.False(model.Apps.Single(a => a.Id == "b").Rest.IsOpen);
    }

    [Fact]
    public void An_item_shows_its_other_figures_when_pointed_at()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(7, 200, 2))), reorder: true);
        var row = (ItemRow)model.Apps[0].Unused[0];
        Assert.Equal(("p7.exe", "PID 7", "Unused for 2h 00m"), (row.Name, row.Suffix, row.Detail));
        Assert.Equal(["p7.exe", "Committed: 200 MB", "In RAM: 100 MB", "CPU: Unknown", "Process ID: 7"], row.Tip!.Split(Environment.NewLine));
    }

    [Fact]
    public void Processes_have_visible_ids_and_sort_by_size_within_each_activity_group()
    {
        var model = Model();
        var app = App("a", Item(1, 16, 3), Item(2, 704, 0.1), Item(3, 37, 1), Item(4, 164, 0.5)) with
        {
            Started = [Item(5, 270, 2)],
        };
        model.Show(Report(5, app), reorder: true);
        var row = model.Apps.Single();
        Assert.Equal("53 MB", row.Amount);
        Assert.Equal(["PID 3", "PID 1"], row.Unused.Select(i => i.Suffix));
        Assert.Equal(("Recent + started programs", "1.1 GB"), (row.Rest.Name, row.Rest.Amount));
        Assert.Equal(["PID 2", "PID 4"], row.Rest.Items.Select(i => i.Suffix));
        Assert.Equal("PID 5", row.Started.Items.Single().Suffix);
        model.Show(Report(5, app with { Started = [] }), reorder: false);
        Assert.Equal(("Used within 1h", "868 MB"), (row.Rest.Name, row.Rest.Amount));
    }

    [Fact]
    public void Roles_translate_and_the_original_executable_is_still_available()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 10, 2) with { Role = ProcessRole.Renderer },
            Item(2, 20, 2) with { Role = ProcessRole.Renderer })), reorder: true);
        var group = (GroupRow)model.Apps.Single().Unused.Single();
        Assert.Equal(("Web pages", "(2)", "30 MB"), (group.Name, group.Suffix, group.Amount));
        Assert.Contains("Shift+Esc", group.Hint);
        Assert.Equal(["PID 2", "PID 1"], group.Items.Select(i => i.Suffix));
        Assert.All(group.Items, r => Assert.Equal("Web page", r.Name));
        var row = (ItemRow)group.Items[0];
        Assert.StartsWith("Web page · p2.exe", row.Tip);
        Assert.EndsWith("Process ID: 2", row.Tip);
        model.LanguageIndex = (int)LanguageChoice.Korean;
        Assert.Equal(("웹페이지", "웹페이지", "PID 2"), (group.Name, row.Name, row.Suffix));
        Assert.EndsWith("p2.exe", row.Detail);
    }

    [Fact]
    public void Processes_that_look_the_same_share_a_line_and_named_ones_do_not()
    {
        static ItemUsage Role(int id, long megabytes, ProcessRole role) => Item(id, megabytes, 2, "x.exe") with { Role = role };
        var model = Model();
        var named = Role(1, 90, ProcessRole.Renderer) with { Names = ["Example page", "Other page"], NamesReadAt = Now };
        var app = App("Browser", named, Role(2, 50, ProcessRole.Renderer), Role(3, 60, ProcessRole.Renderer),
            Role(4, 30, ProcessRole.Gpu), Role(5, 10, ProcessRole.Main), Role(6, 5, ProcessRole.Extension),
            Item(7, 2, 2, "x.exe"), Item(8, 1, 2, "X.exe")) with
        {
            // A browser started by this application is not part of it.
            Started = [Role(9, 40, ProcessRole.Gpu), Role(10, 40, ProcessRole.Renderer),
                Item(11, 20, 2) with { Kind = ItemKind.Session, Names = ["Session"] }],
        };
        model.Show(Report(5, app), reorder: true);
        var row = model.Apps.Single();
        Assert.Equal([("Web pages", "(2)"), ("Example page", "+1"), ("Browser app", "(2)"), ("Extension", "PID 6"), ("x.exe", "(2)")],
            row.Unused.Select(r => (r.Name, r.Suffix)));
        Assert.Equal($"Unused for 2h 00m · Name read at {Now.LocalDateTime:HH:mm}", ((ItemRow)row.Unused[1]).Detail);
        Assert.Equal([("x.exe", "(2)"), ("Session", "")], row.Started.Items.Select(r => (r.Name, r.Suffix)));

        // Items in different groups still take turns.
        var (first, second) = (((GroupRow)row.Unused[0]).Items[0], ((GroupRow)row.Unused[2]).Items[0]);
        first.IsOpen = true;
        second.IsOpen = true;
        Assert.False(first.IsOpen);

        // A group left with one item becomes that item.
        model.Show(Report(5, App("Browser", named, Role(2, 50, ProcessRole.Renderer))), reorder: false);
        Assert.Equal(["Example page", "Web page"], row.Unused.Select(r => r.Name));
    }

    [Fact]
    public void Applications_that_are_not_tracked_show_their_total_when_asked_for()
    {
        var model = Model();
        var refreshes = 0;
        model.SelectionChanged += () => refreshes++;
        var report = Report(5, App("a", Item(1, 200, 2))) with { Others = [App("b", Item(2, 100, 0)), App("c", Item(3, 300, 2), Item(4, 100, 0))] };
        model.Show(report, reorder: true);
        Assert.Empty(model.Others);
        model.IsShowingOthers = true;
        Assert.Equal(1, refreshes);
        model.Show(report, reorder: false);
        Assert.Equal([("c", "400 MB", 1d), ("b", "100 MB", 0.25)], model.Others.Select(a => (a.Name, a.Amount, a.Bar)));
        Assert.Equal(("500 MB", "200 MB unused"), (model.OthersAmount, model.Headline));
        model.Apps[0].IsOpen = true;
        model.Others[0].IsOpen = true;
        Assert.False(model.Apps[0].IsOpen);
        Assert.Single(model.Others[0].Unused);

        model.Closed();
        Assert.False(model.IsShowingOthers);
        Assert.Empty(model.Others);
        Assert.Equal(1, refreshes);
    }

    [Fact]
    public void Nothing_can_be_called_unused_in_the_first_hour()
    {
        var model = Model();
        model.Show(Report(0.5, App("a", Item(1, 200, 0.5))), reorder: true);
        Assert.Equal("Nothing unused", model.Headline);
        Assert.StartsWith("Counting since", model.Summary);
        model.Show(Report(2, App("a", Item(1, 200, 0.5))), reorder: true);
        Assert.Equal("", model.Summary);
    }

    [Fact]
    public void Rows_keep_their_order_and_open_state_while_the_panel_is_open()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 200, 2)), App("b", Item(2, 100, 2))), reorder: true);
        model.Apps[1].IsOpen = true;
        var changed = Report(5, App("a", Item(1, 200, 2)), App("b", Item(2, 900, 2)), App("c", Item(3, 5000, 2)));
        model.Show(changed, reorder: false);
        Assert.Equal(["a", "b", "c"], model.Apps.Select(a => a.Id));
        Assert.True(model.Apps[1].IsOpen);
        model.Show(changed, reorder: true);
        Assert.Equal(["c", "b", "a"], model.Apps.Select(a => a.Id));
    }

    [Fact]
    public void One_application_and_one_item_are_open_at_a_time()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 1, 2), Item(2, 1, 2), Item(3, 1, 0)), App("b", Item(4, 1, 2))), reorder: true);
        var app = model.Apps.Single(a => a.Id == "a");
        app.IsOpen = true;
        app.Unused[0].IsOpen = true;
        app.Rest.Items[0].IsOpen = true;
        Assert.False(app.Unused[0].IsOpen);
        model.Apps.Single(a => a.Id == "b").IsOpen = true;
        Assert.False(app.IsOpen);
    }

    [Fact]
    public void An_application_that_ends_leaves_the_panel()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 1, 2))), reorder: true);
        model.Apps[0].IsOpen = true;
        model.Show(Report(5, App("a")), reorder: false);
        Assert.Empty(model.Apps);
        Assert.True(model.NoneRunning);
        model.Show(Report(5, App("a", Item(1, 1, 2))), reorder: false);
        Assert.False(model.NoneRunning);
        Assert.False(model.Apps[0].IsOpen);
    }

    [Fact]
    public void Choices_are_saved_and_include_chosen_applications_that_are_not_running()
    {
        _saved = _saved with { Apps = [new("gone", "Gone")] };
        var model = Model(new RunningApp("a", "Alpha", Megabyte), new RunningApp("b", "Beta", 4 * Megabyte));
        model.Choose();
        Assert.Equal([0d, 0.25, 1d], model.Choices.Select(c => c.Bar));
        Assert.Equal(["Gone", "Alpha", "Beta"], model.Choices.Select(c => c.Name));
        model.Search = "alp";
        Assert.Equal(0.25, model.Choices.Single().Bar);
        model.Choices.Single().IsChosen = true;
        Assert.Equal(["gone", "a"], _saved.Apps.Select(a => a.Id));
    }

    [Fact]
    public void Choosing_cannot_be_left_with_nothing_chosen()
    {
        var model = Model(new RunningApp("a", "Alpha", Megabyte));
        model.Choose();
        model.FinishChoosing();
        Assert.True(model.IsChoosing);
        model.Choices[0].IsChosen = true;
        model.FinishChoosing();
        Assert.False(model.IsChoosing);
    }

    [Fact]
    public void Changing_language_updates_what_is_already_shown()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 200, 2.5))), reorder: true);
        model.LanguageIndex = (int)LanguageChoice.Korean;
        Assert.Equal("미사용 200 MB", model.Headline);
        Assert.StartsWith("2시간 30분 동안 미사용", ((ItemRow)model.Apps[0].Unused[0]).Detail);
        Assert.Contains("CPU: 알 수 없음", model.Apps[0].Unused[0].Tip);
        Assert.Equal(LanguageChoice.Korean, _saved.Language);
    }

    [Fact]
    public void Changing_language_while_choosing_updates_the_list_and_keeps_the_search()
    {
        _saved = _saved with { Apps = [new("gone", "Gone")] };
        var model = Model(new RunningApp("a", "Alpha", Megabyte));
        model.Choose();
        model.Search = "gon";
        Assert.Equal("Not running", model.Choices.Single().Figure);
        model.LanguageIndex = (int)LanguageChoice.Korean;
        Assert.Equal("실행 중 아님", model.Choices.Single().Figure);
        Assert.Equal("gon", model.Search);
    }

    [Theory]
    [InlineData("en-US", "Exit")]
    [InlineData("ko-KR", "종료")]
    public void Same_as_windows_follows_the_display_language(string display, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(display);
            Assert.Equal(expected, Strings.For(LanguageChoice.SameAsWindows).Exit);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Theory]
    [InlineData(@"C:\work\billing-app", "Unused for 2h 00m · billing-app")]
    [InlineData(@"C:\work\billing-app\.claude\worktrees\fix-totals", "Unused for 2h 00m · billing-app")]
    [InlineData(@"C:\", @"Unused for 2h 00m · C:\")]
    [InlineData(null, "Unused for 2h 00m")]
    public void A_session_shows_its_project_folder(string? folder, string expected)
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 200, 2) with { Kind = ItemKind.Session, Names = [], Folder = folder })), reorder: true);
        var row = (ItemRow)model.Apps[0].Unused[0];
        Assert.Equal(("Unnamed session", expected), (row.Name, row.Detail));
        Assert.EndsWith("Folder: " + (folder ?? "Unknown"), row.Tip);
    }

    [Fact]
    public void Workbooks_that_share_an_instance_share_a_row()
    {
        var model = Model();
        var item = Item(1, 200, 2) with { Kind = ItemKind.Workbook, Names = ["a.xlsx", "b.xlsx", "c.xlsx"] };
        model.Show(Report(5, App("a", item)), reorder: true);
        var row = (ItemRow)model.Apps[0].Unused[0];
        Assert.Equal(("a.xlsx", "+2", "Unused for 2h 00m"), (row.Name, row.Suffix, row.Detail));
        Assert.StartsWith(string.Join(Environment.NewLine, "a.xlsx", "b.xlsx", "c.xlsx", "Committed"), row.Tip);

        model.Show(Report(5, App("a", item with { Names = [], HasNoWindow = true })), reorder: false);
        Assert.Equal(("Workbook name unknown", "Hidden", "Unused for 2h 00m · No visible window"), (row.Name, row.Suffix, row.Detail));
        row.Update(item with { HasNoWindow = true }, Strings.For(LanguageChoice.Korean), 200);
        Assert.Equal("+2 · 숨김", row.Suffix);
    }

    [Fact]
    public void Old_figures_are_removed_when_reading_fails()
    {
        var model = Model();
        model.Show(Report(5, App("a", Item(1, 200, 2))), reorder: true);
        model.ShowUnavailable();
        Assert.Empty(model.Apps);
        Assert.Equal("Figures unavailable", model.Headline);
        Assert.False(model.HasFigures);
    }

    [Theory]
    [InlineData(0, "0 MB")]
    [InlineData(999 * Megabyte, "999 MB")]
    [InlineData(1000 * Megabyte, "1.0 GB")]
    [InlineData(5632 * Megabyte, "5.5 GB")]
    public void Sizes_are_short(long bytes, string expected) => Assert.Equal(expected, Strings.Bytes(bytes));
}
