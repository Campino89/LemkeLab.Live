using LemkeLab.Dashboard;
using NUnit.Framework;

namespace LemkeLab.Dashboard.Tests;

internal sealed class FakeTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}
internal static class Samples
{
    public static Snapshot Good(DateTimeOffset now) => new(now,
        new("homelab", 22.5, 400, 800, 45, 50, 100, 1000), true,
        [new("1", "Kuma", "up", 50, 99.8, now)]);
}

[TestFixture]
public class CoreTests
{
    [Test]
    public void ValidSnapshotIsAccepted()
    {
        var t = new FakeTime();
        Assert.That(new SnapshotValidator(t).Validate(Samples.Good(t.Now)), Is.Empty);
    }

    [TestCase(-1)]
    [TestCase(101)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void RejectsInvalidCpu(double value)
    {
        var t = new FakeTime();
        var sample = Samples.Good(t.Now);
        Assert.That(new SnapshotValidator(t).Validate(sample with
        { System = sample.System! with { CpuPercent = value } }), Does.Contain("cpuPercent invalid"));
    }

    [Test]
    public void AllowsUnavailableMetrics()
    {
        var t = new FakeTime();
        Assert.That(new SnapshotValidator(t).Validate(new(t.Now,
            new("homelab", null, null, null, null, null, null, null), false, [])), Is.Empty);
    }

    [Test]
    public void RejectsMemoryGreaterThanTotal()
    {
        var t = new FakeTime();
        var s = Samples.Good(t.Now);
        Assert.That(new SnapshotValidator(t).Validate(s with
        { System = s.System! with { MemoryUsedBytes = 801 } }), Does.Contain("memory invalid"));
    }

    [Test]
    public void RejectsNegativeDisk()
    {
        var t = new FakeTime();
        var s = Samples.Good(t.Now);
        Assert.That(new SnapshotValidator(t).Validate(s with
        { System = s.System! with { DiskUsedBytes = -1 } }), Does.Contain("disk invalid"));
    }

    [Test]
    public void RejectsFutureAndOldSnapshots()
    {
        var t = new FakeTime();
        var v = new SnapshotValidator(t);
        Assert.Multiple(() =>
        {
            Assert.That(v.Validate(Samples.Good(t.Now.AddSeconds(31))), Is.Not.Empty);
            Assert.That(v.Validate(Samples.Good(t.Now.AddMinutes(-6))), Is.Not.Empty);
        });
    }

    [Test]
    public void DuplicateMonitorRejected()
    {
        var t = new FakeTime();
        var s = Samples.Good(t.Now);
        Assert.That(new SnapshotValidator(t).Validate(s with
        { Monitors = [s.Monitors![0], s.Monitors[0]] }), Does.Contain("monitor id invalid or duplicate"));
    }

    [Test]
    public void InvalidStateRejected()
    {
        var t = new FakeTime();
        var s = Samples.Good(t.Now);
        Assert.That(new SnapshotValidator(t).Validate(s with
        { Monitors = [s.Monitors![0] with { State = "green" }] }), Does.Contain("monitor state invalid"));
    }

    [Test]
    public void UnavailableSourceMustNotClaimMonitors()
    {
        var t = new FakeTime();
        Assert.That(new SnapshotValidator(t).Validate(Samples.Good(t.Now) with
        { MonitorSourceAvailable = false }), Does.Contain("unavailable source cannot contain monitors"));
    }

    [Test]
    public void MonitorLimitEnforced()
    {
        var t = new FakeTime();
        var s = Samples.Good(t.Now);
        Assert.That(new SnapshotValidator(t).Validate(s with { Monitors =
            Enumerable.Range(1,101).Select(i => s.Monitors![0] with { Id = i.ToString() }).ToArray() }), Is.Not.Empty);
    }

    [Test]
    public void StoreStartsUnknownThenBecomesStale()
    {
        var t = new FakeTime();
        var store = new SnapshotStore(t);
        Assert.That(store.Read().Stale, Is.True);
        Assert.That(store.Read().System, Is.Null);
        Assert.That(store.TryPublish(Samples.Good(t.Now)), Is.True);
        Assert.That(store.Read().Stale, Is.False);
        t.Now = t.Now.AddSeconds(91);
        Assert.That(store.Read().Stale, Is.True);
        Assert.That(store.Read().System!.CpuPercent, Is.EqualTo(22.5));
    }

    [Test]
    public void StoreRejectsReplaysAndOutOfOrder()
    {
        var t = new FakeTime();
        var store = new SnapshotStore(t);
        Assert.That(store.TryPublish(Samples.Good(t.Now)), Is.True);
        Assert.That(store.TryPublish(Samples.Good(t.Now)), Is.False);
        Assert.That(store.TryPublish(Samples.Good(t.Now.AddSeconds(-1))), Is.False);
    }

    [Test]
    public void StoreCopiesMonitorList()
    {
        var t = new FakeTime();
        var s = Samples.Good(t.Now);
        var list = s.Monitors!.ToList();
        var store = new SnapshotStore(t);
        store.TryPublish(s with { Monitors = list });
        list.Clear();
        Assert.That(store.Read().Monitors, Has.Count.EqualTo(1));
    }

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("Basic abc", false)]
    [TestCase("Bearer 123", false)]
    [TestCase("Bearer 01234567890123456789012345678901", true)]
    [TestCase("Bearer 01234567890123456789012345678902", false)]
    public void AuthenticatorChecksToken(string? header, bool expected) =>
        Assert.That(new IngestAuthenticator("01234567890123456789012345678901").Authenticate(header), Is.EqualTo(expected));

    [Test]
    public void ShortTokenRejected() => Assert.Throws<InvalidOperationException>(() => new IngestAuthenticator("short"));

    [TestCase(8080, "/api/dashboard", "GET", true)]
    [TestCase(8080, "/", "HEAD", true)]
    [TestCase(8080, "/internal/snapshot", "POST", false)]
    [TestCase(8080, "/Internal/snapshot", "GET", false)]
    [TestCase(8081, "/internal/snapshot", "POST", true)]
    [TestCase(8081, "/api/dashboard", "GET", false)]
    [TestCase(8081, "/", "GET", false)]
    [TestCase(9999, "/", "GET", false)]
    public void PortSeparation(int port, string path, string method, bool expected) =>
        Assert.That(PortPolicy.Allows(port, new Microsoft.AspNetCore.Http.PathString(path), method, new()), Is.EqualTo(expected));
}
