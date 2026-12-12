#Requires -Version 5.1
<#
.SYNOPSIS
    Installs the sashimi MCP server AND CLI as .NET tools and registers the server with VS Code
    (GitHub Copilot) so you can run it from any repo without cloning or context-switching.

.DESCRIPTION
    Run once after cloning the repo, and again any time the codebase updates - it's safe to re-run.
    The script:
      1. Packs `sashimi-mcp` (the MCP server) and `sashimi` (the CLI) from this repo.
      2. Asks for your Jira backlog CSV, a data directory, and a directory to install the tools into
         (so it never has to touch the locked-down default location on C:).
      3. Installs both tools to that directory and copies the CSV into the data directory.
      4. Adds/updates a `sashimi` server in your VS Code USER mcp.json, pointing at the MCP server's
         FULL PATH, so every workspace sees it. Your other MCP servers are left untouched.
      5. Makes `sashimi` typeable from any terminal: tries adding the tool directory to your User
         PATH, and if that's blocked (some enterprise policies lock this down even without needing admin
         rights), falls back to a `sashimi` function in your PowerShell profile instead.

    Because the tools are installed to a `--tool-path` you choose and the config references its full path,
    nothing is written to %USERPROFILE%\.dotnet\tools and neither tool needs to be on your PATH to work
    from VS Code - the PATH/profile step in (5) is only for running `sashimi` by name in a terminal.

.PARAMETER BacklogCsv
    Path to your Jira backlog export (.csv). Prompted for if omitted.

.PARAMETER DataDir
    Directory where the backlog + planning state are stored (NOT your user home). Prompted for if omitted.

.PARAMETER ToolPath
    Directory to install the tools into (via `dotnet tool install --tool-path`). Use this when your org
    blocks the default global-tool location (%USERPROFILE%\.dotnet\tools on C:). Prompted for if omitted,
    defaulting to <DataDir>\tools.

.EXAMPLE
    ./install.ps1
    ./install.ps1 -BacklogCsv C:\exports\jira.csv -DataDir D:\sashimi-data -ToolPath D:\sashimi-data\tools
#>
[CmdletBinding()]
param(
    [string]$BacklogCsv,
    [string]$DataDir,
    [string]$ToolPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = $PSScriptRoot

function Fail($message) { Write-Host "ERROR: $message" -ForegroundColor Red; exit 1 }

# --- 0. Prerequisite check ------------------------------------------------------------------------
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail "The .NET SDK ('dotnet') was not found on PATH. Install .NET 8 SDK from https://dotnet.microsoft.com/download and re-run."
}

# --- 1. Pack the tools -----------------------------------------------------------------------------
$nupkgDir = Join-Path $repoRoot 'nupkg'
$mcpProject = Join-Path $repoRoot 'src/Sashimi.Mcp/Sashimi.Mcp.csproj'
$cliProject = Join-Path $repoRoot 'src/Sashimi.Cli/Sashimi.Cli.csproj'

Write-Host "Packing Sashimi.Mcp (Release)..." -ForegroundColor Cyan
dotnet pack $mcpProject -c Release -o $nupkgDir | Out-Host
if ($LASTEXITCODE -ne 0) { Fail "dotnet pack failed for Sashimi.Mcp. If a running server is holding a file lock, close it and re-run." }

Write-Host "Packing Sashimi.Cli (Release)..." -ForegroundColor Cyan
dotnet pack $cliProject -c Release -o $nupkgDir | Out-Host
if ($LASTEXITCODE -ne 0) { Fail "dotnet pack failed for Sashimi.Cli. If a running 'sashimi' process is holding a file lock, close it and re-run." }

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
# Re-running the installer usually means pointing at the backlog already sitting in the data dir, and
# Copy-Item refuses to copy a file onto itself - so only copy when the source is somewhere else.
$backlogSrcFull  = (Resolve-Path -LiteralPath $BacklogCsv).Path
$backlogDestFull = [IO.Path]::GetFullPath($backlogDest)
if ([string]::Equals($backlogSrcFull, $backlogDestFull, [StringComparison]::OrdinalIgnoreCase)) {
    Write-Host "Backlog already in place at $backlogDest" -ForegroundColor DarkGray
} else {
    Copy-Item -LiteralPath $BacklogCsv -Destination $backlogDest -Force
    Write-Host "Copied backlog to $backlogDest" -ForegroundColor Green
}

# --- 4. Install both tools to a writable path (NOT the locked-down default profile) ---------------
# The default `--global` location is %USERPROFILE%\.dotnet\tools on C:, which many orgs block. Install
# to a `--tool-path` directory you can write to instead, and point the MCP config at its full path so
# the tool never needs to be on PATH for VS Code to find it.
if (-not $ToolPath) {
    $default = Join-Path $DataDir 'tools'
    $answer  = Read-Host "Directory to install the tools into [$default]"
    $ToolPath = if ([string]::IsNullOrWhiteSpace($answer)) { $default } else { $answer }
}
$ToolPath = $ToolPath.Trim('"', ' ')
New-Item -ItemType Directory -Force -Path $ToolPath | Out-Null

