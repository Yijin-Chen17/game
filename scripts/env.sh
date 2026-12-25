# Source from bash. Keep the SDK, user data and build caches specific to this project.
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export DOTNET_ROOT="$ROOT/.tools/dotnet"
export DOTNET_CLI_HOME="$ROOT/.tools/home"
export NUGET_PACKAGES="$ROOT/.tools/packages"
export DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export GODOT="$ROOT/.tools/Godot_mono.app/Contents/MacOS/Godot"
export PATH="$DOTNET_ROOT:$(dirname "$GODOT"):$PATH"
mkdir -p "$DOTNET_CLI_HOME" "$ROOT/artifacts"
cd "$ROOT"
export HOME="$DOTNET_CLI_HOME"
export NUGET_HTTP_CACHE_PATH="$ROOT/.tools/http-cache"
export NUGET_PLUGINS_CACHE_PATH="$ROOT/.tools/plugins-cache"
