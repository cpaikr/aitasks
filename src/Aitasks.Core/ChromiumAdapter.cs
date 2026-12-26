using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Aitasks.Core;

/// <summary>Chrome and T3 run several different jobs under the same executable name.</summary>
/// <param name="readTasks">What Chrome's Task Manager last showed, or null if it has not been open.</param>
public sealed partial class ChromiumAdapter(Func<ProcessKey, string[]?> readArguments, Func<ChromeTasks?>? readTasks = null) : IAppAdapter
{
    private sealed record Named(IReadOnlyList<string> Names, DateTimeOffset ReadAt);

    private Dictionary<ProcessKey, ProcessRole?> _roles = [];
    private readonly Dictionary<ProcessKey, Named> _names = [];
    private ChromeTasks? _tasks;

    public static ChromiumAdapter ForThisComputer(Func<ChromeTasks?>? readTasks = null) => new(ReadArguments, readTasks);

    private static bool IsT3(string imageName) =>
        imageName.Equals("T3 Code (Beta).exe", StringComparison.OrdinalIgnoreCase)
        || imageName.Equals("T3 Code.exe", StringComparison.OrdinalIgnoreCase);

    private static bool IsChrome(string imageName) => imageName.Equals("chrome.exe", StringComparison.OrdinalIgnoreCase);

    public bool AppliesTo(string imageName) => IsChrome(imageName) || IsT3(imageName);

    public AdapterReading Read(IReadOnlyList<ProcessSample> running)
    {
        var processes = running.Where(p => AppliesTo(p.ImageName)).ToDictionary(p => p.Key.Id);
        // Only retain known role values. Arguments can contain private URLs and paths.
        var roles = new Dictionary<ProcessKey, ProcessRole?>();
        foreach (var p in processes.Values)
        {
            if (_roles.TryGetValue(p.Key, out var role)) roles[p.Key] = role;
            // A failed read can be transient. Retry on the next sample.
            else if (readArguments(p.Key) is { } args) roles[p.Key] = Identify(p.ImageName, args);
        }
        _roles = roles;

        // T3 also has untyped background processes. Identify the main process by its children.
        foreach (var child in processes.Values)
            if (roles.GetValueOrDefault(child.Key) is ProcessRole.Renderer or ProcessRole.Window or ProcessRole.Gpu
                && processes.TryGetValue(child.ParentId, out var parent)
                && parent.Key.StartFileTime <= child.Key.StartFileTime
                && parent.ImageName.Equals(child.ImageName, StringComparison.OrdinalIgnoreCase)
                && roles.GetValueOrDefault(parent.Key) is null)
                roles[parent.Key] = ProcessRole.Main;

        ReadNames(processes);
        var items = new Dictionary<ProcessKey, ItemDetails>();
        foreach (var (key, role) in roles)
        {
            var named = _names.GetValueOrDefault(key);
            if (role.HasValue || named is not null)
                items[key] = new ItemDetails(ItemKind.Process, named?.Names ?? [], null, ReportedState.Unknown, null,
                    Role: role, NamesReadAt: named?.ReadAt);
        }
        return new AdapterReading(items, true);
    }

    /// <summary>
    /// Names stay after Chrome's Task Manager closes, with the time they were read, because a tab
    /// can since have moved to another page.
    /// </summary>
    private void ReadNames(Dictionary<int, ProcessSample> processes)
    {
        foreach (var ended in _names.Keys.Where(k => processes.GetValueOrDefault(k.Id)?.Key != k).ToList()) _names.Remove(ended);
        // Each reading is applied once, so that an old one cannot name a process with a reused ID.
        if (readTasks?.Invoke() is not { } tasks || ReferenceEquals(tasks, _tasks)) return;
        _tasks = tasks;
        var chrome = processes.Values.Where(p => IsChrome(p.ImageName)).Select(p => p.Key.Id).ToHashSet();
        foreach (var (id, names) in tasks.NamesFor(chrome))
        {
            if (names.Count > 0) _names[processes[id].Key] = new Named(names, tasks.ReadAt);
            else _names.Remove(processes[id].Key);
        }
    }

    private static ProcessRole? Identify(string imageName, string[] args)
    {
        var switches = args.TakeWhile(a => a != "--").ToArray();
        return switches.FirstOrDefault(a => a.StartsWith("--type=", StringComparison.Ordinal)) switch
        {
            "--type=renderer" when switches.Contains("--extension-process") => ProcessRole.Extension,
            "--type=renderer" => IsT3(imageName) ? ProcessRole.Window : ProcessRole.Renderer,
            "--type=gpu-process" => ProcessRole.Gpu,
            "--type=crashpad-handler" => ProcessRole.CrashHandler,
            "--type=utility" when switches.Contains("--utility-sub-type=network.mojom.NetworkService") => ProcessRole.Network,
            "--type=utility" when switches.Contains("--utility-sub-type=audio.mojom.AudioService") => ProcessRole.Audio,
            "--type=utility" when switches.Contains("--utility-sub-type=storage.mojom.StorageService") => ProcessRole.Storage,
            "--type=utility" => ProcessRole.Utility,
            null when IsT3(imageName) && switches.Any(IsServerScript) =>
                switches.Any(a => a is "--bootstrap-fd" || a.StartsWith("--bootstrap-fd=", StringComparison.Ordinal))
                    ? ProcessRole.Server : ProcessRole.ServerHelper,
            _ => null,
        };
    }

    private static bool IsServerScript(string arg) =>
        Path.IsPathFullyQualified(arg)
        && arg.Replace('/', '\\').EndsWith(@"\resources\server.asar\apps\server\dist\bin.mjs", StringComparison.OrdinalIgnoreCase);

    [LibraryImport("ntdll.dll")]
    private static unsafe partial int NtQueryInformationProcess(SafeProcessHandle process, int infoClass,
        byte* buffer, int length, out int needed);

    [LibraryImport("shell32.dll")]
    private static unsafe partial nint CommandLineToArgvW(char* commandLine, out int count);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct UnicodeString
    {
        public ushort Length, MaximumLength;
        public char* Buffer;
    }

    private static unsafe string[]? ReadArguments(ProcessKey key)
    {
        using var process = ProgramInfo.Open(key);
        if (process is null) return null;
        const int processCommandLineInformation = 60;
        NtQueryInformationProcess(process, processCommandLineInformation, null, 0, out var size);
        if (size <= sizeof(UnicodeString) || size > sizeof(UnicodeString) + 65536) return null;
        fixed (byte* data = new byte[size])
        {
            if (NtQueryInformationProcess(process, processCommandLineInformation, data, size, out _) != 0) return null;
            var line = *(UnicodeString*)data;
            if (line.Length == 0 || line.Length % 2 != 0 || (byte*)line.Buffer < data + sizeof(UnicodeString)
                || (byte*)line.Buffer > data + size - line.Length - sizeof(char)
                || line.Buffer[line.Length / sizeof(char)] != '\0') return null;
            var argv = CommandLineToArgvW(line.Buffer, out var count);
            if (argv == 0) return null;
            try
            {
                // Skip the executable itself.
                var args = new string[count - 1];
                for (var i = 1; i < count; i++) args[i - 1] = new string(((char**)argv)[i]);
                return args;
            }
            finally
            {
                LocalFree(argv);
            }
        }
    }
}
