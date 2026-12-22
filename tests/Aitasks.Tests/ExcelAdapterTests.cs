using Aitasks.Core;

namespace Aitasks.Tests;

public class ExcelAdapterTests
{
    private static AdapterReading Read(params ExcelWindow[] windows) =>
        new ExcelAdapter(() => windows).Read([Make.Process(1, 0, "EXCEL.EXE"), Make.Process(2, 0, "EXCEL.EXE"), Make.Process(3, 0, "other.exe")]);

    private static ExcelWindow Workbook(string title, bool visible = true, int id = 1) => new(id, title, visible);

    private static ItemDetails Only(params ExcelWindow[] windows) => Assert.Single(Read(windows).Items).Value;

    [Theory]
    [InlineData("Budget_2027.xlsx - Excel", "Budget_2027.xlsx")]
    [InlineData("매출 - 집계(1월).xlsb - Excel", "매출 - 집계(1월).xlsb")]
    [InlineData("Budget.xlsx  -  Read-Only - Excel", "Budget.xlsx")]
    [InlineData("Budget.xlsx  -  제한된 보기 - Excel", "Budget.xlsx")]
    [InlineData("Budget.xls  [Compatibility Mode] - Excel", "Budget.xls")]
    [InlineData("Budget.xlsx copy.xlsx - Excel", "Budget.xlsx copy.xlsx")]
    [InlineData("Budget.xlsx:2 - Excel", "Budget.xlsx")]
    [InlineData("Book1:2 - Excel", "Book1")]
    [InlineData("Book1 - Excel (Unlicensed Product)", "Book1")]
    [InlineData("Excel - Excel", "Excel")]
    public void A_workbook_is_named_from_its_title(string title, string expected) =>
        Assert.Equal([expected], Only(Workbook(title)).Names);

    [Fact]
    public void Workbooks_in_one_instance_are_listed_once_each()
    {
        var item = Only(Workbook("b.xlsx:1 - Excel"), Workbook("b.xlsx:2 - Excel"), Workbook("a.xlsx - Excel"),
            Workbook("PERSONAL.XLSB - Excel", visible: false), Workbook("Excel", visible: false));
        Assert.Equal(["a.xlsx", "b.xlsx"], item.Names);
        Assert.False(item.HasNoWindow);
    }

    [Fact]
    public void Separate_instances_are_separate_items()
    {
        var items = Read(Workbook("a.xlsx - Excel"), Workbook("b.xlsx - Excel", id: 2)).Items;
        Assert.Equal(["a.xlsx", "b.xlsx"], items.OrderBy(i => i.Key.Id).Select(i => i.Value.Names.Single()));
    }

    [Fact]
    public void An_instance_without_a_visible_window_says_so()
    {
        var item = Only(Workbook("a.xlsx - Excel", visible: false));
        Assert.Equal(["a.xlsx"], item.Names);
        Assert.True(item.HasNoWindow);
        Assert.Empty(Only(Workbook("Excel", visible: false), Workbook("", visible: false)).Names);
    }

    [Fact]
    public void Windows_of_other_programs_and_processes_without_windows_are_left_alone() =>
        Assert.Empty(Read(Workbook("a.xlsx - Excel", id: 3), Workbook("b.xlsx - Excel", id: 99)).Items);

    [Fact]
    public void Windows_are_not_read_when_excel_is_not_running() =>
        Assert.Empty(new ExcelAdapter(() => throw new InvalidOperationException()).Read([Make.Process(3, 0, "other.exe")]).Items);
}
