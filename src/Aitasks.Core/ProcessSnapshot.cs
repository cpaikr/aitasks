using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Aitasks.Core;

/// <summary>Identifies one process. Windows reuses IDs, so the start time is part of the key.</summary>
public readonly record struct ProcessKey(int Id, long StartFileTime);

public sealed record ProcessSample(
    ProcessKey Key,
    int ParentId,
    string ImageName,
    long InRamBytes,
    long CommittedBytes,
    TimeSpan Cpu);

public static unsafe partial class ProcessSnapshot
{
    private const int SystemProcessInformation = 5;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    // SYSTEM_PROCESS_INFORMATION on 64-bit Windows. WorkingSetPrivateSize is not in the
    // public headers, but this one call avoids opening every process to read it.
    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct Entry
    {
        [FieldOffset(0)] public uint NextEntryOffset;
        [FieldOffset(8)] public long PrivateWorkingSet;
        [FieldOffset(32)] public long CreateTime;
        [FieldOffset(40)] public long UserTime;
        [FieldOffset(48)] public long KernelTime;
        [FieldOffset(56)] public ushort ImageNameBytes;
        [FieldOffset(64)] public char* ImageName;
        [FieldOffset(80)] public nint ProcessId;
        [FieldOffset(88)] public nint ParentProcessId;
        [FieldOffset(100)] public uint SessionId;
        [FieldOffset(200)] public nint PrivatePageCount;
    }

    [LibraryImport("ntdll.dll")]
    private static partial int NtQuerySystemInformation(int infoClass, void* buffer, int length, out int needed);

    [LibraryImport("ntdll.dll")]
    private static partial int RtlNtStatusToDosError(int status);

    private static readonly uint OwnSession = (uint)System.Diagnostics.Process.GetCurrentProcess().SessionId;
    private static int _bufferSize = 1 << 20;

    /// <summary>Reads every process in the current Windows login session.</summary>
    public static IReadOnlyList<ProcessSample> Take()
    {
        while (true)
        {
            var size = _bufferSize;
            var buffer = (byte*)NativeMemory.Alloc((nuint)size);
            try
            {
                var status = NtQuerySystemInformation(SystemProcessInformation, buffer, size, out var needed);
                if (status == StatusInfoLengthMismatch)
                {
                    // Leave room for processes that start before the next attempt.
                    _bufferSize = Math.Max(size, needed) + (256 << 10);
                    continue;
                }
                if (status != 0)
                    throw new Win32Exception(RtlNtStatusToDosError(status), $"Reading the process list failed (0x{status:X8}).");
                return Parse(buffer);
            }
            finally
            {
                NativeMemory.Free(buffer);
            }
        }
    }

    private static List<ProcessSample> Parse(byte* buffer)
    {
        var result = new List<ProcessSample>();
        for (var at = buffer; ;)
        {
            var entry = (Entry*)at;
            if (entry->SessionId == OwnSession && entry->ProcessId != 0 && entry->ImageName != null)
            {
                result.Add(new ProcessSample(
                    new ProcessKey((int)entry->ProcessId, entry->CreateTime),
                    (int)entry->ParentProcessId,
                    new string(entry->ImageName, 0, entry->ImageNameBytes / sizeof(char)),
                    entry->PrivateWorkingSet,
                    entry->PrivatePageCount,
                    TimeSpan.FromTicks(entry->UserTime + entry->KernelTime)));
            }
            if (entry->NextEntryOffset == 0) return result;
            at += entry->NextEntryOffset;
        }
    }
}
