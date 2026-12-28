# Windows PowerShell task runner mirroring scripts/tide for Tide 1936.
param(
    [Parameter(Position = 0)]
    [string]$Task = "run",
    [Parameter(Position = 1, ValueFromRemainingArguments = $true)]
    [string[]]$Rest = @()
)

$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$ToolsDir = Join-Path $Root ".tools"
$DotnetDir = Join-Path $ToolsDir "dotnet"
$DotnetExe = Join-Path $DotnetDir "dotnet.exe"
$GodotDir = Join-Path $ToolsDir "godot"

$GodotConsole = Get-ChildItem -Path $GodotDir -Recurse -Filter "Godot_v4.8-stable_mono_win64_console.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
$GodotGui = Get-ChildItem -Path $GodotDir -Recurse -Filter "Godot_v4.8-stable_mono_win64.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not (Test-Path $DotnetExe) -or -not $GodotGui) {
    throw "请先运行 scripts/install-win.ps1 安装本地 .NET 10.0.405 与 Godot 4.8-stable Mono 工具链。"
}
$GodotHeadless = if ($GodotConsole) { $GodotConsole.FullName } else { $GodotGui.FullName }
$GodotExe = $GodotGui.FullName

$env:DOTNET_ROOT = $DotnetDir
$env:DOTNET_CLI_HOME = Join-Path $ToolsDir "home"
$env:APPDATA = Join-Path $ToolsDir "appdata"
$env:LOCALAPPDATA = Join-Path $ToolsDir "localappdata"
$env:NUGET_PACKAGES = Join-Path $ToolsDir "packages"
$env:NUGET_HTTP_CACHE_PATH = Join-Path $ToolsDir "http-cache"
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $ToolsDir "plugins-cache"
$env:DOTNET_NOLOGO = "1"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = "false"
$env:HOME = $env:DOTNET_CLI_HOME
$env:PATH = "$DotnetDir;$(Split-Path $GodotExe -Parent);$env:PATH"

$ArtifactsDir = Join-Path $Root "artifacts"
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME, $env:APPDATA, $env:LOCALAPPDATA, $env:NUGET_PACKAGES, $ArtifactsDir | Out-Null
Set-Location $Root

$WinNugetConfig = Join-Path $ToolsDir "NuGet.win.config"
$WinNupkgs = (Join-Path $GodotDir "Godot_v4.8-stable_mono_win64\GodotSharp\Tools\nupkgs")
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="GodotLocalWin" value="$WinNupkgs" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@ | Set-Content -Path $WinNugetConfig -Encoding UTF8

function Invoke-Restore {
    & $DotnetExe restore Tide1936.sln --configfile $WinNugetConfig -p:NuGetLockFilePath=obj/packages.win.lock.json -m:1 --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed ($LASTEXITCODE)" }
}

function Invoke-Build {
    & $DotnetExe build Tide1936.sln --no-restore -m:1 -p:UseSharedCompilation=false --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }
}

$CaptureTasks = Get-Content -LiteralPath (Join-Path $PSScriptRoot "capture-tasks.txt")
function Invoke-CheckedClient {
    param([string[]]$ClientArguments, [string]$Marker)
    $clientOutput = & $GodotHeadless @ClientArguments 2>&1
    $result = $LASTEXITCODE
    $clientOutput | Write-Output
    $lines = @($clientOutput | ForEach-Object { "$_" })
    $prefix = if ($Task -eq "audit-ui") { '^AUDIT_SUMMARY' } else { '^TIDE_CAPTURE' }
    if ($result -ne 0 -or @($lines -cmatch $prefix).Count -ne 1 -or
        @($lines -cmatch $Marker).Count -ne 1 -or ($lines -match '^(ERROR:|SCRIPT ERROR:)')) {
        throw "Godot $Task failed or missing completion marker ($result)"
    }
    if ($Task -eq "audit-ui") {
        $expected = Get-Content -LiteralPath (Join-Path $Root "tests/ui-markers.expected")
        $observed = @($lines -cmatch '^AUDIT_[A-Z0-9_]+_OK( |$)' | ForEach-Object { ($_ -split ' ')[0] })
        $events = @($lines -cmatch '^AUDIT_([A-Z0-9_]+_OK( |$)|SUMMARY )')
        if (-not $expected -or ($observed -join "`n") -cne ($expected -join "`n") -or $events[-1] -cnotmatch $Marker) {
            throw "Incomplete or mismatched UI interaction markers"
        }
    }
}

function Invoke-CheckedSmoke {
    param([switch]$SaveLog)
    $outputLines = & $GodotHeadless --headless --path game --quit-after 60 -- --smoke 2>&1
    $exitCode = $LASTEXITCODE
    if ($SaveLog) {
        $outputLines | Tee-Object -FilePath (Join-Path $ArtifactsDir "smoke.log")
    } else {
        $outputLines | Write-Output
    }
    $lines = @($outputLines | ForEach-Object { "$_" })
    if ($exitCode -ne 0 -or ($lines -match '^(ERROR:|SCRIPT ERROR:)')) {
        throw "Godot smoke failed ($exitCode)"
    }
    $routes = Get-Content -LiteralPath (Join-Path $Root "tests/smoke.expected")
    $markers = Get-Content -LiteralPath (Join-Path $Root "tests/smoke-markers.expected")
    if (-not $routes -or -not $markers -or
        (($lines -cmatch '^SMOKE ') -join "`n") -cne ($routes -join "`n") -or
        (($lines -cmatch '^TIDE_.*SMOKE') -join "`n") -cne ($markers -join "`n")) {
        throw "Incomplete or mismatched smoke routes and markers"
    }
}

