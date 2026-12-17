#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."
version=2.1.6
archive=$(mktemp)
trap 'rm -f "$archive"' EXIT

curl --fail --silent --show-error --location --retry 2 \
  "https://github.com/FemboyKZ/mm-cs2menus/releases/download/${version}/cs2menus-css-bridge-${version}.zip" \
  --output "$archive"
echo "95c4c4672732efba95c8a2264ab1c28eacd1a7e998eec6ee01642f42e6bb3393  $archive" | sha256sum --check --status

python3 - "$archive" <<'PY'
from pathlib import Path
from sys import argv
from zipfile import ZipFile

name = "CounterStrikeSharp.Cs2Menus.dll"
destination = Path(".references", name)
destination.parent.mkdir(exist_ok=True)
with ZipFile(argv[1]) as archive:
    destination.write_bytes(archive.read(f"addons/counterstrikesharp/shared/CounterStrikeSharp.Cs2Menus/{name}"))
PY
