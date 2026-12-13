#!/usr/bin/env bash
set -euo pipefail

HOST="${1:-127.0.0.1}"
PORT="${2:-5000}"
MODE="${3:-all}"        # "all" or "server-only"
ROOT="$(cd "$(dirname "$0")/.." && pwd)"

dotnet build "$ROOT/PacketLand.slnx" -c Release --nologo -v quiet

run() { dotnet run --no-build -c Release --project "$ROOT/src/$1" -- "${@:2}"; }

if [[ "$MODE" == "server-only" ]]; then
  run PacketLand.Server --port "$PORT" --bind "$HOST"
  exit 0
fi

run PacketLand.Server --port "$PORT" --bind "$HOST" &
SERVER_PID=$!
run PacketLand.Client --host "$HOST" --port "$PORT" --roles Client,Router,Firewall,Dns &
CLIENT_PID=$!
trap 'kill $SERVER_PID $CLIENT_PID 2>/dev/null || true' EXIT

# The attacker terminal runs in this window, in the foreground.
run PacketLand.AttackerCli --host "$HOST" --port "$PORT"