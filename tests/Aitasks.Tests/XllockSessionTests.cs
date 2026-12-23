using System.Text.Json;
using Aitasks.Core;
using Aitasks.Panel;

namespace Aitasks.Tests;

public class XllockSessionTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("aitasks-excel-");
    private const long ExcelStart = 134000000000000001;
    private const long LauncherStart = 134000000000000002;
    private static readonly ProcessSample Excel = Make.Process(123, 0, "EXCEL.EXE", start: ExcelStart);
    private static readonly ProcessSample Launcher = Make.Process(456, 0, "xllock-explorer.exe", start: LauncherStart);
    private static readonly DateTime End = new(2026, 12, 23, 7, 0, 0, DateTimeKind.Utc);
    private string PathOfRecord => Path.Combine(_directory.FullName, "123-134000000000000001.json");
    public void Dispose() => _directory.Delete(recursive: true);

    private static string Snapshot(string state = "closed", string mode = "edit") => $$"""
        {"schema":1,"excelPid":123,"excelStartFileTime":134000000000000001,
         "launcherPid":456,"launcherStartFileTime":134000000000000002,"version":"0.3.5",
         "mode":"{{mode}}","state":"{{state}}","updatedAtUtc":"2026-12-23T07:00:00.0000000Z","extra":"ignored"}
        """;

    private ExcelAdapter Adapter(bool visible = false) =>
        new(() => [new ExcelWindow(123, "Plan.xlsx - Excel", visible)], _directory.FullName);

    private ItemDetails Read(params ProcessSample[] samples) => Adapter().Read(samples).Items.Single().Value;

    [Theory]
    [InlineData("starting", ExcelSessionState.Starting)]
    [InlineData("opened", ExcelSessionState.Opened)]
    [InlineData("displayed", ExcelSessionState.Displayed)]
    public void An_incomplete_record_requires_the_exact_live_launcher(string state, ExcelSessionState expected)
    {
        File.WriteAllText(PathOfRecord, Snapshot(state, "readOnly"));
        Assert.Equal(new ExcelSession(ExcelMode.ReadOnly, expected, null), Read(Excel, Launcher).ExcelSession);
        var unknown = new ExcelSession(ExcelMode.ReadOnly, ExcelSessionState.Unknown, null);
        Assert.Equal(unknown, Read(Excel).ExcelSession);
        Assert.Equal(unknown, Read(Excel, Make.Process(456, 0, "xllock-explorer.exe", start: LauncherStart + 1)).ExcelSession);
        Assert.Equal(unknown, Read(Excel, Make.Process(457, 0, "xllock-explorer.exe", start: LauncherStart)).ExcelSession);
    }

    [Fact]
    public void An_old_record_does_not_follow_a_reused_excel_pid()
    {
        File.WriteAllText(PathOfRecord, Snapshot());
        Assert.Null(Read(Make.Process(123, 0, "excel.exe", start: ExcelStart + 1)).ExcelSession);
    }

    [Theory]
    [InlineData("closed", ExcelSessionState.Closed)]
    [InlineData("unconfirmed", ExcelSessionState.Unconfirmed)]
    [InlineData("openFailed", ExcelSessionState.OpenFailed)]
    public void Tracking_can_end_before_the_excel_process_exits(string state, ExcelSessionState expected)
    {
        File.WriteAllText(PathOfRecord, Snapshot(state));
        var item = new ExcelAdapter(() => [], _directory.FullName).Read([Excel]).Items[Excel.Key];
        Assert.True(item.HasNoWindow);
        Assert.Empty(item.Names);
        Assert.Equal(new ExcelSession(ExcelMode.Edit, expected, End), item.ExcelSession);
        Assert.Equal(item.ExcelSession, Read(Excel, Launcher).ExcelSession);
    }

    [Fact]
    public void Invalid_or_unavailable_diagnostics_preserve_the_window_reading()
    {
        void Check()
        {
            var reading = Adapter().Read([Excel]);
            Assert.True(reading.IsComplete);
            var item = reading.Items[Excel.Key];
            Assert.True(item.HasNoWindow);
            Assert.Equal(["Plan.xlsx"], item.Names);
            Assert.Null(item.ExcelSession);
        }

        Check();
        var valid = Snapshot();
        foreach (var invalid in new[] { "{", "null", "{}", Snapshot("future"), Snapshot(mode: "view"),
            valid.Replace("\"schema\":1", "\"schema\":2"), valid.Replace("123,", "124,"),
            valid.Replace("134000000000000001", "134000000000000002"),
            valid.Replace("2026-12-23", "invalid"), valid.Replace("0000000Z", "0000000"),
            valid.Replace("\"launcherPid\":456,", ""), valid.Replace("\"schema\":1", "\"schema\":2,\"schema\":1") })
        {
            File.WriteAllText(PathOfRecord, invalid);
            Check();
        }
        File.WriteAllText(PathOfRecord, valid);
        using var locked = File.Open(PathOfRecord, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Check();
    }

    [Fact]
    public void Panel_and_command_follow_the_same_updates_independently_of_visibility_and_idle_time()
    {
        var clock = new FakeClock();
        var visible = false;
        var adapter = new ExcelAdapter(() => [new(123, "Plan.xlsx - Excel", visible)], _directory.FullName);
        var monitor = new UsageMonitor(() => [Excel], () => new(8, 16), new FakePrograms(), clock, [adapter]);
        var row = new ItemRow(Excel.Key, _ => { });
        JsonElement Sample(LanguageChoice language)
        {
            monitor.Sample();
            var report = monitor.Report([new("program:excel.exe", "Excel")]);
            var item = report.Apps.Single().Items.Single();
            row.Update(item, Strings.For(language), item.CommittedBytes);
            using var json = JsonDocument.Parse(AgentReport.ToJson(report));
            return json.RootElement.GetProperty("applications")[0].GetProperty("items")[0].Clone();
        }

        File.WriteAllText(PathOfRecord, Snapshot());
        var hidden = Sample(LanguageChoice.English);
        Assert.True(hidden.GetProperty("noVisibleWindow").GetBoolean());
        Assert.False(hidden.GetProperty("unused").GetBoolean());
        var session = hidden.GetProperty("excelSession");
        Assert.Equal("xllock", session.GetProperty("origin").GetString());
        Assert.Equal("edit", session.GetProperty("mode").GetString());
        Assert.Equal("closed", session.GetProperty("state").GetString());
        Assert.Equal(End, session.GetProperty("endedAtUtc").GetDateTime());
        Assert.Equal("Hidden", row.Suffix);
        Assert.Contains("xllock · Edit · Tracked workbook closed", row.Detail);
        Assert.Contains($"Tracking ended {End.ToLocalTime():yyyy-MM-dd HH:mm:ss}", row.Tip);
        var changes = new List<string?>();
        row.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Sample(LanguageChoice.English);
        Assert.Empty(changes);

        visible = true;
        clock.Now += TimeSpan.FromHours(2);
        File.WriteAllText(PathOfRecord, Snapshot("displayed", "readOnly"));
        var shown = Sample(LanguageChoice.Korean);
        Assert.False(shown.TryGetProperty("noVisibleWindow", out _));
        Assert.True(shown.GetProperty("unused").GetBoolean());
        session = shown.GetProperty("excelSession");
        Assert.Equal("readOnly", session.GetProperty("mode").GetString());
        Assert.Equal("unknown", session.GetProperty("state").GetString());
        Assert.False(session.TryGetProperty("endedAtUtc", out _));
        Assert.Empty(row.Suffix);
        Assert.Contains("xllock · 읽기 전용 · 결과 알 수 없음", row.Detail);
        Assert.DoesNotContain("추적 종료", row.Tip);

        File.Delete(PathOfRecord);
        Assert.False(Sample(LanguageChoice.English).TryGetProperty("excelSession", out _));
        Assert.DoesNotContain("xllock", row.Detail);
        Assert.DoesNotContain("xllock", row.Tip);
    }
}
