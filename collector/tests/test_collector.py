import datetime as dt
import sys
from pathlib import Path
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import collector as c

NOW = dt.datetime(2026, 12, 19, 20, 0, tzinfo=dt.timezone.utc)


def page():
    return {"publicGroupList": [{"monitorList": [{"id": 1, "name": "Public"}, {"id": 2, "name": "Private"}]}]}


def beat(status=1, stamp=NOW):
    return {"heartbeatList": {"1": [{"status": status, "ping": 144, "time": stamp.isoformat()}]}, "uptimeList": {"1_24": 0.995}}


class CollectorTests(unittest.TestCase):
    def test_cpu_ignores_guest(self):
        self.assertEqual(c.cpu_counters("cpu  10 5 5 80 0 0 0 0 99 77"), (100, 80))

    def test_cpu_delta(self):
        self.assertEqual(c.cpu_percent((100, 80), (200, 150)), 30)

    def test_cpu_reset_and_idle_invalid(self):
        self.assertIsNone(c.cpu_percent((100, 80), (99, 80)))
        self.assertIsNone(c.cpu_percent((100, 80), (200, 300)))

    def test_cpu_bad_line(self):
        with self.assertRaises(ValueError):
            c.cpu_counters("cpu0 1 2 3 4")

    def test_memory_available_not_free(self):
        self.assertEqual(c.memory_bytes("MemTotal: 1000 kB\nMemFree: 1 kB\nMemAvailable: 600 kB"), (409600, 1024000))

    def test_memory_invalid(self):
        for text in ["MemTotal: 100 kB", "MemTotal: 100 kB\nMemAvailable: 101 kB"]:
            self.assertEqual(c.memory_bytes(text), (None, None))

    def test_status_fields(self):
        monitors = c.parse_kuma(page(), beat(), NOW)
        self.assertEqual(monitors[0]["state"], "up")
        self.assertEqual(monitors[0]["pingMs"], 144)
        self.assertEqual(monitors[0]["uptime24Percent"], 99.5)
        self.assertEqual(monitors[1]["state"], "unknown")

    def test_all_status_codes(self):
        for status, expected in [(0, "down"), (1, "up"), (2, "pending"), (3, "maintenance"), (7, "unknown")]:
            with self.subTest(status=status):
                self.assertEqual(c.parse_kuma(page(), beat(status), NOW)[0]["state"], expected)

    def test_old_heartbeat_unknown(self):
        self.assertEqual(c.parse_kuma(page(), beat(1, NOW-dt.timedelta(seconds=601)), NOW)[0]["state"], "unknown")

    def test_future_heartbeat_unknown(self):
        self.assertEqual(c.parse_kuma(page(), beat(1, NOW+dt.timedelta(minutes=1)), NOW)[0]["state"], "unknown")

    def test_out_of_order_samples(self):
        payload = beat(0)
        payload["heartbeatList"]["1"].append({"status": 1, "time": (NOW-dt.timedelta(seconds=30)).isoformat()})
        self.assertEqual(c.parse_kuma(page(), payload, NOW)[0]["state"], "down")

    def test_naive_timestamp_utc(self):
        self.assertEqual(c.parse_time("2026-12-19 20:00:00"), NOW)

    def test_invalid_shape(self):
        with self.assertRaises(ValueError):
            c.parse_kuma({}, {}, NOW)

    def test_duplicate_monitor(self):
        p = page()
        p["publicGroupList"].append(p["publicGroupList"][0])
        self.assertEqual(len(c.parse_kuma(p, beat(), NOW)), 2)

    def test_monitor_limit(self):
        p = {"publicGroupList": [{"monitorList": [{"id": i, "name": str(i)} for i in range(150)]}]}
        self.assertEqual(len(c.parse_kuma(p, beat(), NOW)), 100)

    def test_bad_numeric(self):
        for value in [True, float("nan"), -1, "33"]:
            self.assertIsNone(c.number(value, 0, 100))

    def test_failed_source_is_explicit(self):
        with patch.object(c, "system_metrics", return_value={"hostname": "test"}), patch.object(c, "kuma_metrics", side_effect=ValueError):
            result = c.snapshot("test")
        self.assertFalse(result["monitorSourceAvailable"])
        self.assertEqual(result["monitors"], [])

    def test_slug_rejects_url(self):
        with self.assertRaises(ValueError):
            c.kuma_metrics("http://wrong")


if __name__ == "__main__":
    unittest.main()
