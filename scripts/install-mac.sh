#!/usr/bin/env bash
# Local Apple Silicon toolchain. Never execute or extract an unverified download.
set -euo pipefail
cd "$(dirname "$0")/.."
[[ "$(uname -sm)" == "Darwin arm64" ]] || { echo "Requires Apple Silicon macOS."; exit 1; }
mkdir -p .tools/downloads .tools/dotnet
cd .tools
fetch() {
  local url="$1" file="$2" algorithm="$3" expected="$4"
  if [[ ! -f "$file" ]] || ! printf '%s  %s\n' "$expected" "$file" | shasum -a "$algorithm" -c -; then
    curl -fLsS --retry 3 "$url" -o "$file.part"
    printf '%s  %s\n' "$expected" "$file.part" | shasum -a "$algorithm" -c -
    mv "$file.part" "$file"
  fi
}
base=https://github.com/godotengine/godot/releases/download/4.8-stable/Godot_v4.8-stable_mono
if [[ ! -x dotnet/dotnet ]]; then
  fetch https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-osx-arm64.tar.gz downloads/dotnet.tar.gz 512 4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543
  tar -xzf downloads/dotnet.tar.gz -C dotnet
fi
if [[ ! -x Godot_mono.app/Contents/MacOS/Godot ]]; then
  fetch "${base}_macos.arm64.zip" downloads/godot.zip 256 71418f020fb7e90fdf87c8ff5c2dc9c260b650bde52fada4ba55d191cb9e6f22
  ditto -x -k downloads/godot.zip .
fi
if [[ "${1:-}" = "--templates" ]]; then
  fetch "${base}_export_templates.tpz" downloads/templates.tpz 256 f2c760514f465d963bd50a213e3f13c8eac1dd225cd2ed1985f854e80ff79cfd
  mkdir -p templates
  unzip -jo downloads/templates.tpz 'templates/macos.zip' 'templates/windows_*x86_64*' -d templates
fi
cd ..
source scripts/env.sh
dotnet --version
"$GODOT" --version
