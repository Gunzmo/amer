#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OUT_DIR="${1:-$(dirname "$SCRIPT_DIR")}"

dotnet publish "$SCRIPT_DIR/AmerLauncher.csproj" \
  -c Release \
  -r linux-x64 \
  --self-contained false \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=none \
  -p:DebugSymbols=false \
  -o "$OUT_DIR"

echo "Built AMER Launcher (Avalonia) -> $OUT_DIR/AmerLauncher"
