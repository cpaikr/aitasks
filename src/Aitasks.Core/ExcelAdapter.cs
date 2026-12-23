using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Aitasks.Core;

/// <summary>A main window of Excel. Some hold no workbook and are titled "Excel" or nothing.</summary>
public sealed record ExcelWindow(int ProcessId, string Title, bool IsVisible);

/// <summary>
/// Reads window titles and optional local launcher diagnostics without connecting to Excel.
/// </summary>
public sealed partial class ExcelAdapter(Func<IReadOnlyList<ExcelWindow>> readWindows, string? sessionDirectory = null) : IAppAdapter
{
    public static ExcelAdapter ForThisComputer()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new(ExcelWindows.Read, local.Length == 0 ? null : Path.Combine(local, "xllock", "excel-sessions"));
    }

    public bool AppliesTo(string imageName) => imageName.Equals("excel.exe", StringComparison.OrdinalIgnoreCase);

    public AdapterReading Read(IReadOnlyList<ProcessSample> running)
    {
        var instances = running.Where(p => AppliesTo(p.ImageName)).Select(p => p.Key).ToList();
        var items = new Dictionary<ProcessKey, ItemDetails>();
        if (instances.Count == 0) return new AdapterReading(items, true);

        var byProcess = readWindows().ToLookup(w => w.ProcessId);
        foreach (var key in instances)
        {
            var session = sessionDirectory is null ? null : XllockSessions.Read(sessionDirectory, key, running);
            // A verified instance can outlive its last window. Other windowless processes
            // may be helpers (e.g. Protected View) and stay with their parent as before.
            if (session is not null || byProcess.Contains(key.Id))
                items[key] = Describe([.. byProcess[key.Id]]) with { ExcelSession = session };
        }
        return new AdapterReading(items, true);
    }

    private static ItemDetails Describe(IReadOnlyList<ExcelWindow> windows)
    {
        // Beside a visible workbook, hidden ones are background files such as PERSONAL.XLSB.
        // In an instance with nothing visible, a hidden one is the only clue to what it is.
        var workbooks = windows.Select(w => (Name: WorkbookName(w.Title), w.IsVisible)).Where(w => w.Name is not null).ToList();
        var anyVisible = workbooks.Any(w => w.IsVisible);
        var names = workbooks.Where(w => w.IsVisible || !anyVisible).Select(w => w.Name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase);
        return new ItemDetails(ItemKind.Workbook, [.. names], null, ReportedState.Unknown, null,
            HasNoWindow: !windows.Any(w => w.IsVisible));
    }

    private static string? WorkbookName(string title)
    {
        var name = ApplicationName().Replace(title, "").Trim();
        // Excel adds states such as "Read-Only" after the name, in its own language. A file
        // extension shows where the name ends; without one, the title is kept as it is.
        if (UpToExtension().Match(name) is { Success: true } file) name = file.Value;
        name = WindowNumber().Replace(name, "");
        return name.Length == 0 ? null : name;
    }

    [GeneratedRegex(@"(^|\s+-\s+)Excel(\s*\(.*\))?\s*$")]
    private static partial Regex ApplicationName();

    [GeneratedRegex(@"^.+\.(xls[xmb]?|xlt[xm]?|xla[m]?|csv|txt|ods|xml)(?=$|[\s:])", RegexOptions.IgnoreCase)]
    private static partial Regex UpToExtension();

    /// <summary>A workbook open in two windows is titled "Name:1" and "Name:2".</summary>
    [GeneratedRegex(@":\d+$")]
    private static partial Regex WindowNumber();
}

internal static class ExcelWindows
{
    private delegate bool WindowCallback(nint window, nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(nint window, [Out] char[] name, int size);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(nint window, [Out] char[] text, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    /// <summary>Titles come from Windows itself, so an Excel that is not responding cannot block this.</summary>
    public static IReadOnlyList<ExcelWindow> Read()
    {
        var buffer = new char[1024];
        var found = new List<ExcelWindow>();
        var completed = EnumWindows((window, _) =>
        {
            if (!buffer.AsSpan(0, GetClassNameW(window, buffer, buffer.Length)).SequenceEqual("XLMAIN")) return true;
            GetWindowThreadProcessId(window, out var id);
            var title = new string(buffer, 0, GetWindowTextW(window, buffer, buffer.Length));
            found.Add(new ExcelWindow((int)id, title, IsWindowVisible(window)));
            return true;
        }, 0);
        return completed ? found : throw new Win32Exception();
    }
}
