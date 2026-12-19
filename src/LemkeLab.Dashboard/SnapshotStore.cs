namespace LemkeLab.Dashboard;

public sealed class SnapshotStore(TimeProvider clock)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(90);
    private readonly object _gate = new();
    private Snapshot? _latest;

    public bool TryPublish(Snapshot snapshot)
    {
        lock (_gate)
        {
            if (_latest is not null && snapshot.CapturedAt <= _latest.CapturedAt) return false;
            _latest = snapshot with { Monitors = Array.AsReadOnly(snapshot.Monitors!.ToArray()) };
            return true;
        }
    }

    public DashboardResponse Read()
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (_latest is null) return new(now, null, true, null, false, []);
            var stale = now - _latest.CapturedAt > StaleAfter;
            // Keep the last reading, but signal staleness explicitly to every client.
            return new(now, _latest.CapturedAt, stale, _latest.System,
                _latest.MonitorSourceAvailable, _latest.Monitors!);
        }
    }
}
