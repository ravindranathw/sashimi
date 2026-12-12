#Requires -Version 5.1
<#
.SYNOPSIS
    Installs the sashimi MCP server AND CLI from a prebuilt release - no git clone, no .NET SDK, no
    build step. Downloads self-contained win-x64 exes and wires up VS Code the same way install.ps1 does.

.DESCRIPTION
    This is the "lite" counterpart to install.ps1. install.ps1 builds from source and needs the .NET SDK
    on the target machine; this script instead downloads prebuilt, self-contained single-file executables
    (the .NET runtime is bundled inside each exe) from a GitHub Release, so it works on a bare machine.

    You can run this file directly after downloading it, with no repo checkout:
        irm https://raw.githubusercontent.com/ravindranathw/sashimi/master/install-lite.ps1 -OutFile install-lite.ps1
        ./install-lite.ps1

    The script:
      1. Downloads (or reuses a local -Zip) the prebuilt win-x64 release asset.
      2. Asks for your Jira backlog CSV, a data directory, and a directory to install the tools into.
      3. Extracts both exes to that directory and copies the CSV into the data directory.
      4. Adds/updates a `sashimi` server in your VS Code USER mcp.json, pointing at the MCP server's
         FULL PATH, so every workspace sees it. Your other MCP servers are left untouched.
      5. Makes `sashimi` typeable from any terminal: tries adding the tool directory to your User
         PATH, and if that's blocked, falls back to a `sashimi` function in your PowerShell profile.

.PARAMETER BacklogCsv
    Path to your Jira backlog export (.csv). Prompted for if omitted.

.PARAMETER DataDir
    Directory where the backlog + planning state are stored (NOT your user home). Prompted for if omitted.

.PARAMETER ToolPath
    Directory to install the exes into. Prompted for if omitted, defaulting to <DataDir>\tools.

.PARAMETER Version
    Release tag to install (e.g. 'v0.1.0'). Defaults to 'latest'.

.PARAMETER Zip
    Path to an already-downloaded sashimi-win-x64.zip - skips the network download. Mainly for testing,
    or air-gapped machines where someone else fetched the zip for you.

.EXAMPLE
    ./install-lite.ps1
    ./install-lite.ps1 -BacklogCsv C:\exports\jira.csv -DataDir D:\sashimi-data -ToolPath D:\sashimi-data\tools
    ./install-lite.ps1 -Zip C:\downloads\sashimi-win-x64.zip
#>
[CmdletBinding()]
param(
    [string]$BacklogCsv,
    [string]$DataDir,
    [string]$ToolPath,
    [string]$Version = 'latest',
    [string]$Zip,
    [switch]$SkipChecksum
)

$ErrorActionPreference = 'Stop'
$repoSlug = 'ravindranathw/sashimi'

function Fail($message) { Write-Host "ERROR: $message" -ForegroundColor Red; exit 1 }

# --- 1. Resolve the release zip (download unless -Zip points at one already on disk) --------------
if ($Zip) {
    $Zip = $Zip.Trim('"', ' ')
    if (-not (Test-Path -LiteralPath $Zip -PathType Leaf)) { Fail "-Zip file not found: '$Zip'." }
    $zipPath = (Resolve-Path -LiteralPath $Zip).Path
    Write-Host "Using local zip: $zipPath" -ForegroundColor DarkGray
} else {
    $asset = 'sashimi-win-x64.zip'
    $downloadUrl = if ($Version -eq 'latest') {
        "https://github.com/$repoSlug/releases/latest/download/$asset"
    } else {
        "https://github.com/$repoSlug/releases/download/$Version/$asset"
    }
    $zipPath = Join-Path ([IO.Path]::GetTempPath()) $asset
    Write-Host "Downloading $downloadUrl ..." -ForegroundColor Cyan
    try {
        Invoke-WebRequest -Uri $downloadUrl -OutFile $zipPath -UseBasicParsing
    } catch {
        Fail "Could not download '$downloadUrl': $($_.Exception.Message)`nIf no release has been published yet, build one with scripts/publish-release.ps1, or pass -Zip <path> to a local build."
    }
}

# Compare the zip with its published SHA-256. This catches a damaged or swapped download; it cannot help
# if the release itself was replaced, because the checksum comes from the same place.
$hashFile = "$zipPath.sha256"
if (-not $SkipChecksum) {
    if (-not $Zip) {
        try {
            Invoke-WebRequest -Uri "$downloadUrl.sha256" -OutFile $hashFile -UseBasicParsing
        } catch {
            Fail "No checksum published at '$downloadUrl.sha256'. For an older release that has none, re-run with -SkipChecksum."
        }
    }
    if (Test-Path -LiteralPath $hashFile) {
        $expected = ((Get-Content -LiteralPath $hashFile -Raw).Trim() -split '\s+')[0]
        $actual = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
        if ($actual -ne $expected) { Fail "Checksum mismatch for '$zipPath'. Do not use this file." }
        Write-Host "Checksum verified." -ForegroundColor DarkGray
    } else {
        Write-Host "WARNING: no '$hashFile' beside the zip, so it was not verified." -ForegroundColor Yellow
    }
}

