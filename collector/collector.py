#!/usr/bin/env python3
"""Low-privilege host metrics collector. Standard library only; no Docker socket."""
from __future__ import annotations
import argparse
import datetime as dt
import json
import math
import os
from pathlib import Path
import re
import socket
import sys
import time
import urllib.error
import urllib.request

UTC = dt.timezone.utc
STATES = {0: "down", 1: "up", 2: "pending", 3: "maintenance"}
MAX_BODY = 2 * 1024 * 1024
MAX_MONITORS = 100
MAX_HEARTBEAT_AGE = 600  # Kuma status page may cache data for 5 minutes.


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())


def http_json(url: str, *, data=None, token=None, timeout=5):
    headers = {"Accept": "application/json"}
    if data is not None:
        headers["Content-Type"] = "application/json"
    if token is not None:
        headers["Authorization"] = "Bearer " + token
    req = urllib.request.Request(url, data=data, headers=headers)
    with OPENER.open(req, timeout=timeout) as response:
        payload = response.read(MAX_BODY + 1)
        if len(payload) > MAX_BODY:
            raise ValueError("response too large")
        return json.loads(payload) if payload else None


def number(value, lower, upper):
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        return None
    if not math.isfinite(value) or not lower <= value <= upper:
        return None
    return value


def cpu_counters(text):
    fields = text.splitlines()[0].split()
    if fields[0] != "cpu" or len(fields) < 5:
        raise ValueError("invalid proc stat")
    values = [int(x) for x in fields[1:9]]
    if any(v < 0 for v in values):
        raise ValueError("negative counter")
    # guest and guest_nice are already included in user/nice; don't count twice.
    return sum(values), values[3] + (values[4] if len(values) > 4 else 0)


def cpu_percent(a, b):
    total = b[0] - a[0]
    idle = b[1] - a[1]
    if total <= 0 or idle < 0 or idle > total:
        return None
    return round(100 * (total - idle) / total, 2)


def memory_bytes(text):
    values = {}
    for line in text.splitlines():
        match = re.fullmatch(r"(MemTotal|MemAvailable):\s+(\d+)\s+kB", line.strip())
        if match:
            values[match.group(1)] = int(match.group(2)) * 1024
    total, avail = values.get("MemTotal"), values.get("MemAvailable")
    if total is None or avail is None or total <= 0 or not 0 <= avail <= total:
        return None, None
    return total - avail, total


def temperature():
    base = Path("/sys/class/thermal")
    for path in sorted(base.glob("thermal_zone*")):
        try:
            kind = (path / "type").read_text().strip().lower()
            if "cpu" in kind or kind in ("soc", "bcm2835_thermal"):
                value = float((path / "temp").read_text().strip()) / 1000
                result = number(value, -50, 150)
                if result is not None:
                    return result
        except (OSError, ValueError):
            pass
    return None


def system_metrics():
    cpu = used = total = disk_used = disk_total = uptime = None
    try:
        a = cpu_counters(Path("/proc/stat").read_text())
        time.sleep(1)
        cpu = cpu_percent(a, cpu_counters(Path("/proc/stat").read_text()))
    except (OSError, ValueError, IndexError):
        pass
    try:
        used, total = memory_bytes(Path("/proc/meminfo").read_text())
    except (OSError, ValueError):
        pass
    try:
        stat = os.statvfs("/")
        if 0 <= stat.f_bfree <= stat.f_blocks and stat.f_blocks > 0:
            disk_total = stat.f_blocks * stat.f_frsize
            disk_used = (stat.f_blocks - stat.f_bfree) * stat.f_frsize
    except OSError:
        pass
    try:
        uptime = int(float(Path("/proc/uptime").read_text().split()[0]))
        if uptime < 0:
            uptime = None
    except (OSError, ValueError, IndexError, OverflowError):
        pass
    return {"hostname": socket.gethostname()[:128], "cpuPercent": cpu,
            "memoryUsedBytes": used, "memoryTotalBytes": total,
            "temperatureCelsius": temperature(), "diskUsedBytes": disk_used,
            "diskTotalBytes": disk_total, "uptimeSeconds": uptime}


def parse_time(value):
    if not isinstance(value, str):
        return None
    try:
        result = dt.datetime.fromisoformat(value.replace("Z", "+00:00"))
        # Uptime Kuma heartbeat timestamps without timezone are UTC.
        return result.replace(tzinfo=UTC) if result.tzinfo is None else result.astimezone(UTC)
    except (ValueError, OverflowError):
        return None


