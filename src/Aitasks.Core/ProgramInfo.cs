using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Aitasks.Core;

/// <summary>Facts about a process's program that the snapshot does not carry.</summary>
public interface IProgramInfo
{
    /// <summary>The executable path, or null when Windows does not allow reading it.</summary>
    string? PathOf(ProcessKey key);

    /// <summary>The name the program gives itself, or null when it has none.</summary>
    string? DescriptionOf(string path);

    /// <summary>Drops cached facts about processes that have ended.</summary>
    void Forget(IReadOnlySet<ProcessKey> running);
}

public sealed partial class ProgramInfo : IProgramInfo
{
    private const uint QueryLimitedInformation = 0x1000;

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(nint process, out long created, out long exited, out long kernel, out long user);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, [Out] char[] name, ref uint size);

    private readonly Dictionary<ProcessKey, string?> _paths = [];
    private readonly Dictionary<string, string?> _descriptions = new(StringComparer.OrdinalIgnoreCase);

    public string? PathOf(ProcessKey key)
    {
        if (!_paths.TryGetValue(key, out var path)) _paths[key] = path = ReadPath(key);
        return path;
    }

    public string? DescriptionOf(string path)
    {
        if (_descriptions.TryGetValue(path, out var description)) return description;
        try
        {
            description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            description = null;
        }
        return _descriptions[path] = string.IsNullOrEmpty(description) ? null : description;
    }

    public void Forget(IReadOnlySet<ProcessKey> running)
    {
        foreach (var key in _paths.Keys.Where(k => !running.Contains(k)).ToList()) _paths.Remove(key);
    }

    private static string? ReadPath(ProcessKey key)
    {
        var process = OpenProcess(QueryLimitedInformation, false, key.Id);
        if (process == 0) return null;
        try
        {
            // Windows may have given the ID to another program since the snapshot. It cannot do
            // so while this handle is open.
            if (!GetProcessTimes(process, out var started, out _, out _, out _) || started != key.StartFileTime) return null;
            var name = new char[1024];
            var size = (uint)name.Length;
            return QueryFullProcessImageName(process, 0, name, ref size) ? new string(name, 0, (int)size) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }
}

public static partial class AppIdentity
{
    [GeneratedRegex(@"\\WindowsApps\\(?<name>[^\\_]+)_[^\\_]+_[^\\_]*_[^\\_]*_(?<publisher>[^\\_]+)\\", RegexOptions.IgnoreCase)]
    private static partial Regex StorePackage();

    /// <summary>
    /// An identity that survives restarts and updates: the Store package family, otherwise the
    /// program's file name. Package identity comes from the path because programs started by a
    /// Store app can inherit its identity from Windows without belonging to it.
    /// </summary>
    public static string For(string imageName, string? path)
    {
        if (path is not null && StorePackage().Match(path) is { Success: true } match)
            return $"package:{match.Groups["name"].Value}_{match.Groups["publisher"].Value}".ToLowerInvariant();
        return $"program:{imageName}".ToLowerInvariant();
    }
}