# --- 2. Resolve the backlog CSV -------------------------------------------------------------------
if (-not $BacklogCsv) { $BacklogCsv = Read-Host "Path to your Jira backlog CSV file" }
$BacklogCsv = $BacklogCsv.Trim('"', ' ')
if (-not (Test-Path -LiteralPath $BacklogCsv -PathType Leaf)) { Fail "Backlog CSV not found: '$BacklogCsv'." }
if ([IO.Path]::GetExtension($BacklogCsv) -ne '.csv') {
    Write-Host "WARNING: '$BacklogCsv' is not a .csv file. The server reads .csv as text and everything else as Excel." -ForegroundColor Yellow
}

# --- 3. Resolve the data directory (NOT user home) ------------------------------------------------
if (-not $DataDir) { $DataDir = Read-Host "Directory to store the backlog and planning state (e.g. D:\sashimi-data)" }
$DataDir = $DataDir.Trim('"', ' ')
if (-not $DataDir) { Fail "A data directory is required." }

$stateDir = Join-Path $DataDir 'state'
New-Item -ItemType Directory -Force -Path $DataDir  | Out-Null
New-Item -ItemType Directory -Force -Path $stateDir | Out-Null

$backlogDest = Join-Path $DataDir ([IO.Path]::GetFileName($BacklogCsv))
$backlogSrcFull  = (Resolve-Path -LiteralPath $BacklogCsv).Path
$backlogDestFull = [IO.Path]::GetFullPath($backlogDest)
if ([string]::Equals($backlogSrcFull, $backlogDestFull, [StringComparison]::OrdinalIgnoreCase)) {
    Write-Host "Backlog already in place at $backlogDest" -ForegroundColor DarkGray
} else {
    Copy-Item -LiteralPath $BacklogCsv -Destination $backlogDest -Force
    Write-Host "Copied backlog to $backlogDest" -ForegroundColor Green
}

# --- 4. Extract both exes to a writable path ------------------------------------------------------
if (-not $ToolPath) {
    $default = Join-Path $DataDir 'tools'
    $answer  = Read-Host "Directory to install the tools into [$default]"
    $ToolPath = if ([string]::IsNullOrWhiteSpace($answer)) { $default } else { $answer }
}
$ToolPath = $ToolPath.Trim('"', ' ')
New-Item -ItemType Directory -Force -Path $ToolPath | Out-Null

Write-Host "Extracting to $ToolPath ..." -ForegroundColor Cyan
# Expand-Archive refuses to overwrite existing files pre-PS7.1, so unpack to a scratch dir and copy -
# this makes re-running the script (an update) work the same as a fresh install.
$extractTemp = Join-Path ([IO.Path]::GetTempPath()) "sashimi-extract-$(Get-Random)"
try {
    Expand-Archive -LiteralPath $zipPath -DestinationPath $extractTemp -Force
    Get-ChildItem -LiteralPath $extractTemp -Filter '*.exe' | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $ToolPath $_.Name) -Force
    }
} finally {
    if (Test-Path -LiteralPath $extractTemp) { Remove-Item -LiteralPath $extractTemp -Recurse -Force }
}

$toolExe = Join-Path $ToolPath 'sashimi-mcp.exe'
$cliExe  = Join-Path $ToolPath 'sashimi.exe'
if (-not (Test-Path -LiteralPath $toolExe)) { Fail "Expected '$toolExe' after extracting the release zip." }
if (-not (Test-Path -LiteralPath $cliExe))  { Fail "Expected '$cliExe' after extracting the release zip." }
Write-Host "Installed sashimi-mcp.exe and sashimi.exe to $ToolPath" -ForegroundColor Green

# --- 5. Register the server in the VS Code USER mcp.json -------------------------------------------
$mcpConfigDir = Join-Path $env:APPDATA 'Code/User'
$mcpConfig    = Join-Path $mcpConfigDir 'mcp.json'
New-Item -ItemType Directory -Force -Path $mcpConfigDir | Out-Null

if (Test-Path -LiteralPath $mcpConfig) {
    $json = Get-Content -LiteralPath $mcpConfig -Raw | ConvertFrom-Json
} else {
    $json = [pscustomobject]@{ servers = [pscustomobject]@{} }
}
if ($null -eq $json.servers) {
    $json | Add-Member -NotePropertyName 'servers' -NotePropertyValue ([pscustomobject]@{}) -Force
}

$entry = [pscustomobject]@{
    type    = 'stdio'
    command = $toolExe
    args    = @()
    env     = [pscustomobject]@{
        SASHIMI_STATE_ROOT    = $stateDir
        SASHIMI_TICKET_SOURCE = 'excel'
        SASHIMI_BACKLOG_FILE  = $backlogDest
    }
}
$json.servers | Add-Member -NotePropertyName 'sashimi' -NotePropertyValue $entry -Force