def parse_kuma(page, heartbeat, now):
    if not isinstance(page, dict) or not isinstance(heartbeat, dict):
        raise ValueError("invalid Kuma response")
    groups = page.get("publicGroupList")
    beats, uptimes = heartbeat.get("heartbeatList"), heartbeat.get("uptimeList", {})
    if not isinstance(groups, list) or not isinstance(beats, dict) or not isinstance(uptimes, dict):
        raise ValueError("Kuma response shape changed")
    result, seen = [], set()
    for group in groups:
        if not isinstance(group, dict) or not isinstance(group.get("monitorList"), list):
            raise ValueError("Kuma monitor group shape changed")
        for monitor in group["monitorList"]:
            if not isinstance(monitor, dict) or not isinstance(monitor.get("id"), (int, str)):
                continue
            mid = str(monitor["id"])
            name = monitor.get("name")
            if mid in seen or not mid or len(mid) > 64 or not isinstance(name, str) or not name.strip():
                continue
            seen.add(mid)
            samples = beats.get(mid, [])
            candidates = []
            if isinstance(samples, list):
                for s in samples:
                    if isinstance(s, dict):
                        timestamp = parse_time(s.get("time"))
                        if timestamp is not None and timestamp <= now + dt.timedelta(seconds=30):
                            candidates.append((timestamp, s))
            timestamp, latest = max(candidates, key=lambda x: x[0]) if candidates else (None, {})
            state = "unknown"
            if timestamp is not None and (now - timestamp).total_seconds() <= MAX_HEARTBEAT_AGE:
                code = latest.get("status")
                if isinstance(code, int) and not isinstance(code, bool):
                    state = STATES.get(code, "unknown")
            ping = number(latest.get("ping"), 0, 3_600_000)
            ratio = number(uptimes.get(mid + "_24"), 0, 1)
            result.append({"id": mid, "name": name[:160], "state": state,
                           "pingMs": ping, "uptime24Percent": round(ratio * 100, 2) if ratio is not None else None,
                           "checkedAt": timestamp.isoformat() if timestamp else None})
            if len(result) >= MAX_MONITORS:
                return result
    return result


def kuma_metrics(slug):
    if not re.fullmatch(r"[a-z0-9][a-z0-9.-]{0,62}", slug):
        raise ValueError("invalid status page slug")
    base = "http://127.0.0.1:3001/api/status-page/"
    page = http_json(base + slug)
    heartbeat = http_json(base + "heartbeat/" + slug)
    return parse_kuma(page, heartbeat, dt.datetime.now(UTC))


def snapshot(slug):
    system = system_metrics()
    try:
        monitors = kuma_metrics(slug)
        available = True
    except (OSError, ValueError, TypeError, KeyError) as exc:
        # Do not log request data, credentials, or service internals.
        print("Kuma status source unavailable:", type(exc).__name__, file=sys.stderr)
        monitors, available = [], False
    return {"capturedAt": dt.datetime.now(UTC).isoformat(), "system": system,
            "monitorSourceAvailable": available, "monitors": monitors}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--slug", default="homelab-live")
    parser.add_argument("--once", action="store_true", help="collect once and send (default)")
    parser.add_argument("--dry-run", action="store_true", help="print metrics without token or send")
    args = parser.parse_args()
    payload = snapshot(args.slug)
    if args.dry_run:
        print(json.dumps(payload, indent=2, ensure_ascii=False))
        return 0
    try:
        credentials = Path(os.environ["CREDENTIALS_DIRECTORY"]) / "ingest.token"
        token = credentials.read_text().strip()
        if not re.fullmatch(r"[A-Za-z0-9_-]{32,128}", token):
            raise ValueError("invalid token")
        data = json.dumps(payload, allow_nan=False, separators=(",", ":")).encode()
        http_json("http://127.0.0.1:8086/internal/snapshot", data=data, token=token)
        print(f"Snapshot sent; Kuma source={payload['monitorSourceAvailable']}; monitors={len(payload['monitors'])}")
        return 0
    except (OSError, KeyError, ValueError, TypeError) as exc:
        print("Snapshot delivery failed:", type(exc).__name__, file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
