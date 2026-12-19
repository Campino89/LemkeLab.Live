namespace LemkeLab.Dashboard;

public sealed record SystemMetrics(
    string? Hostname, double? CpuPercent, long? MemoryUsedBytes, long? MemoryTotalBytes,
    double? TemperatureCelsius, long? DiskUsedBytes, long? DiskTotalBytes, long? UptimeSeconds);

public sealed record MonitorReading(
    string? Id, string? Name, string? State, double? PingMs, double? Uptime24Percent,
    DateTimeOffset? CheckedAt);

public sealed record Snapshot(
    DateTimeOffset CapturedAt, SystemMetrics? System, bool MonitorSourceAvailable,
    IReadOnlyList<MonitorReading>? Monitors);

public sealed record DashboardResponse(
    DateTimeOffset ServerTime, DateTimeOffset? CapturedAt, bool Stale,
    SystemMetrics? System, bool MonitorSourceAvailable, IReadOnlyList<MonitorReading> Monitors);

public sealed record PortSettings(int Ui = 8080, int Ingest = 8081)
{
    public bool IsValid => Ui is > 0 and <= 65535 && Ingest is > 0 and <= 65535 && Ui != Ingest;
}
