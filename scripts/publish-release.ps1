#Requires -Version 5.1
<#
.SYNOPSIS
    Builds self-contained, single-file win-x64 executables for sashimi-mcp and sashimi, and zips them
    into a release asset — the artifact install-lite.ps1 downloads and installs on a machine with no
    .NET SDK and no git clone required.

.DESCRIPTION
    Unlike install.ps1 (which packs .NET tool packages that still need the .NET SDK on the target
    machine), this publishes fully self-contained binaries: the .NET 8 runtime is bundled INTO each exe.
    Run this from a machine with the SDK (e.g. CI), not on the install target.

.PARAMETER OutDir
    Where to write the zip. Defaults to <repoRoot>/dist.

.PARAMETER Runtime
    The .NET RID to publish for. Defaults to win-x64 (the only target install-lite.ps1 currently supports).

.EXAMPLE
    ./scripts/publish-release.ps1
#>
[CmdletBinding()]
param(
    [string]$OutDir,
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent

function Fail($message) { Write-Host "ERROR: $message" -ForegroundColor Red; exit 1 }

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail "The .NET SDK ('dotnet') was not found on PATH. This script builds the release asset and needs the SDK; end users installing the published zip do not."
}

if (-not $OutDir) { $OutDir = Join-Path $repoRoot 'dist' }
$stageDir = Join-Path $OutDir "stage-$Runtime"
if (Test-Path -LiteralPath $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

function Publish-SelfContained([string]$ProjectPath, [string]$Name) {
    Write-Host "Publishing $Name ($Runtime, self-contained, single-file)..." -ForegroundColor Cyan
    $publishOut = Join-Path $stageDir "publish-$Name"
    dotnet publish $ProjectPath -c Release -r $Runtime --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $publishOut | Out-Host
    if ($LASTEXITCODE -ne 0) { Fail "dotnet publish failed for $Name." }

    # Only the exe matters for install-lite.ps1 — .pdb symbol files aren't needed on the install target
    # and would roughly double the zip size for no runtime benefit.
    $exeName = "$Name.exe"
    $exePath = Join-Path $publishOut $exeName
    if (-not (Test-Path -LiteralPath $exePath)) { Fail "Expected '$exePath' after publish but it's missing." }
    Copy-Item -LiteralPath $exePath -Destination (Join-Path $stageDir $exeName) -Force
}

Publish-SelfContained -ProjectPath (Join-Path $repoRoot 'src/Sashimi.Mcp/Sashimi.Mcp.csproj') -Name 'sashimi-mcp'
Publish-SelfContained -ProjectPath (Join-Path $repoRoot 'src/Sashimi.Cli/Sashimi.Cli.csproj') -Name 'sashimi'

$zipPath = Join-Path $OutDir "sashimi-$Runtime.zip"
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -Path (Join-Path $stageDir '*.exe') -DestinationPath $zipPath
Remove-Item -LiteralPath $stageDir -Recurse -Force

# install-lite.ps1 refuses a download that does not match this.
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$zipPath.sha256" -Value "$hash  sashimi-$Runtime.zip" -Encoding Ascii

Write-Host ""
Write-Host "Built $zipPath" -ForegroundColor Green
Write-Host "  $((Get-Item $zipPath).Length / 1MB) MB" -ForegroundColor DarkGray
Write-Host "Attach this to a GitHub Release; install-lite.ps1 downloads it by tag." -ForegroundColor DarkGray
