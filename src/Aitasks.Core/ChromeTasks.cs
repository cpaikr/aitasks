using System.Globalization;

namespace Aitasks.Core;

/// <summary>The table in Chrome's own Task Manager, the only place that links a tab to a process.</summary>
/// <param name="Rows">Cells as displayed. The first names the task, such as "Tab: Example".</param>
public sealed record ChromeTasks(DateTimeOffset ReadAt, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    // Chrome writes these in its display language. Incognito tasks have prefixes of their own,
    // which are left out on purpose so that their titles are never read into a report.
    private static readonly string[] Titles = ["Tab: ", "Extension: ", "Background Page: ", "App: ", "탭: ", "확장 프로그램: ", "백그라운드 페이지: ", "앱: "];
    private static readonly string[] Others = ["Subframe: ", "Tool: ", "서브프레임: ", "도구: "];

    /// <summary>
    /// Names by process, for every listed process. A process without a usable name has none.
    /// Empty when the table does not match the running processes.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> NamesFor(IReadOnlySet<int> chromeProcesses)
    {
        var names = new Dictionary<int, IReadOnlyList<string>>();
        var column = ProcessColumn(chromeProcesses);
        if (column < 0) return names;
        List<string>? current = null;
        foreach (var row in Rows)
        {
            // Tasks that share a process follow the first one, which alone shows the ID.
            if (row[column].Length > 0) names[Id(row[column])!.Value] = current = [];
            if (NameOf(row[0]) is { } name && current?.Contains(name) == false) current.Add(name);
        }
        return names;
    }

    /// <summary>The user can choose the columns, so find the one that holds Chrome's process IDs.</summary>
    private int ProcessColumn(IReadOnlySet<int> chromeProcesses)
    {
        var columns = Rows.Count == 0 ? 0 : Rows.Min(r => r.Count);
        for (var column = 1; column < columns; column++)
        {
            var cells = Rows.Select(r => r[column]).Where(c => c.Length > 0).ToList();
            if (cells.Count > 0 && cells.All(c => Id(c) is { } id && chromeProcesses.Contains(id))) return column;
        }
        return -1;
    }

    private static int? Id(string cell) =>
        int.TryParse(cell, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    private static string? NameOf(string task)
    {
        if (Titles.FirstOrDefault(p => task.StartsWith(p, StringComparison.Ordinal)) is { } prefix) task = task[prefix.Length..];
        else if (!Others.Any(p => task.StartsWith(p, StringComparison.Ordinal))) return null;
        return task.Trim() is { Length: > 0 } name ? name : null;
    }
}
