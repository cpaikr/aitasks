using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aitasks.Core;

public enum ExcelMode { Edit, ReadOnly }
public enum ExcelSessionState { Starting, Opened, Displayed, Closed, OpenFailed, Unconfirmed, Unknown }

/// <summary>Describes the launcher's tracked workbook. Excel can still hold other workbooks.</summary>
public sealed record ExcelSession(ExcelMode Mode, ExcelSessionState State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTime? EndedAtUtc)
{
    public string Origin => "xllock";
}

internal static class XllockSessions
{
    private sealed record Snapshot(int Schema, int ExcelPid, long ExcelStartFileTime,
        int LauncherPid, long LauncherStartFileTime, string Version, string Mode, string State, DateTime UpdatedAtUtc);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
    };

    public static ExcelSession? Read(string directory, ProcessKey excel, IReadOnlyList<ProcessSample> running)
    {
        var path = Path.Combine(directory, FormattableString.Invariant($"{excel.Id}-{excel.StartFileTime}.json"));
        if (!File.Exists(path)) return null;
        Snapshot? record;
        try
        {
            // Allow the launcher to atomically replace the snapshot while we read the previous one.
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length > 16 * 1024) return null;
            record = JsonSerializer.Deserialize<Snapshot>(file, Options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }

        if (record is not { Schema: 1, ExcelPid: > 0, ExcelStartFileTime: > 0, LauncherPid: > 0,
                LauncherStartFileTime: > 0, UpdatedAtUtc.Kind: DateTimeKind.Utc }
            || string.IsNullOrWhiteSpace(record.Version) || record.LauncherPid == excel.Id
            || new ProcessKey(record.ExcelPid, record.ExcelStartFileTime) != excel) return null;

        if (record.Mode is not ("edit" or "readOnly")) return null;
        var mode = record.Mode == "edit" ? ExcelMode.Edit : ExcelMode.ReadOnly;
        ExcelSessionState? state = record.State switch
        {
            "starting" => ExcelSessionState.Starting,
            "opened" => ExcelSessionState.Opened,
            "displayed" => ExcelSessionState.Displayed,
            "closed" => ExcelSessionState.Closed,
            "openFailed" => ExcelSessionState.OpenFailed,
            "unconfirmed" => ExcelSessionState.Unconfirmed,
            _ => null,
        };
        if (state is null) return null;
        if (state is ExcelSessionState.Closed or ExcelSessionState.OpenFailed or ExcelSessionState.Unconfirmed)
            return new(mode, state.Value, record.UpdatedAtUtc);

        // A launcher that disappeared without a final update tells us nothing about closure.
        var launcher = new ProcessKey(record.LauncherPid, record.LauncherStartFileTime);
        return new(mode, running.Any(p => p.Key == launcher) ? state.Value : ExcelSessionState.Unknown, null);
    }
}
