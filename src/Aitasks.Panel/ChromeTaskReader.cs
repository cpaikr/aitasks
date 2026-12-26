using System.Runtime.InteropServices;
using System.Windows.Automation;
using Aitasks.Core;

namespace Aitasks.Panel;

/// <summary>
/// Reads Chrome's Task Manager while the user has it open. It never opens the window itself and
/// reads no other Chrome window. Reading happens in the background, so that a Chrome that has
/// stopped responding cannot delay the figures.
/// </summary>
public sealed class ChromeTaskReader(Action<Exception> failed)
{
    // Exact titles, because a web page's title also reaches a Chrome window's title.
    private static readonly string[] Titles = ["Task Manager - Google Chrome", "작업 관리자 - Chrome", "작업 관리자 - Google Chrome"];

    private volatile ChromeTasks? _latest;
    private int _reading;
    private bool _logged;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowW(string className, string title);

    /// <summary>What was last read, or null if the window has not been open. Starts the next reading.</summary>
    public ChromeTasks? Latest()
    {
        if (Interlocked.Exchange(ref _reading, 1) == 0) Task.Run(Read);
        return _latest;
    }

    private void Read()
    {
        try
        {
            foreach (var title in Titles)
                if (FindWindowW("Chrome_WidgetWin_1", title) is not 0 and var window)
                {
                    if (ReadTable(window) is { Count: > 0 } rows) _latest = new ChromeTasks(DateTimeOffset.Now, rows);
                    break;
                }
        }
        catch (Exception e)
        {
            // Names are extra, so log a persistent problem once and keep the figures.
            if (!_logged) failed(e);
            _logged = true;
        }
        finally
        {
            Volatile.Write(ref _reading, 0);
        }
    }

    // Apart from Read, so that the automation libraries load only once the window exists.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static List<string[]>? ReadTable(nint window)
    {
        try
        {
            // While the window is minimized, Chrome keeps the table only in the unfiltered tree.
            using var unfiltered = new CacheRequest { TreeFilter = Condition.TrueCondition }.Activate();
            var table = AutomationElement.FromHandle(window)
                .FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, "TableView"));
            if (table?.TryGetCurrentPattern(GridPattern.Pattern, out var pattern) != true) return null;
            var grid = (GridPattern)pattern;
            var (rows, columns) = (grid.Current.RowCount, grid.Current.ColumnCount);
            string Cell(int row, int column) => grid.GetItem(row, column).Current.Name;
            List<string[]> read = [.. Enumerable.Range(0, rows).Select(r => Enumerable.Range(0, columns).Select(c => Cell(r, c)).ToArray())];
            // Chrome sorts the rows again every second. If one moved meanwhile, a name could have
            // been paired with another row's process.
            return grid.Current.RowCount == rows && read.Select((row, r) => row[0] == Cell(r, 0)).All(same => same) ? read : null;
        }
        catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or ArgumentException)
        {
            // The window closed or its rows changed while being read. The next reading tries again.
            return null;
        }
    }
}