if ($json.servers.PSObject.Properties.Name -contains 'no-estimates') {
    $json.servers.PSObject.Properties.Remove('no-estimates')
    Write-Host "Removed the legacy 'no-estimates' entry (now registered as 'sashimi')" -ForegroundColor DarkGray
}

$json | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $mcpConfig -Encoding UTF8
Write-Host "Registered 'sashimi' in $mcpConfig" -ForegroundColor Green

# --- 6. Make `sashimi` runnable by name from any terminal ---------------------------------------
$pathAdded = $false
try {
    $currentUserPath = [Environment]::GetEnvironmentVariable('Path', 'User')
    $existingEntries = @(); if ($currentUserPath) { $existingEntries = $currentUserPath -split ';' | Where-Object { $_ -ne '' } }
    if ($existingEntries -notcontains $ToolPath) {
        $newUserPath = if ($currentUserPath) { "$currentUserPath;$ToolPath" } else { $ToolPath }
        [Environment]::SetEnvironmentVariable('Path', $newUserPath, 'User')
        $env:Path = "$env:Path;$ToolPath"
        Write-Host "Added $ToolPath to your User PATH." -ForegroundColor Green
        Write-Host ""
        Write-Host "IMPORTANT: Windows cannot push a PATH change into terminals that are already open -" -ForegroundColor Yellow
        Write-Host "including this one. 'sashimi' will say 'not recognized' until you either:" -ForegroundColor Yellow
        Write-Host "  (a) fully quit and relaunch your terminal app (not just a new tab/window), or" -ForegroundColor Yellow
        Write-Host "  (b) in an ALREADY-OPEN window, run:" -ForegroundColor Yellow
        Write-Host '      $env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")' -ForegroundColor White
        Write-Host ""
    } else {
        Write-Host "$ToolPath is already on your User PATH." -ForegroundColor DarkGray
    }
    $pathAdded = $true
} catch {
    Write-Host "Could not modify your User PATH (often blocked by enterprise policy): $($_.Exception.Message)" -ForegroundColor Yellow
}

if (-not $pathAdded) {
    try {
        $profilePath = $PROFILE.CurrentUserAllHosts
        $profileDir = Split-Path $profilePath -Parent
        New-Item -ItemType Directory -Force -Path $profileDir | Out-Null
        if (-not (Test-Path -LiteralPath $profilePath)) { New-Item -ItemType File -Path $profilePath | Out-Null }

        $marker = '# sashimi CLI shim (added by install-lite.ps1)'
        $existing = Get-Content -LiteralPath $profilePath -Raw -ErrorAction SilentlyContinue
        if ($existing -notlike "*$marker*") {
            $shim = "`n$marker`nfunction sashimi { & '$cliExe' @args }`n"
            Add-Content -LiteralPath $profilePath -Value $shim
            Write-Host "PATH couldn't be modified, so added a 'sashimi' function to your PowerShell profile instead:" -ForegroundColor Green
            Write-Host "  $profilePath" -ForegroundColor Green
        } else {
            Write-Host "'sashimi' shim already present in your PowerShell profile." -ForegroundColor DarkGray
        }
    } catch {
        Write-Host "Could not update your PowerShell profile either: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "Run the CLI by its full path instead, or alias it yourself: $cliExe" -ForegroundColor Yellow
    }
}

# --- 7. Smoke-test the CLI by its full path --------------------------------------------------------
Write-Host "Verifying the CLI runs..." -ForegroundColor Cyan
& $cliExe --help *> $null
if ($LASTEXITCODE -eq 0) {
    Write-Host "CLI OK." -ForegroundColor Green
} else {
    Fail "'$cliExe --help' exited with code $LASTEXITCODE. The install may not have completed correctly."
}

# --- 8. Done --------------------------------------------------------------------------------------
Write-Host ""
Write-Host "Setup complete." -ForegroundColor Green
Write-Host "  Backlog:     $backlogDest"
Write-Host "  State:       $stateDir"
Write-Host "  MCP server:  $toolExe"
Write-Host "  CLI:         $cliExe"
Write-Host ""
Write-Host "Next steps:" -ForegroundColor Cyan
Write-Host "  1. Restart VS Code, open ANY repo, switch Copilot to Agent mode,"
Write-Host "     and confirm the 'sashimi' tools are toggled on."
Write-Host "  2. Ask Copilot to slice a Jira key, e.g. 'slice PROJ-123'."
Write-Host "  3. Open a NEW terminal and type 'sashimi' to use the CLI directly"
Write-Host "     (status/forecast/export/switch-backlog/restart - no LLM needed for these)."
Write-Host ""
Write-Host "To point at a different backlog later: 'sashimi switch-backlog <file>' - no need to re-run this script." -ForegroundColor DarkGray
Write-Host "Safe to re-run this whole script any time a new release comes out." -ForegroundColor DarkGray
