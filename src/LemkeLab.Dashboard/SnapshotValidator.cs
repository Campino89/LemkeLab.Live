namespace LemkeLab.Dashboard;

public sealed class SnapshotValidator(TimeProvider clock)
{
    public const int MaxMonitors = 100;
    private static readonly HashSet<string> States = new(StringComparer.Ordinal)
        { "up", "down", "pending", "maintenance", "unknown" };

    public IReadOnlyList<string> Validate(Snapshot? snapshot)
    {
        var errors = new List<string>();
        if (snapshot is null) return ["snapshot required"];
        var now = clock.GetUtcNow();
        if (snapshot.CapturedAt < now.AddMinutes(-5) || snapshot.CapturedAt > now.AddSeconds(30))
            errors.Add("capturedAt outside allowed time window");

        var s = snapshot.System;
        if (s is null) errors.Add("system required");
        else
        {
            if (string.IsNullOrWhiteSpace(s.Hostname) || s.Hostname.Length > 128) errors.Add("hostname invalid");
            if (!Range(s.CpuPercent, 0, 100)) errors.Add("cpuPercent invalid");
            if (!Range(s.TemperatureCelsius, -50, 150)) errors.Add("temperatureCelsius invalid");
            if (!Capacity(s.MemoryUsedBytes, s.MemoryTotalBytes)) errors.Add("memory invalid");
            if (!Capacity(s.DiskUsedBytes, s.DiskTotalBytes)) errors.Add("disk invalid");
            if (s.UptimeSeconds is < 0) errors.Add("uptimeSeconds invalid");
        }

        if (snapshot.Monitors is null || snapshot.Monitors.Count > MaxMonitors)
            errors.Add("monitors missing or too many");
        else
        {
            if (!snapshot.MonitorSourceAvailable && snapshot.Monitors.Count != 0)
                errors.Add("unavailable source cannot contain monitors");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in snapshot.Monitors)
            {
                if (m is null) { errors.Add("monitor invalid"); continue; }
                if (string.IsNullOrWhiteSpace(m.Id) || m.Id.Length > 64 || !ids.Add(m.Id))
                    errors.Add("monitor id invalid or duplicate");
                if (string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 160) errors.Add("monitor name invalid");
                if (m.State is null || !States.Contains(m.State)) errors.Add("monitor state invalid");
                if (!Range(m.PingMs, 0, 3_600_000)) errors.Add("monitor ping invalid");
                if (!Range(m.Uptime24Percent, 0, 100)) errors.Add("monitor uptime invalid");
                if (m.CheckedAt > now.AddSeconds(30)) errors.Add("monitor time in future");
            }
        }
        return errors;
    }

    private static bool Range(double? v, double min, double max) =>
        v is null || (double.IsFinite(v.Value) && v >= min && v <= max);

    private static bool Capacity(long? used, long? total) =>
        (used is null && total is null) || (used is >= 0 && total is > 0 && used <= total);
}
