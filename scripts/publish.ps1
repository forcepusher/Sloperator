<#
.SYNOPSIS
  Builds the portable Sloperator: no installer, nothing written outside its own folder.

.DESCRIPTION
  Default: one Sloperator.exe, trimmed to the parts of .NET and the libraries Sloperator uses and
  compressed (about 24 MB). The native libraries (Skia, HarfBuzz) are embedded,
  packed with Brotli by pack-runtime.cs, and unpacked into SloperatorData/runtime next to the exe on first
  run. Copy just the exe anywhere and run it.

  -Folder: the classic self-contained folder (exe + DLLs), handy for debugging.

  -Cli: publish\sloperator-cli.exe instead, the console runner (one task per run, for scripts and AI
  agents), made the same way; put next to Sloperator.exe, it uses the app's SloperatorData.

.EXAMPLE
  ./scripts/publish.ps1           # publish/Sloperator.exe
  ./scripts/publish.ps1 -Folder   # publish/Sloperator-win-x64/
  ./scripts/publish.ps1 -Cli      # publish/sloperator-cli.exe
#>
param(
    [string]$Runtime = "win-x64",
    [switch]$Folder,
    [switch]$Cli
)

$ErrorActionPreference = "Stop"

# Right-click > Run with PowerShell closes its window the moment the script stops. Started that way
# (from Explorer, for this script), an error waits for Enter so it can be read.
$self = Get-CimInstance Win32_Process -Filter "ProcessId=$PID" -ErrorAction SilentlyContinue
$fromExplorer = $self -and $self.CommandLine -match [regex]::Escape($PSCommandPath) -and
    (Get-Process -Id $self.ParentProcessId -ErrorAction SilentlyContinue).ProcessName -eq "explorer"
trap {
    if ($fromExplorer) {
        Write-Host ($_ | Out-String) -ForegroundColor Red
        Read-Host "Press Enter to close" | Out-Null
    }
    break
}

$root = Split-Path $PSScriptRoot
$project = Join-Path $root "src/Sloperator.App/Sloperator.App.csproj"
$name = "Sloperator"
if ($Cli) {
    $project = Join-Path $root "src/Sloperator.Cli/Sloperator.Cli.csproj"
    $name = "sloperator-cli"
}
$publishRoot = Join-Path $root "publish"

# The portable SDK in .dev\dotnet when none is installed.
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -and (Test-Path "$root\.dev\dotnet\dotnet.exe")) {
    $env:DOTNET_ROOT = "$root\.dev\dotnet"
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
}

function Publish([string]$out, [string[]]$extra) {
    & dotnet publish $project -c Release -r $Runtime --self-contained -p:DebugType=none -o $out @extra
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
}

if ($Folder) {
    $out = Join-Path $publishRoot "$name-$Runtime"
    Publish $out @()
    New-Item -ItemType Directory -Force (Join-Path $out "SloperatorData") | Out-Null
    Write-Host "Portable folder ready: $out"
    return
}

# Trimming needs code that works without reflection: JSON goes through source-generated contexts
# (SettingsJson, ChatJson); the build lists anything that doesn't as IL2026 warnings.
$singleFile = @("-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=false",
    "-p:PublishTrimmed=true", "-p:TrimMode=full", "-p:EnableCompressionInSingleFile=true")

# 1) Single-file publish to a staging folder to collect the native libraries it leaves beside the exe.
#    Untrimmed and uncompressed: the native libraries come out the same, and trimming takes minutes
#    (the WebView2 interfaces of Avalonia.Controls.WebView, see docs/notes.md). Its deps.json goes to
#    the staging folder: left in obj, the trimmed publish would take it as up to date and bundle it.
$stage = Join-Path ([IO.Path]::GetTempPath()) "sloperator-publish-$([guid]::NewGuid().ToString('N'))"
try {
    $first = Join-Path $stage "first"
    Publish $first @("-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=false",
        "-p:PublishDepsFilePath=$(Join-Path $stage 'first.deps.json')")
    $payloadDir = Join-Path $stage "payload"
    New-Item -ItemType Directory -Force $payloadDir | Out-Null
    Get-ChildItem $first -File | Where-Object { $_.Extension -in ".dll", ".so", ".dylib" } |
        Copy-Item -Destination $payloadDir
    # Packed with Brotli by a script of its own: Windows PowerShell's .NET has no Brotli.
    $packed = Join-Path $stage "runtime.br"
    & dotnet run (Join-Path $PSScriptRoot "pack-runtime.cs") -- $payloadDir $packed
    if ($LASTEXITCODE -ne 0) { throw "packing the native libraries failed" }

    # 2) Publish again with that payload embedded, and keep only the exe.
    $second = Join-Path $stage "second"
    Publish $second ($singleFile + "-p:RuntimePayload=$packed")
    New-Item -ItemType Directory -Force $publishRoot | Out-Null
    $exe = Join-Path $publishRoot "$name.exe"
    Copy-Item (Join-Path $second "$name.exe") $exe -Force
    Write-Host ("Single-file build ready: {0} ({1:N0} MB)" -f $exe, ((Get-Item $exe).Length / 1MB))
}
finally {
    Remove-Item -Recurse -Force $stage -ErrorAction SilentlyContinue
}
