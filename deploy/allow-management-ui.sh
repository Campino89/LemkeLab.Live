#!/usr/bin/env bash
# Explicitly run only when Access application is prepared. Never opens ingestion 8086.
set -euo pipefail
[[ $EUID == 0 ]] || { echo "Run with sudo."; exit 1; }
conf=/etc/cloudflared-management/firewall.nft
[[ -f "$conf" ]] || { echo "Management firewall not found."; exit 1; }
tmp=$(mktemp /etc/cloudflared-management/.firewall.XXXXXX)
trap 'rm -f "$tmp"' EXIT
python3 - "$conf" "$tmp" <<'PY'
import sys
from pathlib import Path
source, dest = map(Path, sys.argv[1:])
text = source.read_text()
old = "ip daddr 127.0.0.1 tcp dport { 3001, 19999 } accept"
new = "ip daddr 127.0.0.1 tcp dport { 3001, 19999, 8085 } accept"
if text.count(new) == 1 and text.count(old) == 0:
    dest.write_text(text)
elif text.count(old) == 1 and text.count(new) == 0:
    dest.write_text(text.replace(old, new))
else:
    raise SystemExit("Unexpected firewall layout; no changes made.")
PY
nft -c -f "$tmp"
cp -a "$conf" "$conf.before-lemkelab-live.$(date +%Y%m%d-%H%M%S)"
nft -f "$tmp"
install -m 0600 "$tmp" "$conf"
echo "UI port 8085 allowed for cf-mgmt; collector port 8086 remains blocked."
