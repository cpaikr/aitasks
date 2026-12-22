namespace Aitasks.Core;

/// <summary>What is remembered about one process between samples.</summary>
internal sealed class ProcessActivity
{
    /// <summary>
    /// Idle programs still wake briefly. Less than this much CPU time within
    /// <see cref="Window"/>, about 1% of one processor core, does not count as use.
    /// </summary>
    public static readonly TimeSpan MeaningfulCpu = TimeSpan.FromMilliseconds(600);
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan HistoryStep = TimeSpan.FromMinutes(1);
    public const int HistoryLength = 8 * 60;

    private readonly Queue<long> _inRam = new();
    private DateTimeOffset _windowStart;
    private TimeSpan _windowCpu;
    private DateTimeOffset _previousTime;
    private TimeSpan _previousCpu;
    private DateTimeOffset _nextHistory;

    public ProcessActivity(ProcessSample sample, DateTimeOffset now)
    {
        LastUsed = _windowStart = _previousTime = now;
        _windowCpu = _previousCpu = sample.Cpu;
        _nextHistory = now;
        RecordHistory(sample, now);
    }

    /// <summary>Last meaningful use, or when collection began if none was seen.</summary>
    public DateTimeOffset LastUsed { get; private set; }

    /// <summary>Last meaningful use that was actually seen.</summary>
    public DateTimeOffset? LastSeenUse { get; private set; }

    /// <summary>Share of the whole computer's CPU, from 0 to 1, or null before a second sample.</summary>
    public double? CpuShare { get; private set; }

    public IReadOnlyList<long> InRamHistory => [.. _inRam];

    public void Observe(ProcessSample sample, DateTimeOffset now)
    {
        var elapsed = now - _previousTime;
        if (elapsed > TimeSpan.Zero)
            CpuShare = Math.Clamp((sample.Cpu - _previousCpu) / elapsed / Environment.ProcessorCount, 0, 1);
        _previousTime = now;
        _previousCpu = sample.Cpu;

        var used = sample.Cpu - _windowCpu >= MeaningfulCpu;
        if (used) LastSeenUse = LastUsed = now;
        if (used || now - _windowStart >= Window)
        {
            _windowStart = now;
            _windowCpu = sample.Cpu;
        }
        RecordHistory(sample, now);
    }

    private void RecordHistory(ProcessSample sample, DateTimeOffset now)
    {
        if (now < _nextHistory) return;
        _nextHistory = now + HistoryStep;
        _inRam.Enqueue(sample.InRamBytes);
        if (_inRam.Count > HistoryLength) _inRam.Dequeue();
    }
}
