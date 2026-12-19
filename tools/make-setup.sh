#!/usr/bin/env bash
# Builds dist/J.O.I-Setup.exe from the JOI.App publish output.
# Prereqs (Linux sandbox or Windows):
#   1) dotnet publish src/JOI.App -c Release -r win-x64 --self-contained true
#      (on Linux: restore with --configfile tools/offline/NuGet.offline.config first,
#       then publish --no-restore; see docs/DEVELOPMENT.md)
#   2) this script
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

PUBLISH="$ROOT/src/JOI.App/bin/Release/net10.0-windows/win-x64/publish"
SETUP="$ROOT/installer/Setup"
[ -f "$PUBLISH/JOI.exe" ] || { echo "missing app publish output: $PUBLISH/JOI.exe"; exit 1; }

echo "1/3 zipping app payload…"
python3 - <<'PY'
import zipfile, pathlib, time
src = pathlib.Path("src/JOI.App/bin/Release/net10.0-windows/win-x64/publish")
out = pathlib.Path("installer/Setup/payload.zip")
t0 = time.time()
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
    for p in sorted(src.rglob("*")):
        if p.is_file():
            z.write(p, p.relative_to(src).as_posix())
print(f"   payload.zip: {out.stat().st_size/1048576:.1f} MB ({time.time()-t0:.1f}s)")
PY

echo "2/3 publishing single-file setup…"
if [ -x "$ROOT/.toolchain/sdk10/dotnet" ]; then
  DOTNET="$ROOT/.toolchain/sdk10/dotnet"
  "$DOTNET" restore "$SETUP/JoiSetup.csproj" --configfile tools/offline/NuGet.offline.config -p:RuntimeIdentifier=win-x64
  "$DOTNET" publish "$SETUP/JoiSetup.csproj" -c Release -r win-x64 --self-contained true --no-restore
else
  dotnet publish "$SETUP/JoiSetup.csproj" -c Release -r win-x64 --self-contained true
fi

echo "3/3 copying to dist/"
mkdir -p dist
cp "$SETUP/bin/Release/net10.0-windows/win-x64/publish/JoiSetup.exe" dist/J.O.I-Setup.exe
ls -la dist/J.O.I-Setup.exe
echo "done: dist/J.O.I-Setup.exe"
