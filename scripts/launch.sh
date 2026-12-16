#!/usr/bin/env bash
# One PC, everything:          scripts/launch.sh
# Host PC for a LAN game:      scripts/launch.sh --lan --roles Client,Router --no-attacker
# Guest PC with two windows:   scripts/launch.sh --join 192.168.1.20 --roles Firewall,Dns --no-attacker
# Guest PC, attacker only:     scripts/launch.sh --join 192.168.1.20 --roles ""
set -euo pipefail

PORT=5000
JOIN=""
LAN=0
ROLES="Client,Router,Firewall,Dns"
ATTACKER=1
SERVER_ONLY=0
SERVER_EXTRA=()

while [[ $# -gt 0 ]]; do
  case "$1" in
    --port)         PORT="$2"; shift 2 ;;
    --join)         JOIN="$2"; shift 2 ;;
    --lan)          LAN=1; shift ;;
    --roles)        ROLES="$2"; shift 2 ;;
    --no-attacker)  ATTACKER=0; shift ;;
    --server-only)  SERVER_ONLY=1; shift ;;
    --no-autostart) SERVER_EXTRA+=(--no-autostart); shift ;;
    *) echo "Unknown option: $1" >&2; exit 1 ;;
  esac
done

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
dotnet build "$ROOT/PacketLand.slnx" -c Release --nologo -v quiet

run() { dotnet run --no-build -c Release --project "$ROOT/src/$1" -- "${@:2}"; }

HOST="${JOIN:-127.0.0.1}"
PIDS=()
cleanup() {
  for pid in ${PIDS[@]+"${PIDS[@]}"}; do kill "$pid" 2>/dev/null || true; done
}
trap cleanup EXIT

if [[ -z "$JOIN" ]]; then
  BIND="127.0.0.1"
  if [[ $LAN -eq 1 ]]; then BIND="0.0.0.0"; fi

  if [[ $SERVER_ONLY -eq 1 ]]; then
    run PacketLand.Server --port "$PORT" --bind "$BIND" ${SERVER_EXTRA[@]+"${SERVER_EXTRA[@]}"}
    exit 0
  fi

  run PacketLand.Server --port "$PORT" --bind "$BIND" ${SERVER_EXTRA[@]+"${SERVER_EXTRA[@]}"} &
  PIDS+=($!)
fi

if [[ -n "$ROLES" ]]; then
  run PacketLand.Client --host "$HOST" --port "$PORT" --roles "$ROLES" &
  PIDS+=($!)
fi

if [[ $ATTACKER -eq 1 ]]; then
  # The attacker terminal needs this terminal, so it runs in the foreground.
  run PacketLand.AttackerCli --host "$HOST" --port "$PORT"
else
  wait
fi