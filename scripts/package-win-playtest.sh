#!/usr/bin/env bash
# Build a self-contained Windows x64 playtest executable using the macOS toolchain.
set -euo pipefail
source "$(dirname "$0")/env.sh"
out="$ROOT/artifacts/playtest"
mkdir -p "$out"
[[ -f .tools/templates/windows_release_x86_64.exe ]] || ./scripts/install-mac.sh --templates
./scripts/tide build
notices=game/playtest-notices
mkdir "$notices"
cleanup_playtest_export() {
  rm -f "$notices"/{NOTICE,Godot-COPYRIGHT,Godot-LICENSE,NotoSansSC-OFL,dotnet-LICENSE,dotnet-THIRD-PARTY-NOTICES}.txt
  rmdir "$notices"
  dotnet restore Tide1936.sln -m:1
}
trap cleanup_playtest_export EXIT
cp content/NOTICE.txt content/licenses/Godot-{COPYRIGHT,LICENSE}.txt "$notices/"
cp content/fonts/OFL.txt "$notices/NotoSansSC-OFL.txt"
cp "$DOTNET_ROOT/LICENSE.txt" "$notices/dotnet-LICENSE.txt"
cp "$DOTNET_ROOT/ThirdPartyNotices.txt" "$notices/dotnet-THIRD-PARTY-NOTICES.txt"
"$GODOT" --headless --language en --path game --import
"$GODOT" --headless --language en --path game --export-release "Windows Playtest" "$out/Tide1936.exe"
test -s "$out/Tide1936.exe"