switch ($Task) {
    "restore" {
        Invoke-Restore
    }
    "build" {
        Invoke-Build
    }
    "run" {
        Invoke-Build
        & $GodotExe --path game @Rest
    }
    "editor" {
        Invoke-Build
        & $GodotExe --editor --language en --path game
    }
    "audit-ui" {
        Invoke-Build
        Invoke-CheckedClient -ClientArguments @("--headless","--path","game","--quit-after","1200","--","--audit-ui") -Marker '^AUDIT_SUMMARY checked=[1-9][0-9]* blocked=0 tiny=0 overlaps=0$'
    }
    "smoke" {
        Invoke-Build
        Invoke-CheckedSmoke
    }
    "captures" {
        $CaptureTasks
    }
    { $_ -in $CaptureTasks } {
        Invoke-Build
        $flag = "--" + $Task.ToLowerInvariant()
        $fileName = "prototype" + $Task.ToLowerInvariant().Substring(7) + ".png"
        $marker = '^TIDE_CAPTURE ' + [regex]::Escape($fileName) + ' Ok$'
        Invoke-CheckedClient -ClientArguments @("--path","game","--quit-after","350","--",$flag) -Marker $marker
    }
    "sim" {
        & $DotnetExe build src/Tide.Headless -m:1 -p:UseSharedCompilation=false --nologo
        if ($LASTEXITCODE -ne 0) { throw "Headless build failed" }
        & $DotnetExe run --project src/Tide.Headless --no-build -- @Rest
        if ($LASTEXITCODE -ne 0) { throw "sim failed" }
    }
    "packcheck" {
        & $DotnetExe build src/Tide.Headless -m:1 -p:UseSharedCompilation=false --nologo
        if ($LASTEXITCODE -ne 0) { throw "Headless build failed" }
        & $DotnetExe run --project src/Tide.Headless --no-build -- packcheck @Rest
        if ($LASTEXITCODE -ne 0) { throw "packcheck failed" }
    }
    "bench" {
        & $DotnetExe build src/Tide.Headless -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo
        if ($LASTEXITCODE -ne 0) { throw "Headless Release build failed" }
        $benchArgs = if ($Rest.Count -gt 0) { $Rest } else { @("--out", "artifacts/perf-report.md") }
        & $DotnetExe run --project src/Tide.Headless -c Release --no-build --no-restore -- bench @benchArgs
        if ($LASTEXITCODE -ne 0) { throw "bench failed" }
    }
    "balance" {
        & $DotnetExe build src/Tide.Headless --no-restore -m:1 -p:UseSharedCompilation=false --nologo
        if ($LASTEXITCODE -ne 0) { throw "Headless build failed" }
        $balArgs = if ($Rest.Count -gt 0) { $Rest } else { @("--out", "artifacts/balance-report.md") }
        & $DotnetExe run --project src/Tide.Headless --no-build --no-restore -- balance @balArgs
        if ($LASTEXITCODE -ne 0) { throw "balance failed" }
    }
    "vstest" {
        Invoke-Build
        & $DotnetExe test tests/Tide.Tests --no-build -m:1 --logger "console;verbosity=minimal"
        if ($LASTEXITCODE -ne 0) { throw "xUnit vstest failed ($LASTEXITCODE)" }
    }
    "test" {
        Invoke-Build
        $runnerProj = Join-Path $Root "tools/Tide.TestRunner/Tide.TestRunner.csproj"
        & $DotnetExe restore $runnerProj --configfile $WinNugetConfig -p:NuGetLockFilePath=obj/packages.win.lock.json -m:1 --nologo
        if ($LASTEXITCODE -ne 0) { throw "TestRunner restore failed ($LASTEXITCODE)" }
        & $DotnetExe build $runnerProj --no-restore -m:1 -p:UseSharedCompilation=false --nologo
        if ($LASTEXITCODE -ne 0) { throw "TestRunner build failed ($LASTEXITCODE)" }
        & $DotnetExe run --project $runnerProj --no-build --no-restore
        if ($LASTEXITCODE -ne 0) { throw "xUnit tests failed ($LASTEXITCODE)" }

        & $DotnetExe run --project src/Tide.Headless --no-build --no-restore -- --out artifacts/ledger
        if ($LASTEXITCODE -ne 0) { throw "Headless simulation failed ($LASTEXITCODE)" }

        Invoke-CheckedSmoke -SaveLog
        Write-Host "[ALL PASS] Build + InProc xUnit + Headless + Godot Smoke + smoke.expected verified!"
    }
    default {
        throw "Unknown task: $Task"
    }
}
