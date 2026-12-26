namespace Aitasks.Core;

/// <summary>
/// Adds detail about one application's items. The figures never depend on it: when it fails,
/// the application's processes are still listed.
/// </summary>
public interface IAppAdapter
{
    /// <summary>Whether this adapter should be able to describe processes of this program.</summary>
    bool AppliesTo(string imageName);

    AdapterReading Read(IReadOnlyList<ProcessSample> running);
}

/// <param name="Items">Details by main process. Only sessions and workbooks include descendants.</param>
/// <param name="IsComplete">False when some details could not be read.</param>
public sealed record AdapterReading(IReadOnlyDictionary<ProcessKey, ItemDetails> Items, bool IsComplete);

public enum ReportedState
{
    /// <summary>The application gave no state this version understands. Judge by CPU use.</summary>
    Unknown,
    Idle,
    Busy,
}

/// <param name="Names">Empty when unknown. Several when things the application keeps together share the item.</param>
/// <param name="IdleSince">When the application says the item became idle.</param>
/// <param name="HasNoWindow">The item is known to have nothing on screen.</param>
/// <param name="NamesReadAt">When names were read that may have changed since. Null when they are current.</param>
public sealed record ItemDetails(ItemKind Kind, IReadOnlyList<string> Names, string? Folder, ReportedState State,
    DateTimeOffset? IdleSince, bool HasNoWindow = false, ProcessRole? Role = null, ExcelSession? ExcelSession = null,
    DateTimeOffset? NamesReadAt = null);
