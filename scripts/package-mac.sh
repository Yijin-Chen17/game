#!/usr/bin/env bash
# Archive existing exports and verify the macOS executable without the SDK on PATH.
set -euo pipefail
cd "$(dirname "$0")/.."
app="artifacts/mac/Tide1936.app"
codesign --verify --deep --strict "$app"
"$app/Contents/MacOS/潮汐 1936" --headless --quit-after 90 -- --smoke >artifacts/mac-smoke.log
grep -q '^TIDE_M5_SMOKE_OK' artifacts/mac-smoke.log
grep -q '^TIDE_M4_SMOKE_OK' artifacts/mac-smoke.log
grep -q '^TIDE_M3_SMOKE_OK' artifacts/mac-smoke.log
grep -q '^TIDE_M2_SMOKE_OK' artifacts/mac-smoke.log
grep -q '^TIDE_SMOKE_OK' artifacts/mac-smoke.log
grep '^SMOKE ' artifacts/mac-smoke.log | diff -u tests/smoke.expected -
test -s artifacts/windows/Tide1936.exe
test -s artifacts/windows/Tide1936.pck
test -s artifacts/windows/data_Tide1936_windows_x86_64/Tide1936.dll
for dir in artifacts/mac artifacts/windows; do
  cp content/fonts/OFL.txt "$dir/NotoSansSC-OFL.txt"
  cp content/NOTICE.txt "$dir/NOTICE.txt"
  cp content/licenses/Godot-*.txt "$dir/"
  cp .tools/dotnet/LICENSE.txt "$dir/dotnet-LICENSE.txt"
  cp .tools/dotnet/ThirdPartyNotices.txt "$dir/dotnet-THIRD-PARTY-NOTICES.txt"
  mkdir -p "$dir/mods/relief"
  cp content/mods/relief/manifest.json content/mods/relief/routes.json "$dir/mods/relief/"
done
ditto -c -k --keepParent artifacts/mac artifacts/Tide1936-macOS.zip
ditto -c -k --keepParent --norsrc artifacts/windows artifacts/Tide1936-Windows-x64.zip
for archive in artifacts/Tide1936-*.zip; do unzip -tq "$archive"; done
