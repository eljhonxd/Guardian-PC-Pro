namespace Guardian.Core;

public enum SensorState { Available, Partial, Unavailable, PermissionDenied, Error }

public sealed record SensorResult<T>(T Data, SensorState State, string Source, string? Detail = null);

public sealed record ProcessObservation(int Pid, string Name, DateTimeOffset? StartedUtc,
    string? Executable, double? CpuPercent, long? MemoryBytes, int? ParentPid = null)
{
    public string? MemoryMiB => MemoryBytes is long bytes ? (bytes / 1048576d).ToString("N1") : null;
}

public sealed record ConnectionObservation(int Pid, string Protocol, string LocalEndpoint,
    string? RemoteEndpoint, string? State, string? Application = null, DateTimeOffset? OwnerStartedUtc = null, TimeSpan? ObservedDuration = null);

public sealed record ResourceObservation(double? CpuPercent, double? MemoryPercent, double? NetworkBytesPerSecond);

public enum Severity { Information, Low, Review, High, Confirmed }

public sealed record SecurityEvent(DateTimeOffset ObservedUtc, string Source, string Application,
    string Title, Severity Severity, string Evidence, long Id = 0, bool Reviewed = false,
    [property: System.Text.Json.Serialization.JsonIgnore] string? PreviousPath = null)
{
    public string Classification => AlertExplanation.Classification(Severity);
    public string SafeAction => AlertExplanation.SafeAction(this);
}

public sealed record WatchedApplication(string Executable, double CpuThreshold = 35, long PeakMemory = 0);

public interface IProcessSensor
{
    SensorResult<IReadOnlyList<ProcessObservation>> Read(CancellationToken cancellationToken);
    void Reset();
}

public interface INetworkSensor
{
    SensorResult<IReadOnlyList<ConnectionObservation>> Read(CancellationToken cancellationToken);
}

public interface IResourceSensor
{
    SensorResult<ResourceObservation> Read(CancellationToken cancellationToken);
    void Reset();
}

public sealed record TimelineQuery(string Search = "", Severity? Severity = null,
    DateTimeOffset? FromUtc = null, DateTimeOffset? ToUtc = null, int Offset = 0, int Limit = 100,
    string? ExactApplication = null, bool IncludeEvidence = true);

public sealed record GuardianSettings(bool LightTheme = false, bool ReduceMotion = false, int IntervalSeconds = 5,
    int RetentionDays = 14, int EventLimit = 10_000, bool StartMonitoring = true, int FileChangeThreshold = 40,
    bool KeepFileNames = false, int WindowBackdrop = 2, bool EnableEtw = false, bool EnableSysmon = false,
    int HistoryMiB = 32, bool OmitApplicationNames = false, bool SetupCompleted = false)
{
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(IntervalSeconds, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(IntervalSeconds, 60);
        ArgumentOutOfRangeException.ThrowIfLessThan(RetentionDays, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(RetentionDays, 365);
        ArgumentOutOfRangeException.ThrowIfLessThan(EventLimit, 100);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(EventLimit, 50_000);
        ArgumentOutOfRangeException.ThrowIfLessThan(HistoryMiB, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(HistoryMiB, 256);
        if (WindowBackdrop is not (1 or 2 or 3)) throw new ArgumentOutOfRangeException(nameof(WindowBackdrop));
        ArgumentOutOfRangeException.ThrowIfLessThan(FileChangeThreshold, 10);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(FileChangeThreshold, 256);
    }
}