# Install ONLY from the packages just built. With nuget.org still searched (--add-source merely adds a
# source), a public package with the same name and a higher version would be installed and run instead.
$nugetConfig = Join-Path ([IO.Path]::GetTempPath()) "sashimi-nuget-$([guid]::NewGuid().ToString('N')).config"
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="sashimi-local" value="$([Security.SecurityElement]::Escape($nupkgDir))" />
  </packageSources>
</configuration>
"@ | Set-Content -LiteralPath $nugetConfig -Encoding UTF8

function Install-OrUpdateTool([string]$PackageId, [string]$ExeName) {
    $exePath = Join-Path $ToolPath $ExeName
    Write-Host "Installing '$PackageId' to $ToolPath ..." -ForegroundColor Cyan
    # `dotnet tool update` is a silent no-op when the version is unchanged (it is always 0.1.0 here), so a
    # rebuilt package would never land. Uninstall first and install with --no-cache so a stale cached
    # 0.1.0 is not reused either.
    if (Test-Path -LiteralPath $exePath) {
        # A launcher can outlive its package (an interrupted uninstall, a deleted .store folder). There is
        # then nothing to uninstall, and the leftover file would make the install below fail.
        $installed = dotnet tool list --tool-path $ToolPath | Where-Object { $_ -match "^$([regex]::Escape($PackageId))\s" }
        if ($installed) {
            dotnet tool uninstall $PackageId --tool-path $ToolPath | Out-Host
            if ($LASTEXITCODE -ne 0) { Fail "Uninstalling '$PackageId' from '$ToolPath' failed. If it is running, close it and re-run." }
        } else {
            Remove-Item -LiteralPath $exePath -Force
        }
    }
    dotnet tool install $PackageId --tool-path $ToolPath --configfile $nugetConfig --no-cache | Out-Host
    if ($LASTEXITCODE -ne 0) { Fail "Installing '$PackageId' to '$ToolPath' failed. See the dotnet output above." }
    if (-not (Test-Path -LiteralPath $exePath)) { Fail "Expected tool executable not found at '$exePath'." }
    return $exePath
}

$toolExe = Install-OrUpdateTool -PackageId 'Sashimi.Mcp' -ExeName 'sashimi-mcp.exe'
$cliExe  = Install-OrUpdateTool -PackageId 'Sashimi.Cli' -ExeName 'sashimi.exe'
Remove-Item -LiteralPath $nugetConfig -Force -ErrorAction SilentlyContinue

# --- 5. Register the server in the VS Code USER mcp.json -------------------------------------------
$mcpConfigDir = Join-Path $env:APPDATA 'Code/User'
$mcpConfig    = Join-Path $mcpConfigDir 'mcp.json'
New-Item -ItemType Directory -Force -Path $mcpConfigDir | Out-Null

if (Test-Path -LiteralPath $mcpConfig) {
    $json = Get-Content -LiteralPath $mcpConfig -Raw | ConvertFrom-Json
} else {
    $json = [pscustomobject]@{ servers = [pscustomobject]@{} }
}
# Accessing a missing property returns $null in PowerShell, so this covers both "no servers key" and "null".
if ($null -eq $json.servers) {
    $json | Add-Member -NotePropertyName 'servers' -NotePropertyValue ([pscustomobject]@{}) -Force
}

$entry = [pscustomobject]@{
    type    = 'stdio'
    command = $toolExe   # full path - the tool need not be on PATH
    args    = @()
    env     = [pscustomobject]@{
        SASHIMI_STATE_ROOT    = $stateDir
        SASHIMI_TICKET_SOURCE = 'excel'
        SASHIMI_BACKLOG_FILE  = $backlogDest
    }
}
$json.servers | Add-Member -NotePropertyName 'sashimi' -NotePropertyValue $entry -Force

# Before the rename this server was registered as 'no-estimates', pointing at noestimates-mcp.exe. That
# entry survives an upgrade untouched, so the host would go on spawning the old binary alongside the new
# one - same tools, stale code, two servers. Retire it whenever we register its replacement.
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
        # Refresh THIS session too, so the smoke test below (and anything later in this script) sees it.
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
    # Fallback: a plain text-file edit to the PowerShell profile, which doesn't touch the
    # registry/environment and so tends to survive policies that block PATH changes.
    try {
        $profilePath = $PROFILE.CurrentUserAllHosts
        $profileDir = Split-Path $profilePath -Parent
        New-Item -ItemType Directory -Force -Path $profileDir | Out-Null
        if (-not (Test-Path -LiteralPath $profilePath)) { New-Item -ItemType File -Path $profilePath | Out-Null }

        $marker = '# sashimi CLI shim (added by install.ps1)'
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

# --- 7. Smoke-test the CLI by its full path - PATH may not be live in THIS session yet, so this
#        verifies the install itself worked even if 'sashimi' isn't resolvable here yet. -----------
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
Write-Host "Safe to re-run this whole script any time the codebase updates." -ForegroundColor DarkGray
