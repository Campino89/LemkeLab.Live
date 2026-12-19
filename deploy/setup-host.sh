#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
if [[ $EUID != 0 ]]; then echo "Run with sudo."; exit 1; fi
# Use an existing dedicated token on reruns. Never print it.
install -d -m 0700 /etc/lemkelab-live
if [[ ! -s /etc/lemkelab-live/ingest.token ]]; then
    umask 077
    python3 -c 'import secrets; print(secrets.token_hex(32))' > /etc/lemkelab-live/ingest.token
fi
chown root:1654 /etc/lemkelab-live/ingest.token
chmod 0440 /etc/lemkelab-live/ingest.token
if ! id lemkelab-collector >/dev/null 2>&1; then
    useradd --system --no-create-home --shell /usr/sbin/nologin lemkelab-collector
fi
install -d -m 0755 /opt/lemkelab-live
install -m 0644 ../collector/collector.py /opt/lemkelab-live/collector.py
# The new table is separate from all existing rules.
nft -c -f live-guard.nft
install -m 0600 live-guard.nft /etc/lemkelab-live/live-guard.nft
install -m 0644 lemkelab-live-guard.service /etc/systemd/system/
install -m 0644 dashboard-collector.service /etc/systemd/system/
install -m 0644 dashboard-collector.timer /etc/systemd/system/
systemctl daemon-reload
systemctl enable --now lemkelab-live-guard.service
systemctl restart lemkelab-live-guard.service
echo "Host setup complete; start Docker Compose before enabling the collector timer."
