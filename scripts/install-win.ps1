# Local Windows x64 toolchain installer for Tide 1936.
# Installs .NET SDK 10.0.405 and Godot 4.8-stable Mono into project-local .tools/ without touching system PATH.
$ErrorActionPreference = "Stop"

$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ToolsDir = Join-Path $Root ".tools"
$Downloads = Join-Path $ToolsDir "downloads"
$DotnetDir = Join-Path $ToolsDir "dotnet"
$GodotDir = Join-Path $ToolsDir "godot"

New-Item -ItemType Directory -Force -Path $Downloads, $DotnetDir, $GodotDir | Out-Null

[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Fetch-File {
    param(
        [string]$Url,
        [string]$OutFile
    )
    if (Test-Path $OutFile) {
        $len = (Get-Item $OutFile).Length
        if ($len -gt 10000000) {
            Write-Host "[skip] Already downloaded: $OutFile ($([Math]::Round($len/1MB, 1)) MB)"
            return
        }
        Remove-Item -Force $OutFile
    }
    $part = "$OutFile.part"
    if (Test-Path $part) { Remove-Item -Force $part }
    Write-Host "[download] $Url"
    $curl = Get-Command curl.exe -ErrorAction SilentlyContinue
    if ($curl) {
        & curl.exe -fL --retry 3 -C - -o $part $Url
        if ($LASTEXITCODE -ne 0) { throw "curl failed downloading $Url (exit $LASTEXITCODE)" }
    } else {
        $ProgressPreference = "SilentlyContinue"
        Invoke-WebRequest -Uri $Url -OutFile $part -UseBasicParsing
    }
    Move-Item -Force $part $OutFile
    Write-Host "[done] $OutFile ($([Math]::Round((Get-Item $OutFile).Length/1MB, 1)) MB)"
}

$DotnetExe = Join-Path $DotnetDir "dotnet.exe"
if (-not (Test-Path $DotnetExe)) {
    $dotnetZip = Join-Path $Downloads "dotnet-sdk-10.0.405-win-x64.zip"
    Fetch-File -Url "https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.405/dotnet-sdk-10.0.405-win-x64.zip" -OutFile $dotnetZip
    Write-Host "[extract] Extracting .NET SDK 10.0.405 to $DotnetDir ..."
    Expand-Archive -Path $dotnetZip -DestinationPath $DotnetDir -Force
}

$GodotExe = Get-ChildItem -Path $GodotDir -Recurse -Filter "Godot_v4.8-stable_mono_win64.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $GodotExe) {
    $godotZip = Join-Path $Downloads "Godot_v4.8-stable_mono_win64.zip"
    Fetch-File -Url "https://github.com/godotengine/godot/releases/download/4.8-stable/Godot_v4.8-stable_mono_win64.zip" -OutFile $godotZip
    Write-Host "[extract] Extracting Godot 4.8-stable Mono to $GodotDir ..."
    Expand-Archive -Path $godotZip -DestinationPath $GodotDir -Force
    $GodotExe = Get-ChildItem -Path $GodotDir -Recurse -Filter "Godot_v4.8-stable_mono_win64.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
}

if (-not (Test-Path $DotnetExe)) { throw "Missing dotnet.exe after extract." }
if (-not $GodotExe) { throw "Missing Godot executable after extract." }

$nupkgs = Get-ChildItem -Path $GodotDir -Recurse -Directory -Filter "nupkgs" -ErrorAction SilentlyContinue | Select-Object -First 1
Write-Host "DOTNET_EXE=$DotnetExe"
Write-Host "GODOT_EXE=$($GodotExe.FullName)"
if ($nupkgs) { Write-Host "GODOT_NUPKGS=$($nupkgs.FullName)" }

$env:DOTNET_ROOT = $DotnetDir
$env:DOTNET_CLI_HOME = Join-Path $ToolsDir "home"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME | Out-Null

& $DotnetExe --version
& $GodotExe.FullName --version
