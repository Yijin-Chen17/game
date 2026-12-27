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
        & $GodotHeadless --headless --path game --quit-after 400 -- --audit-ui
        if ($LASTEXITCODE -ne 0) { throw "Godot UI audit failed ($LASTEXITCODE)" }
    }
    "smoke" {
        Invoke-Build
        & $GodotHeadless --headless --path game --quit-after 60 -- --smoke
        if ($LASTEXITCODE -ne 0) { throw "Godot smoke failed ($LASTEXITCODE)" }
    }
    { $_ -in @(
        "capture","capture-m2","capture-m3","capture-telegram","capture-epilogue",
        "capture-council","capture-inbox","capture-cabinet","capture-saves","capture-mods",
        "capture-diplomacy","capture-military","capture-governance","capture-vision",
        "capture-opening","capture-worldmap","capture-deployment","capture-mainmenu","capture-tutorial",
        "capture-theater","capture-grand","capture-grand-crisis","capture-grand-epilogue","capture-playtest","capture-prologue","capture-cabinet-lore"
    ) } {
        Invoke-Build
        $flag = "--$Task"
        & $GodotHeadless --path game --quit-after 180 -- $flag
        if ($LASTEXITCODE -ne 0) { throw "Godot $Task failed ($LASTEXITCODE)" }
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

        $smokeLog = Join-Path $ArtifactsDir "smoke.log"
        $smokeOut = & $GodotHeadless --headless --path game --quit-after 60 -- --smoke 2>&1
        $smokeOut | Tee-Object -FilePath $smokeLog
        if ($LASTEXITCODE -ne 0) { throw "Godot smoke exited with $LASTEXITCODE" }

        $markers = @(
            "TIDE_S8_SMOKE_OK","TIDE_S7C_SMOKE_OK","TIDE_S7B_SMOKE_OK","TIDE_S7A_SMOKE_OK",
            "TIDE_S6D_SMOKE_OK","TIDE_S6C_SMOKE_OK","TIDE_S6B_SMOKE_OK","TIDE_S6A_SMOKE_OK",
            "TIDE_M5_SMOKE_OK","TIDE_M4_SMOKE_OK","TIDE_M3_SMOKE_OK","TIDE_M2_SMOKE_OK","TIDE_SMOKE_OK"
        )
        $lines = Get-Content -Path $smokeLog
        foreach ($m in $markers) {
            if (-not ($lines -match "^$m")) { throw "Missing smoke marker: $m" }
        }
        $actualSmoke = ($lines | Where-Object { $_ -match "^SMOKE " }) -join "`n"
        $expectedSmoke = ((Get-Content -Path (Join-Path $Root "tests/smoke.expected")) | Where-Object { $_.Trim() -ne "" }) -join "`n"
        if ($actualSmoke.Trim() -ne $expectedSmoke.Trim()) {
            Write-Host "EXPECTED:`n$expectedSmoke"
            Write-Host "ACTUAL:`n$actualSmoke"
            throw "SMOKE output mismatch against tests/smoke.expected"
        }
        Write-Host "[ALL PASS] Build + InProc xUnit + Headless + Godot Smoke + smoke.expected verified!"
    }
    default {
        throw "Unknown task: $Task"
    }
}
